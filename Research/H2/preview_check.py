"""Conservative partial screen of the optional Editor preview exports. Never authorizes promotion."""
from measure import Case, Path, sys, csv, csvout, p90
from itertools import zip_longest

root=Path(sys.argv[1])
rows=[]
for seed in sys.argv[2:]:
    for level in [6,7]:
        a,b,c,replay=[Case(root,seed,level,arm) for arm in ['A','B','C','repeat']]
        for x in [a,b,c,replay]:
            if not x.file('review').is_file():raise RuntimeError('Missing completed audit '+str(x.stem))
        for ext in 'frozen height storage floors links paths before final issues'.split():
            if not a.file(ext).read_bytes()==c.file(ext).read_bytes()==replay.file(ext).read_bytes():
                raise RuntimeError(f'{seed} L{level} failed {ext} parity')
        if a.file('frozen').read_bytes()!=b.file('frozen').read_bytes():raise RuntimeError('Frozen mismatch')
        edits={i for i,r in b.table('policy').items() if r==['trial']}
        flags=[]
        for ext in ('storage','floors'):
            u,v=a.table(ext),b.table(ext)
            for i in sorted((u.keys()|v.keys())-edits):
                if u.get(i)!=v.get(i):flags.append(f'{ext}-{i}')
        for stage in ['before','final']:
            with a.file(stage).open() as left,b.file(stage).open() as right:
                with b.file(stage+'.changes').open('w') as f:
                    for l,r in zip_longest(left,right):
                        if l==r:continue
                        if not l or not r or l.split(',')[:2]!=r.split(',')[:2]:
                            raise RuntimeError('Changed parcel inventory')
                        f.write(l.strip()+','+r)
                        if 'Unresolved' in r and 'Unresolved' not in l:flags.append('new unresolved')
                        if 'InlandClosed' in l+r and l.split(',')[2:6]!=r.split(',')[2:6]:flags.append('storage capture')
        for line in set(b.file('issues').read_text().splitlines())-set(a.file('issues').read_text().splitlines()):
            flags.append(line)
        for i,v in a.reach.items():
            if v[1] and (i not in b.reach or not b.reach[i][1]):flags.append(f'lost-{i}')
        matched=a.high&b.src.keys()
        def valid(x):return sum(x.reach[i][1] for i in matched)
        def tail(x):return p90([v[0] for i,v in x.reach.items() if x.src[i] in x.p])
        rows.append(dict(seed=seed,level=level,edits=len(edits),p90A=tail(a),p90B=tail(b),
            matchedHigh=len(matched),validA=valid(a),validB=valid(b),
            result='reject' if flags else 'pending review',flags=' '.join(sorted(set(flags)))))
csvout(root/'screen.csv',rows)
