"""Small SVG derived solely from the exported metrics and handoff tables."""
import csv
from pathlib import Path
out=Path(__file__).parent/'results'
def total(table,key,arm='A'):
    return sum(float(x[key] or 0) for x in csv.DictReader((out/(table+'.csv')).open())
               if x['level']=='7' and x['arm']==arm)
def m(k,arm='A'):return total('metrics',k,arm)
svg=['<svg xmlns="http://www.w3.org/2000/svg" width="800" height="336" viewBox="0 0 800 336">',
     '<rect width="800" height="336" fill="#f7fafb"/>',
     '<g font-family="system-ui,sans-serif" fill="#173442">']
def label(x,y,msg,size=15,bold=False):
    svg.append(f'<text x="{x}" y="{y}" font-size="{size}" font-weight="{650 if bold else 400}">{msg}</text>')
def bar(x,y,w,h,fill):
    svg.append(f'<rect x="{x}" y="{y}" width="{w:.3f}" height="{h}" fill="{fill}"/>')
label(24,30,'Where the emitted length comes from',21,True)
label(24,54,'L7   /   Five worlds pooled   /   Arc length in planet units',14)
palette=['#563e99','#1674a3','#129381','#bb7122']
keys=['network','lake','bed','corridor']
for i,k in enumerate(['River','Lake outlet','Bed crossing','Corridor']):
    x=[112,242,418,615][i]
    bar(x,74,12,12,palette[i])
    label(x+18,85,k,14,True)
for i,arm in enumerate('AB'):
    x=112
    y=101+i*38
    label(24,y+18,'A' if not i else 'B trial',16,True)
    for k,color in zip(keys,palette):
        width=m(k,arm)/m('total')*576
        bar(x,y,width,25,color)
        x+=width
    label(701,y+18,f'{m("total",arm):,.1f}',15,True)
label(24,203,'What happens to A’s raw river sources?',18,True)
label(24,229,f'{m("networks"):.0f} sources',16,True)
label(194,229,f'{m("emitted"):.0f} emit a river reach',16,True)
label(485,229,f'{m("clipped"):.0f} clip at lake entry',16,True)
label(194,256,f'{m("good"):.0f} reach storage or sea')
label(485,256,f'{total("handoff","downstreamValid"):.0f} have a valid downstream chain')
label(24,301,'Clipped sources are counted separately. A verified path from the lake outlet does',15)
label(24,322,'not establish a visible connection across the bed. Counts can share a downstream path.',15)
(out/'composition.svg').write_text('\n'.join(svg+['</g></svg>'])+'\n')
