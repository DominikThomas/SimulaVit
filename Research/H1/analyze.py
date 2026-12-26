"""Read disposable binary extracts, evaluate paired outcomes, write compact evidence."""
import json, sys
from pathlib import Path
import numpy as np
import pandas as pd
from scipy.spatial import cKDTree
from scipy.sparse import csr_matrix
from scipy.sparse.csgraph import connected_components
from functools import lru_cache

R=8.
root=Path(sys.argv[1])
out=Path(sys.argv[2])
out.mkdir(exist_ok=True)
def norm(x): return np.linalg.norm(x,axis=-1)
def angle(d): return 2*np.arcsin(np.clip(d/2,0,1))
def quant(x,p): return np.quantile(x,p) if len(x) else np.nan
@lru_cache(None)
def mesh(level):
    n=10*4**level+2
    with (root/f'mesh{level}').open('rb') as f:
        v=np.fromfile(f,'<f4',3*n).reshape(-1,3).astype(float)
        t=np.fromfile(f,'<i4').reshape(-1,3)
    v/=norm(v)[:,None]
    i=t.ravel()
    j=np.roll(t,-1,axis=1).ravel()
    g=csr_matrix((np.ones(len(i)),(i,j)),shape=(n,n))
    assert (g!=g.T).nnz==0 and g.nnz==len(i)
    assert np.sum(np.diff(g.indptr)==5)==12
    a,b=i[i<j],j[i<j]
    l=R*angle(norm(v[a]-v[b]))
    return v,t,a,b,l,g
def read(stem,level):
    v,t,*_=mesh(level)
    n,m=len(v),len(t)
    with stem.with_suffix('.bin').open('rb') as f:
        def get(dt,k): return np.fromfile(f,dt,k)
        h,r=get('<f4',n),get('<f4',n)
        wet,primary,sim=get('?',n),get('?',n),get('?',40962)
        area,acc=get('<f8',m),get('<f8',m)
        term,end,basin=get('<i4',3*m).reshape(-1,3).T
        assert not f.read(1) and abs(area.sum()-4*np.pi*R**2)<.001
    return h,r,wet,primary,sim,area,acc,term,end,basin
def paths(stem):
    for line in stem.with_suffix('.paths').read_text().splitlines():
        p=np.fromstring(line,sep=' ')
        yield int(p[0]),int(p[1]),p[2],int(p[3]),p[4:].reshape(-1,3)
def network(stem,row):
    lengths=[]; turns=[]; sin=[]; seg=0; attached=[]
    terms=np.zeros(6,int)
    for k,(parent,term,length,src,xyz) in enumerate(paths(stem)):
        assert -1<=parent<k
        terms[term]+=1
        lengths.append(length)
        attached.append(parent)
        xyz/=norm(xyz)[:,None]
        # Fixed 0.1 local unit station spacing, suppress sub-edge jitter.
        d=R*angle(norm(np.diff(xyz,axis=0)))
        if length<.2 or not d.size: continue
        direct=R*angle(norm(xyz[-1]-xyz[0]))
        if direct>.001: sin.append(length/direct)
        s=np.r_[0,d.cumsum()]
        z=np.stack([np.interp(np.arange(0,s[-1],.1),s,col) for col in xyz.T],axis=1)
        n=np.cross(z[:-1],z[1:])
        n/=np.maximum(norm(n)[:,None],1e-14)
        turns.extend(np.degrees(np.arccos(np.clip((n[1:]*n[:-1]).sum(1),-1,1))))
        seg+=len(n)
    assert len(lengths)==row['networks']
    tree=np.array(lengths)
    for k in reversed(range(len(tree))):
        if attached[k]>=0: tree[attached[k]]+=tree[k]
    trees=tree[np.array(attached)==-1]
    row.update(length=sum(lengths),L50=quant(lengths,.5),L90=quant(lengths,.9),
               tree90=quant(trees,.9),treeMax=max(trees,default=0),
               longArcs=sum(x>=.4 for x in lengths),sinu50=quant(sin,.5),turn90=quant(turns,.9),
               turns=len(turns),sharp=sum(x>60 for x in turns),density=sum(lengths)/row['TotalRunoff'])
    row.update(zip(['nOcean','nClosed','nTiny','nFlat','nFailure','nJoin'],terms))
def basins(stem):
    return pd.read_csv(stem.with_suffix('.basins'),names=['id','parent','depth','spill','area','volume','shelf'])
def analyze(file, reference=root):
    row=json.loads(file.read_text())
    level,sea,seed=row['level'],row['sea'],row['seed']
    v,t,a,b,l,g=mesh(level)
    n=len(v)
    ref=root/f'{seed}_{level}_base'
    h,r,wet,primary,sim,area,acc,term,end,basin=read(file,level)
    h0,_,w0,_,s0,_,acc0,t0,e0,b0=read(ref,level)
    va=np.bincount(t.ravel(),weights=np.repeat(area/3,3))
    dry=term>=0
    assert abs(area[dry].sum()-row['TotalRunoff'])<1e-6
    above=h>sea
    high=np.quantile(h0,.95)
    ridge=h>=np.quantile(h,.95)
    old=h0>=high
    # Distinguish a changed coast from routing changes on the common land.
    common=(t0>=0)&dry
    delta=h.astype(float)-h0
    ep=norm(v[t[end[common]].ravel()].reshape(-1,3,3).mean(1)-v[t[e0[common]].ravel()].reshape(-1,3,3).mean(1))
    row.update(simFlips=np.mean(sim!=s0),wetFlips=va[wet!=w0].sum()/va.sum(),
               edited=np.count_nonzero(delta),rmse=np.sqrt(np.average(delta**2,weights=va)),
               highOverlap=va[old&ridge].sum()/va[old].sum(),wet=va[wet].sum()/va.sum(),
               h50=quant(h-sea,.5),h99=quant(h-sea,.99),above=va[above].sum(),
               endpointShift=area[common][R*angle(ep)>.16].sum()/area[common].sum(),
               A99=quant(acc[dry],.99),Amax=acc.max(),minEdge=l.min(),maxEdge=l.max())
    # Vertex graph contrast is a diagnostic only, never the TIN.
    aa,bb=np.r_[a,b],np.r_[b,a]
    dh=r[aa]-r[bb]
    dist=np.r_[l,l]
    def pick(value):
        mx=np.full(n,-np.inf)
        np.maximum.at(mx,aa,value)
        ids=np.where((mx[aa]==value)&(value>0),bb,n)
        best=np.full(n,n)
        np.minimum.at(best,aa,ids)
        return best
    bydrop,byslope=pick(dh),pick(dh/dist)
    mask=above&(bydrop<n)
    row['dropVsSlope']=va[mask&(bydrop!=byslope)].sum()/va[mask].sum()
    mn=np.full(n,np.inf)
    np.minimum.at(mn,aa,r[bb])
    pits=above&(mn>r)
    row['strictMin']=pits.sum()
    row['pentMin']=pits[:12].sum()
    interior=above[a]&above[b]
    slope=np.abs(r[a]-r[b])/l
    row.update(slope50=quant(slope[interior],.5),slope95=quant(slope[interior],.95),
               rough=np.mean(np.abs(r[a]-r[b])[interior]))
    if level==7:
        ip=read(reference/f'{seed}_7_interp',level)[0]
        broad=ip[a]-ip[b]
        eligible=interior&(ip[a]>sea)&(ip[b]>sea)&(np.abs(broad)>2e-6)
        reverse=(r[a]-r[b])*broad<0
        row.update(reversal=reverse[eligible].mean(),revAmplitude=quant(np.abs(r[a]-r[b])[reverse&eligible],.5))
    # Area equivalent diameter, and direct great-circle separation from primary water.
    data=basins(file)
    ids=data.id.to_numpy()
    a0=data.area.to_numpy()
    dep=data.depth.to_numpy()
    coast=angle(cKDTree(v[primary]).query(v[ids])[0])
    small=a0<np.pi*(.01*R)**2
    inland=coast>.04
    land=r[ids]>sea+2e-6
    sub=r[ids]<sea-2e-6
    leaf=~np.isin(ids,data.parent)
    below=(h<sea)&~wet
    cc,lab=connected_components(g[below][:,below],directed=False)
    sizes=np.bincount(lab,weights=va[below])
    q=np.bincount(basin[basin>=0],weights=area[basin>=0],minlength=n)[ids]
    big=basins(ref)
    big=big[(big.area>=.1)&(big.depth>=.005)]
    keep=data.set_index('id').reindex(big.id)
    same=(keep.area>=.1)&(keep.depth>=.005)
    row.update(basins=len(ids),smallHighInland=sum(small&inland&land),smallHighCoast=sum(small&~inland&land),
               high=sum(land),sub=sum(sub),subNear=sum(sub&~inland),smallSubNear=sum(small&sub&~inland),
               leaf=sum(leaf),shelves=data.shelf.sum(),p50depth=quant(dep[land],.5),p90depth=quant(dep[land],.9),
               p90area=quant(a0[land],.9),p90volume=quant(data.volume[land],.9),
               spill90=quant(data.spill[land]-sea,.9),bigRef=len(big),bigSame=sum(same),
               isolated=cc,isolatedArea=sizes.sum(),largestIslandWater=max(sizes,default=0),
               rawQSmallHighInland=q[small&inland&land].sum(),rawQSubNear=q[sub&~inland].sum(),
               catch90=quant(q[q>0],.9),catchMax=max(q,default=0),
               highFlowSmall=sum(small&land&(q>=row['q'])))
    for i,k in enumerate(['rawOcean','rawClosed','rawTiny','rawFlat','rawFailure']):
        row[k]=area[term==i].sum()
    if row['lakeFailed']:
        for k in ('DirectOcean','ViaLakesOcean','InlandClosed','Unresolved','Residual','CycleNodes','DuplicateMemberships','InvalidMemberships'):
            row[k]=np.nan
    network(file,row)
    return row
if __name__=='__main__':
    df=pd.DataFrame([analyze(f) for f in sorted(root.glob('*.json'))])
    assert len(df)==55 and not df.duplicated(['seed','level','variant']).any()
    assert df.nJoin.eq(df.joins).all()
    df.to_csv(out/'cases.csv',index=False,float_format='%.10g')
    for f in sorted(root.glob('*.error')):
        print(f.stem,f.read_text())
