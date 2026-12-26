"""Directed emitted network analysis. Never bridge a missing or merely logical reach."""
from pathlib import Path
from collections import Counter, defaultdict
from functools import cached_property
import numpy as np
from scipy.spatial import cKDTree
import math, json, hashlib, csv, sys

Q=8*4*math.pi*64/40962
def unit(x):
    return x/np.linalg.norm(x,axis=-1,keepdims=True)
def chain(p):
    d=np.linalg.norm(np.diff(unit(p),axis=0),axis=1)
    return np.r_[0,np.cumsum(16*np.arcsin(d/2))]
def paths(path):
    out=defaultdict(list)
    for line in path.read_text().splitlines():
        key,data=line.split(',',1)
        out[key].append(np.fromstring(data,sep=',').reshape(-1,3))
    return out
def total(path):
    return sum(chain(p)[-1] for ps in paths(path).values() for p in ps)
def calibrate(root):
    arms=['A','C7.75','C8.25','C7.5','C8.5','B']
    lengths={a:[float(total(root/f'{s}_7_{a}.paths')) for s in (123456,283)] for a in arms}
    winner=min(arms[:-1], key=lambda k:abs(sum(lengths[k])-sum(lengths['B'])))
    return {'cells':8 if winner=='A' else float(winner[1:]),'lengths':lengths}

def join(point,p):
    # Closest point on a polyline in emitted xyz, preserving downstream direction.
    a,b=p[:-1],np.diff(p,axis=0)
    f=np.clip(((point-a)*b).sum(1)/np.maximum((b*b).sum(1),1e-30),0,1)
    q=a+f[:,None]*b
    d=np.linalg.norm(q-point,axis=1)
    i=np.argmin(d)
    return d[i],np.vstack([q[i],p[i+1:]])

def csvout(path,rows):
    if not rows:return
    with path.open('w') as f:
        writer=csv.DictWriter(f,fieldnames=list(dict.fromkeys(k for r in rows for k in r)),lineterminator='\n')
        writer.writeheader()
        writer.writerows(rows)

def p90(v):
    return sorted(v)[math.ceil(.9*len(v))-1] if v else None

class Case:
    def __init__(self,root,seed,level,arm):
        self.stem=root/f'{seed}_{level}_{arm}'
        self.meta=json.loads(self.file('json').read_text())
        self.h=np.fromfile(self.file('height'),'<f4')
        self.p=paths(self.file('paths'))
        self.links={}
        self.src={}
        self.high=set()
        for row in csv.reader(self.file('links').open()):
            k,target,status=row[:3]
            self.links[k]=(target,status,','.join(row[3:-4]),row[-4],row[-1])
            if k.startswith('network:'):
                i=int(row[-3])
                assert i not in self.src
                self.src[i]=k
                if float(row[-2])>=2*Q:self.high.add(i)
        self.reach={i:self.walk(k) for i,k in self.src.items()}
    def file(self,ext):
        return Path(str(self.stem)+'.'+ext)
    def table(self,ext):
        return {int(i):row for i,*row in csv.reader(self.file(ext).open())}
    def walk(self,start):
        # Return length, valid closure, first obstruction, bed count and route.
        k=start
        if k not in self.p:return 0,False,'absentSource',0,k
        p=self.p[k][0]
        length=0
        beds=0
        visited=[]
        while k not in visited:
            visited.append(k)
            length+=chain(p)[-1]
            target,status,reason,_,_=self.links[k]
            if status=='Closed' or (status=='Contact' and not target):
                return length,True,status,beds,'>'.join(visited)
            if status!='Contact':
                return length,False,status+':'+reason,beds,'>'.join(visited)
            end=p[-1]
            if target.startswith('lake:'):
                bed='bed:'+target.split(':')[1]
                # Later crossings may join earlier ones inside this bed.
                choices=self.p.get(bed,[])
                while choices:
                    j,(distance,rest)=min(((i,join(end,x)) for i,x in enumerate(choices)),key=lambda x:x[1][0])
                    if distance>16e-6:break
                    length+=chain(rest)[-1]
                    end=rest[-1]
                    beds+=1
                    choices=choices[:j]
                if target not in self.p and self.links[target][1]=='Closed':
                    return length,True,'Closed',beds,'>'.join(visited+[target])
            if target not in self.p:
                return length,False,'noReceiver:'+target.split(':')[0],beds,'>'.join(visited+[target])
            distance,p=join(end,self.p[target][0])
            if distance>16e-6:
                return length,False,'centreGap:'+target.split(':')[0],beds,'>'.join(visited+[target])
            k=target
        return length,False,'cycle',beds,'>'.join(visited)
    def metrics(self,directions):
        lengths=Counter()
        for k,ps in self.p.items():
            lengths[k.split(':')[0]]+=sum(chain(p)[-1] for p in ps)
        emit=set(self.src.values())&self.p.keys()
        incoming=defaultdict(list)
        for k,(target,status,*_) in self.links.items():
            if k in emit and target in emit and status=='Contact':
                incoming[target].append(k)
        def order(k):
            # Receiver continues its own source strand. Sort actual tributaries by station.
            p=self.p[k][0]
            current=1
            for other in sorted(incoming[k],key=lambda j:-chain(join(self.p[j][0][-1],p)[1])[-1]):
                o=order(other)
                current=max(o,current)+(o==current)
            return current
        orders=Counter(order(k) for k in emit)
        turns=[]
        centers=[]
        isolated=0
        for k in sorted(emit):
            p=self.p[k][0]
            s=chain(p)
            if s[-1]<.16 and not incoming[k] and self.links[k][0] not in emit:isolated+=1
            t=np.arange(0,s[-1],.08)
            if len(t)<3:continue
            u=unit(np.array([np.interp(t,s,a) for a in p.T].copy()).T)
            a,b,c=u[:-2],u[1:-1],u[2:]
            turns.extend(np.degrees(np.arccos(np.clip((unit(np.cross(a,b))*unit(np.cross(b,c))).sum(1),-1,1))))
            side=unit(np.cross(b,c-a))
            centers.extend(np.stack([b,unit(b+.01*side),unit(b-.01*side)],1))
        relief=[]
        if centers:
            # Smoothed cross-section proxy on post-carve vertices, not bed mesh.
            d,j=cKDTree(directions).query(centers,k=3)
            z=np.average(self.h[j],axis=2,weights=1/np.maximum(d,1e-9)**2)
            relief=np.mean(z[:,1:],axis=1)-z[:,0]
        issues=Counter(x.split(',')[0] for x in self.file('issues').read_text().splitlines())
        states=Counter(x[2] for x in self.reach.values())
        return dict(total=sum(lengths.values()),**{k:lengths[k] for k in ['network','lake','bed','corridor']},
            emitted=len(emit),p90=p90([v[0] for i,v in self.reach.items() if self.src[i] in emit]),
            good=sum(v[1] for v in self.reach.values()),closed=states['Closed'],shore=states['Contact'],
            viaBed=sum(v[3]>0 for v in self.reach.values()),short=isolated,shortDensity=isolated/sum(lengths.values()),
            joins=sum(map(len,incoming.values())),orders=str(sorted(orders.items())),turnN=len(turns),
            turnMedian=np.median(turns) if turns else None,turn90=p90(turns),
            reliefMedian=np.median(relief) if len(relief) else None,gapFacets=issues['gap'],
            stop=str(dict(sorted(states.items()))))
if __name__=='__main__':
    root=Path(sys.argv[1])
    if len(sys.argv)==2:print(json.dumps(calibrate(root),indent=2))
    else:
        for s in sys.argv[2:]:
            a=Case(root,s,7,'A')
            b=Case(root,s,7,'B')
            for x in [a,b]:
                print(s,x.metrics(np.fromfile(a.file('mesh'),'<f4').reshape(-1,3)))
