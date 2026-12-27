"""Audit paired dumps, including unchanged verified catchments and rejected proposals."""
from measure import Case, Counter, csvout, Path, np, p90, csv, sys, json, hashlib, Q
from itertools import zip_longest
import gzip

root,out=map(Path,sys.argv[1:3])
out.mkdir(exist_ok=True)
seeds=list(map(int,sys.argv[3:])) or [123456,283,42,987654,20261209]
stages=[]; results=[]; guards=[]; routes=[]; traces=[]; findings=[]; parcels=[]
def digest(file):
    with file.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
def compare(a,b,phase,case):
    def stage(x):
        return 'before' if phase=='before' or x.meta['Failure'] else 'proposed'
    def body(r):
        if r[2] in ('DirectOcean','OceanViaLakes'):return 'sea:'+r[5]
        if r[4]!='-1':return 'lake:'+r[4]
        return r[3] if r[2]=='InlandClosed' else 'unknown:'+r[3]
    counts=Counter()
    with a.file(stage(a)).open() as left,b.file(stage(b)).open() as right:
        for x,y in zip_longest(left,right):
            if x==y:continue
            u,v=x.strip().split(','),y.strip().split(',')
            assert u[0]==v[0] and u[7:]==v[7:]
            newUnknown=v[2]=='Unresolved' and u[2]!='Unresolved'
            changed=body(u)!=body(v)
            counts['changed']+=1
            counts['body']+=int(changed)
            counts['newUnknown']+=int(newUnknown)
            counts['area']+=float(u[7])*changed
            counts['terminal']+=int(u[3]!=v[3])
            parcels.append([*case,phase,u[0],*u[7:],*u[1:7],*v[1:7],body(u),body(v)])
    return counts

def check(seed,level):
    def read(arm):return Case(root,seed,level,arm)
    a,b,c=map(read,'ABC')
    directions=np.fromfile(a.file('mesh'),'<f4').reshape(-1,3)
    pair={'seed':seed,'level':level}
    bases={}
    for arm,x in zip(['A','B','C','repeat'],[a,b,c,read('repeat')]):
        m=x.meta
        files={f:digest(x.file(f)) for f in 'json height basin lake before proposed links paths source issues trace'.split()}
        if arm=='A':bases=files
        if arm in ('repeat','C'):assert files==bases,(x.stem,[k for k in files if files[k]!=bases[k]])
        secs,alloc,peak=x.file('time').read_text().split(',')
        stages.append(dict(**pair,arm=arm,seconds=secs,allocatedBytes=alloc,processPeak=peak,**files,
            **{k:m[k] for k in 'simulation marine mapping carved input tin corridorMesh sediment ribbon snapshot'.split()}))
        if arm=='repeat':continue
        row=x.metrics(directions)
        source=x.table('source')
        assert len(source)==len(x.src)==m['networks']
        clipped=[r for r in source.values() if r[5]=='False' and int(r[2])>=0 and int(r[3])<2]
        linked=sum('lake:'+r[2] in x.p for r in clipped)
        lakes=[k for k in x.p if k.startswith('lake:')]
        lakeWalks=[x.walk(k) for k in lakes]
        directGap=Counter()
        for k in x.p:
            if k.startswith('bed:'):continue
            target,status,reason,dist,terminal=x.links[k]
            if status in ('Gap','ExtractionAmbiguity','Unresolved'):
                directGap[reason]+=1
                findings.append(dict(**pair,arm=arm,route=k,receiver=target,status=status,reason=reason,distance=dist))
        for issue in x.file('issues').read_text().splitlines():
            findings.append(dict(**pair,arm=arm,route='',status='issue',reason=issue))
        common=a.high&x.src.keys()
        def valid(o):return sum(o.reach[i][1] for i in common)
        results.append(dict(**pair,arm=arm,**row,
            clipped=len(clipped),withLakeRibbon=linked,postClipLength=sum(float(r[4]) for r in source.values()),
            lakeStarts=len(lakes),lakeP90=p90([v[0] for v in lakeWalks]),lakeValid=sum(v[1] for v in lakeWalks),
            directGaps=str(dict(sorted(directGap.items()))),highA=len(a.high),matched=len(common),
            validRef=valid(a),validMatched=valid(x),lostHigh=len(a.high-common),
            **{k:v for k,v in m.items() if k not in stages[-1]}))
        for i,k in x.src.items():
            length,ok,end,beds,route=x.reach[i]
            routes.append([seed,level,arm,i,int(i in a.high),*source[i],length,ok,end,beds,route])
    flags=[]
    def reject(key,ids):
        if ids:flags.append(key+'='+'/'.join(map(str,sorted(ids))))
    trials=b.table('trace')
    policy=b.table('policy')
    assert set(trials)=={i for i,r in policy.items() if r==['trial']}==set(np.flatnonzero(a.h!=b.h))
    for i,r in trials.items():traces.append(dict(**pair,id=i,ok=r[0],end=r[1],points=r[2],floor=r[3],spill=r[4],lift=r[5],last=r[6],facet=r[7]))
    reject('trace',[i for i,r in trials.items() if r[0]!='True'])
    reject('frozen',[k for k in 'simulation marine mapping carved'.split() if a.meta[k]!=b.meta[k]])
    for ext,key,n in [('basin','protectedGeometry',None),('lake','protectedFlow',4)]:
        u,v=a.table(ext),b.table(ext)
        reject(key,[i for i in (u.keys()|v.keys())-trials.keys() if u.get(i,[])[:n]!=v.get(i,[])[:n]])
        reject('stillPresent'+ext,v.keys()&trials.keys())
    issues=lambda x:set(x.file('issues').read_text().splitlines())
    reject('issue',issues(b)-issues(a))
    reject('lostNetwork',[i for i,v in a.reach.items() if v[1] and (i not in b.reach or not b.reach[i][1])])
    def states(x):
        key={v:'source:'+str(k) for k,v in x.src.items()}
        return {key.get(k,k):x.links[k][1] for k in x.p if k in x.links}
    l,r=states(a),states(b)
    reject('lostContact',[k for k in l if l[k] in ('Closed','Contact') and r.get(k) not in ('Closed','Contact')])
    reject('newBreak',[k for k in r if r[k] not in ('Closed','Contact') and l.get(k)!=r[k]])
    reject('accounting',[k for k in ('Failure','FlowConservationErrors','InvalidMemberships','DuplicateMemberships','CycleNodes','HydrologyUphillSegments') if b.meta[k]])
    if abs(b.meta['Residual'])>b.meta['tol']:flags.append('residual')
    if b.meta['ExtractionAmbiguities']>a.meta['ExtractionAmbiguities']:flags.append('ambiguities')
    stats={}
    for phase in ('before','final'):
        counts=compare(a,b,phase,[seed,level])
        for k in ['changed','terminal','body','newUnknown','area']:stats[phase+'_'+k]=counts[k]
        if counts['body'] or counts['newUnknown']:flags.append(phase+'Capture')
    guards.append(dict(**pair,**Counter(v[0] for v in policy.values()),**stats,
        changedSelection=len(set(a.meta['selection'])^set(b.meta['selection'])),
        outcome='reject' if flags else 'unchanged' if not trials else 'pending',reasons=';'.join(flags)))
    if seed==42 and level==7:
        info={arm:dict(floor=float(x.h[90742]),neighbor=float(x.h[22753]),unit=directions[90742].tolist(),
            basin=x.table('basin')[90742],lake=x.table('lake').get(90742)) for arm,x in zip('ABC',[a,b,c])}
        (out/'regression.json').write_text(json.dumps(info,indent=2)+'\n')
    print(guards[-1],flush=True)

for seed in seeds:
    for level in [6,7]:check(seed,level)
    assert len({r['simulation'] for r in stages if r['seed']==seed})==1
    assert len({r['marine'] for r in stages if r['seed']==seed})==1
for name,data in [('stages',stages),('metrics',results),('guards',guards),('traces',traces),('issues',findings)]:
    csvout(out/(name+'.csv'),data)
def packed(name,header,rows):
    with (out/(name+'.csv.gz')).open('wb') as file,gzip.GzipFile(fileobj=file,mode='wb',mtime=0) as f:
        f.write((header+'\n').encode())
        for row in rows:f.write((','.join(map(str,row))+'\n').encode())
packed('paths','seed,level,arm,source,highA,raw,rawPoints,receivingLake,postPoints,postLength,emitted,connected,valid,end,beds,path',routes)
packed('parcels','seed,level,stage,id,area,x,y,z,firstA,typeA,terminalA,lakeA,seaA,corridorA,firstB,typeB,terminalB,lakeB,seaB,corridorB,bodyA,bodyB',parcels)
