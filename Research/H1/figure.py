"""Small vector comparison, rendered directly from the exported metrics."""
import pandas as pd
import numpy as np
from pathlib import Path
import matplotlib as mpl
import matplotlib.pyplot as plt
p=Path(__file__).parent
x=pd.read_csv(p/'downstream.csv')
x=x[x.variant.isin(['carve','carveLift'])]
mpl.rcParams.update({'svg.fonttype':'none','svg.hashsalt':'H1','font.family':'DejaVu Sans',
                     'font.size':10,'text.color':'#193042','axes.labelcolor':'#354d60',
                     'xtick.color':'#354d60','ytick.color':'#193042'})
fig,(a,b)=plt.subplots(1,2,figsize=(10,4.0))
fig.subplots_adjust(left=.12,bottom=.23,top=.75,right=.96,wspace=.31)
before=x[x.variant=='carve'].set_index('seed').sort_values('length',ascending=False)
after=x[x.variant=='carveLift'].set_index('seed').loc[before.index]
for ax in [a,b]:
    ax.set_yticks(range(5),before.index)
    ax.set_ylim(4.5,-.5)
    ax.spines[:].set_visible(False)
    ax.tick_params(length=0,pad=6)
    ax.grid(axis='x',color='#d9e3eb',linewidth=.65)
    ax.set_axisbelow(True)
for i,(l,r) in enumerate(zip(before.length,after.length)):
    a.plot([l,r],[i,i],color='#9aadb8',linewidth=2)
    a.scatter([l,r],[i,i],color=['#49627b','#007c74'],s=42,zorder=3)
    a.text(r+1,i,f'{r/l-1:+.0%}',va='center',fontsize=9)
a.set_xlim(0,44)
a.set_title('Raw channel length',loc='left',fontweight='bold',pad=10)
a.set_xlabel('Planet units, summed over extracted arcs',labelpad=9)
b.barh(np.arange(5)+.12,after.corridorFlip*100,height=.2,color='#bc5428')
b.barh(np.arange(5)-.12,after.lakeFlip*100,height=.2,color='#007c74')
b.set_xlim(0,2.1)
b.set_xticks(np.arange(0,2.1,.5))
b.set_title('Change in ocean delivery status',loc='left',fontweight='bold',pad=10)
b.set_xlabel('Share of common exposed area (%)',labelpad=9)
fig.text(.035,.925,'Sparse lifts before three carving passes',fontsize=15,fontweight='bold')
for x0,label,c in [(.12,'Carving only','#49627b'),(.275,'Lift then carve','#007c74'),(.595,'After lake routing','#007c74'),(.77,'After primary corridors','#bc5428')]:
    fig.text(x0,.845,label,color=c,fontweight='bold',fontsize=9)
fig.text(.035,.035,'Five paired seeds  /  L6 simulation, L7 render  /  Standalone C# extraction  /  No ribbon rendering or supplemental shore fitting',fontsize=9)
fig.savefig(p/'paired.svg',metadata={'Date':None})
svg=p/'paired.svg'
svg.write_text('\n'.join(line.rstrip() for line in svg.read_text().splitlines())+'\n')
