"""Exploratory attribution after the locked comparison. Do not score alternative paths as recoveries."""
from measure import Case, Path, Counter, csvout, np, sys
root,out=map(Path,sys.argv[1:])
rows=[]; changes=[]
for seed in [123456,283,42,987654,20261209]:
    for level in [6,7]:
        a,b=[Case(root,seed,level,arm) for arm in 'AB']
        for x in [a,b]:
            group=Counter()
            for i,r in x.table('source').items():
                if r[5]!='False' or int(r[2])<0:continue
                k='lake:'+r[2]
                length,valid,end,_,_=x.walk(k)
                group['clipped']+=1
                group['downstreamValid']+=int(valid)
                group['shore']+=int(end=='Contact')
                group['closed']+=int(end=='Closed')
                if i in a.high:
                    group['highClipped']+=1
                    group['highDownstreamValid']+=int(valid)
            for k in x.p:
                if k.startswith('bed:'):continue
                target,status,reason,dist,terminal=x.links[k]
                if not target and terminal.startswith('OceanCoast'):
                    group['shoreChecks']+=1
                    group['shoreFailures']+=int(status!='Contact')
                if target.startswith('lake:'):
                    group['bedChecks']+=1
                    group['bedFailures']+=int(status!='Contact')
                    if status=='Gap' and float(dist)>.001:group['bedGapGt001']+=1
            rows.append(dict(seed=seed,level=level,arm='A' if x is a else 'B',**group))
        u,v=a.table('lake'),b.table('lake')
        for i in sorted(u.keys()&v.keys()):
            if u[i][:4]==v[i][:4]:continue
            k='lake:'+str(i)
            def route(x):
                target,status,reason,dist,terminal=x.links[k]
                if target.startswith('network:'):
                    target='source:'+str(next(i for i,s in x.src.items() if s==target))
                return target or terminal,status,x.walk(k)[2]
            ar,ast,ae=route(a)
            br,bst,be=route(b)
            changes.append(dict(seed=seed,level=level,protected=i,runoffA=u[i][2],runoffB=v[i][2],
                sameSet=u[i][3]==v[i][3],sameTerminal=u[i][1]==v[i][1],
                nextA=ar,nextB=br,contactA=ast,contactB=bst,chainA=ae,chainB=be))
csvout(out/'handoff.csv',rows)
csvout(out/'receivers.csv',changes)

# Audit indirect ownership, including parcels whose first lake and terminal both stayed fixed.
import hashlib,csv
def members(x,table):
    owners={i:set() for i in table}
    info={}
    for row in csv.reader(x.file('before').open()):
        i,first=int(row[0]),int(row[1])
        if first<0:continue
        info[i]=[first,*row[7:]]
        while first>=0:
            assert i not in owners[first]
            owners[first].add(i)
            first=int(table[first][0])
    for i,ids in owners.items():
        raw=np.array(sorted(ids),dtype='<i4').tobytes()
        assert hashlib.sha256(raw).hexdigest().upper()==table[i][3]
    return owners,info
spatial=[]
for seed in [123456,283,42,987654,20261209]:
    for level in [6,7]:
        a,b=[Case(root,seed,level,arm) for arm in 'AB']
        u,ia=members(a,a.table('lake'))
        v,ib=members(b,b.table('lake'))
        for i in sorted(u.keys()&v.keys()):
            for p in sorted(u[i]^v[i]):
                _,area,x,y,z=ia.get(p,ib.get(p))
                spatial.append(dict(seed=seed,level=level,protected=i,parcel=p,
                    firstA=ia.get(p,[-1])[0],firstB=ib.get(p,[-1])[0],change='gain' if p in v[i] else 'loss',
                    area=area,x=x,y=y,z=z))
csvout(out/'membership.csv',spatial)
