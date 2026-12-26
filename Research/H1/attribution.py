"""Look up the raw parcel owners of the actual edited vertices, before any lift."""
import analyze as a
import numpy as np
import pandas as pd
rows=[]
for file in sorted(a.root.glob('*_7_base.json')):
    seed=file.stem.split('_')[0]
    h,_,wet,_,_,area,_,term,end,floor=a.read(file,7)
    h2,_,wet2,_,_,_,_,term2,_,floor2=a.read(a.root/f'{seed}_7_lift',7)
    assert np.array_equal(wet,wet2) and (h2>=h).all()
    ids=np.flatnonzero(h2!=h)
    hit=np.isin(floor,ids)
    moved=hit&(floor2!=floor)
    bs=a.basins(file).set_index('id').loc[ids]
    assert bs.depth.max()<=.001 and bs.shelf.sum()==0
    q=np.bincount(floor[hit],weights=area[hit],minlength=len(h))[ids]
    v,t,i,j,l,g=a.mesh(7)
    va=np.bincount(t.ravel(),weights=np.repeat(area/3,3))
    # Exact per-vertex change in linear depth times 1/3 reference triangle area.
    rows.append(dict(seed=seed,edits=len(ids),editedArea=va[ids].sum(),liftVolume=np.dot(va,h2-h),
        maxDepth=bs.depth.max(),maxArea=bs.area.max(),maxDirect=q.max(),
        qOverThreshold=(q>=8*4*np.pi*64/40962).sum(),rawHit=area[hit].sum(),
        tinyHit=area[hit&(term==2)].sum(),closedHit=area[hit&(term==1)].sum(),
        differentFloor=area[moved].sum(),nowOcean=area[hit&(term2==0)].sum(),
        nowFlat=area[hit&(term2==3)].sum(),nowFailure=area[hit&(term2==4)].sum(),
        floorStillHere=np.isin(ids,a.basins(a.root/f'{seed}_7_lift').id).sum()))
pd.DataFrame(rows).to_csv(a.out/'attribution.csv',index=False,float_format='%.10g')
