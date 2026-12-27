"""Cross-check replay and compare existing carving with/without sparse leaf lifts."""
import analyze as a
import pandas as pd
import numpy as np
import sys,json
from pathlib import Path
root,out,first=map(Path,sys.argv[1:])
rows=[]
for file in sorted(root.glob('*.json')):
    d=a.analyze(file,first)
    seed,k=d['seed'],d['variant']
    if k in ('base','lift'):
        for ext in ('.basins','.bin','.paths'):
            assert file.with_suffix(ext).read_bytes()==(first/file.stem).with_suffix(ext).read_bytes()
    ref='carve' if k.startswith('carve') else 'base'
    src=root/f'{seed}_7_{ref}'
    d['pairedRef']=ref
    h,r,w,primary,sim,areas,acc,term,end,b=a.read(file,7)
    h0,_,w0,_,s0,_,_,terms0,_,_=a.read(src,7)
    assert np.array_equal(w,w0) and np.array_equal(sim,s0)
    d['pairVertexDiff']=np.count_nonzero(h!=h0)
    d['pairExposureDiff']=areas[(term>=0)!=(terms0>=0)].sum()
    refb=a.basins(src)
    broad=refb[(refb.area>=.1)&(refb.depth>=.005)].set_index('id')
    new=a.basins(file).set_index('id').reindex(broad.index)
    d['pairBig']=len(broad)
    d['pairStillBig']=sum((new.depth>=.005)&(new.area>=.1))
    d['sameSpill']=sum((new.spill==broad.spill)&(new.depth==broad.depth))
    d['pairVolLoss10']=sum(new.volume < .9*broad.volume)
    if not d['lakeFailed']:
        ex=json.loads(file.with_suffix('.extra').read_text())
        d.update({'post_'+key:val for key,val in ex.items()})
        def outcomes(f):return np.fromfile(f.with_suffix('.dest'),'?').reshape(-1,2)
        if src.with_suffix('.dest').exists():
            dest,before=outcomes(file),outcomes(src)
            common=(term>=0)&(terms0>=0)
            for i,stage in enumerate(('lake','corridor')):
                d[stage+'Flip']=areas[(dest[:,i]!=before[:,i])&common].sum()/areas[common].sum()
    rows.append(d)
df=pd.DataFrame(rows)
assert len(df)==20
df.to_csv(out/'downstream.csv',index=False,float_format='%.10g')
for f in sorted(root.glob('*.error')):print(f.stem,f.read_text())
# Trace one counterexample across the four paired arms.
v,t,_,_,_,graph=a.mesh(7)
k=90742
witness=[]
for arm in ['base','lift','carve','carveLift']:
    f=root/f'42_7_{arm}'
    h,*_=a.read(f,7)
    nearby=a.basins(f).set_index('id')
    ring=graph[k].indices
    witness.append(dict(arm=arm,floor=k,radius=float(h[k]),ring={str(i):float(h[i]) for i in ring},
                        basin=nearby.loc[k].to_dict() if k in nearby.index else None))
(out/'seed42.json').write_text(json.dumps(witness,indent=2,allow_nan=False)+'\n')
