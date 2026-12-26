"""Cross-check replays and summarize spatial attribution and post-fit mouths."""
from measure import Path, sys, np, csv, csvout, Counter, cKDTree, json
import gzip

root,out=map(Path,sys.argv[1:3])
def identical(x,y):
    assert x.read_bytes()==y.read_bytes(),(x,y)
for arm in 'AB':
    for start in ('cold','warm'):
        identical(root/'profile'/f'{arm}_{start}.json',root/'final'/f'123456_7_{arm}.json')
mouths=[]; spatial=[]
p=list(csv.DictReader(gzip.open(out/'parcels.csv.gz','rt')))
for s in (123456,283,42,987654,20261209):
    name=f'{s}_7_A'
    for ext in ('json','paths','links','issues','source'):
        identical(root/'coasts'/f'{name}.{ext}',root/'final'/f'{name}.{ext}')
    if s in (123456,283):
        for arm in 'AB':
            for ext in ('paths','links','height','before','proposed'):
                identical(root/'dev'/f'{s}_7_{arm}.{ext}',root/'final'/f'{s}_7_{arm}.{ext}')
    for row in csv.reader((root/'coasts'/f'{name}.mouths').open()):
        mouths.append(dict(seed=s,**dict(zip('visualSeed route source status shell wetMargin fittedHere preMax postMax tolerance'.split(),row,strict=True))))
    for level in (6,7):
        stem=root/'final'/f'{s}_{level}_A'
        pos=np.fromfile(stem.with_suffix('.mesh'),'<f4').reshape(-1,3)
        edits=[int(t[0]) for t in csv.reader((root/'final'/f'{s}_{level}_B.trace').open())]
        for stage in ['before','final']:
            cases=[r for r in p if int(r['seed'])==s and int(r['level'])==level and r['stage']==stage]
            if not cases:continue
            directions=np.array([[float(r[k]) for k in 'xyz'] for r in cases])
            dst=16*np.arcsin(cKDTree(pos[edits]).query(directions)[0]/2)
            for label,idx in [('first',[j for j,r in enumerate(cases) if r['firstA']!=r['firstB']]),
                              ('other',[j for j,r in enumerate(cases) if r['firstA']==r['firstB']])]:
                if not idx:continue
                spatial.append(dict(seed=s,level=level,stage=stage,kind=label,parcels=len(idx),
                    bodyChanges=sum(cases[j]['bodyA']!=cases[j]['bodyB'] for j in idx),
                    viaCorridor=sum(cases[j]['corridorA']=='True' for j in idx),
                    area=sum(float(cases[j]['area']) for j in idx),
                    nearestMedian=np.median(dst[idx]),nearestMax=max(dst[idx])))
csvout(out/'mouths.csv',mouths)
csvout(out/'spatial.csv',spatial)
print('direct mouths',Counter((r['route'].split(':')[0],r['status'],r['shell']) for r in mouths))
print('ordinary material climbs',[(r['seed'],r['source'],r['preMax'],r['postMax']) for r in mouths
    if r['source']!='-1' and float(r['postMax'])>float(r['tolerance'])])

# Distinguish quantile movement from changes to the same emitted paths.
from measure import p90
paths=list(csv.DictReader(gzip.open(out/'paths.csv.gz','rt')))
rows=[]
for seed in ('123456','283','42','987654','20261209'):
    for level in ('6','7'):
        a,b=[{i['source']:i for i in paths if i['seed']==seed and i['level']==level and i['arm']==arm} for arm in 'AB']
        common=a.keys()&b.keys()
        high=[i for i in common if a[i]['highA']=='1']
        emitted=[i for i in common if a[i]['emitted']==b[i]['emitted']=='True']
        values=lambda x:[float(x[i]['connected']) for i in emitted]
        diffs=np.abs(np.array(values(a))-values(b))
        rows.append(dict(seed=seed,level=level,matchedHigh=len(high),changedValidity=sum(a[i]['valid']!=b[i]['valid'] for i in high),
            matchedEmit=len(emitted),changedLength=int(sum(diffs>1e-6)),maxAbsDelta=max(diffs),
            commonP90A=p90(values(a)),commonP90B=p90(values(b))))
csvout(out/'matched.csv',rows)
