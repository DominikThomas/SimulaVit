"""Plot arm-level and paired E3 results on their matched seed blocks."""
import argparse
from collections import defaultdict
import csv
import json
import math
from pathlib import Path

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
from matplotlib.lines import Line2D

TREATMENTS=("m010u050","m010u100","m050u050","m050u100","passive")
LABELS=("0.1 × 0.5","0.1 × 1.0","0.5 × 0.5","0.5 × 1.0","Passive only")
COLORS=("#0072B2","#00A18C","#CC6A24","#9054A8","#263345")
METRIC_GROUPS=("upgrade_at_mutation_0.1","upgrade_at_mutation_0.5","passive_minus_matched_active")


def csv_groups(root,name):
    groups=defaultdict(list)
    with (root/name).open(newline="",encoding="utf-8-sig") as file:
        for row in csv.DictReader(file):
            groups[int(row["world_seed"]),row["treatment"]].append(row)
    return groups


def heading(fig,title,subtitle):
    fig.suptitle(title, x=.065, y=.985, ha="left", fontsize=20, fontweight="bold")
    fig.text(.065,.985-.52/fig.get_figheight(),subtitle,ha="left",fontsize=9.5,color="#455569")


def save(fig,path):
    fig.savefig(path,dpi=165,facecolor="white")
    plt.close(fig)


def add_arm_grid(axes,seeds):
    for i,seed in enumerate(seeds):
        for j,label in enumerate(LABELS):
            ax=axes[i][j]
            if i==0:
                ax.set_title(label, fontsize=11, loc="center")
            if j==0:
                ax.annotate(f"{seed}"+(" · E2" if seed==123456 else " · E3"), (0.0,1.08),
                            xycoords="axes fraction", fontsize=8.5, ha="left", va="bottom",
                            color="#4D6175")


def chart_photo(root,seeds,tracks):
    fig,axes=plt.subplots(len(seeds),5,figsize=(16,9.3),sharex=True,sharey=True,squeeze=False)
    add_arm_grid(axes,seeds)
    for i,seed in enumerate(seeds):
        for j,treatment in enumerate(TREATMENTS):
            ax=axes[i][j]
            rows=tracks[seed,treatment]
            t=[float(r["observation_s"]) for r in rows]
            photo=[int(r["Photosynthesis"]) for r in rows]
            origins=[int(r["cumulative_photo_origins"]) for r in rows]
            cap=[k for k,r in enumerate(rows) if int(r["at_population_cap"])]
            if cap:
                ax.axvspan(t[cap[0]],3600,color="#E0EAF1",alpha=.7)
            ax.plot(t,photo,color="#CE7400",lw=1.5)
            ax.plot(t,origins,color="#156D9F",lw=1.4,linestyle="--")
            ax.set_yscale("symlog",linthresh=10)
            ax.set_yticks([0,10,100,1000,10000],["0","10","100","1k","10k"])
            ax.set_ylim(0,32000)
            ax.set_xlim(0,3600)
            ax.set_xticks([0,1200,2400,3600])
            ax.grid(axis="y")
    fig.subplots_adjust(left=.085,right=.983,bottom=.14,top=.84,hspace=.41,wspace=.22)
    fig.supxlabel("Simulated seconds after founder release",y=.045)
    fig.supylabel("Count · symmetric log scale",x=.021)
    handles=[Line2D([0],[0],color="#CE7400",label="Living photosynths"),
             Line2D([0],[0],color="#156D9F",linestyle="--",label="Cumulative independent origins"),
             Line2D([0],[0],color="#E0EAF1",lw=7,label="After first sampled population cap")]
    fig.legend(handles=handles,loc="lower center",bbox_to_anchor=(.52,.083),ncol=3,frameon=False)
    heading(fig,"Photosynthetic mutation supply and population trajectories",
            "Rows are independent worlds. Columns preserve the within-world treatment pairing.")
    save(fig,root/"photosynthesis-trajectories.png")


def chart_sites(root,seeds,sites):
    fig,axes=plt.subplots(len(seeds),5,figsize=(16,9.1),sharex=True,sharey=True,squeeze=False)
    add_arm_grid(axes,seeds)
    for i,seed in enumerate(seeds):
        for j,treatment in enumerate(TREATMENTS):
            ax=axes[i][j]
            bins=defaultdict(int)
            for row in sites[seed,treatment]:
                bins[int(row["layer"]),float(row["longitude_degrees"]),float(row["latitude_degrees"])]+=int(row["events"])
            for layer in (0,1):
                values=[(lon,lat,count) for (z,lon,lat),count in bins.items() if z==layer]
                ax.scatter([row[0] for row in values],[row[1] for row in values],
                           s=[9+13*math.sqrt(row[2]) for row in values],
                           color=("#0072B2","#D65D07")[layer],edgecolor="white",linewidth=.25,alpha=.72)
            ax.text(.98,.04,f"{sum(bins.values()):,} events",transform=ax.transAxes,
                    ha="right",va="bottom",fontsize=8,color="#34465A")
            ax.set_xlim(-180,180)
            ax.set_ylim(-90,90)
            ax.set_xticks([-150,0,150])
            ax.set_yticks([-60,0,60])
            ax.grid()
    fig.subplots_adjust(left=.085,right=.983,bottom=.12,top=.83,hspace=.39,wspace=.22)
    fig.supxlabel("Planet-local longitude · degrees",y=.036)
    fig.supylabel("Planet-local latitude · degrees",x=.021)
    handles=[Line2D([0],[0],marker="o",color=color,label=f"Layer {i}",linestyle="None")
             for i,color in enumerate(("#0072B2","#D65D07"))]
    fig.legend(handles=handles,loc="lower center",bbox_to_anchor=(.52,.069),ncol=2,frameon=False)
    heading(fig,"Independent photosynthetic mutation origins",
            "Points mark birth-site cells. Larger markers indicate repeated mutations at the same site. Compare geography within each row.")
    save(fig,root/"mutation-geography.png")


def chart_paired(root,seeds,csv_path):
    with csv_path.open(encoding="utf-8-sig",newline="") as file:
        rows={(int(r["world_seed"]),r["contrast"]):r for r in csv.DictReader(file)}
    fig,axes=plt.subplots(2,2,figsize=(13.2,8.0))
    panels=((axes[0][0],"d_normalized_passive_arrivals","Passive arrival rate difference",
             "Arrivals per million passive H organism-seconds",METRIC_GROUPS[:2]),
            (axes[0][1],"d_abs_late_vs_initial_origin_gap_per_600_s","Increase in origin divergence after 1,200 s",
             "Late minus initial absolute gap per 600 sim seconds",METRIC_GROUPS[:2]),
            (axes[1][0],"d_full_origins","Full-window origins",
             "Difference in independent origins",METRIC_GROUPS),
            (axes[1][1],"d_mean_photo_abundance","Photosynthetic abundance",
             "Difference in time-weighted mean organisms",METRIC_GROUPS))
    labels=("#0081A9","#C76922","#293943")
    for ax,key,title,yaxis,groups in panels:
        ax.set_title(title,loc="left")
        ax.axhline(0,color="#607385",linewidth=.8)
        for j,name in enumerate(groups):
            pos=[i+(j-(len(groups)-1)/2)*.14 for i in range(len(seeds))]
            xs=[];ys=[]
            for x,seed in zip(pos,seeds):
                entry=rows[seed,name].get(key)
                if entry:
                    xs.append(x);ys.append(float(entry))
            ax.scatter(xs,ys,s=48,color=labels[j],edgecolors="white",linewidths=.5,zorder=3)
        ax.set_xticks(range(len(seeds)),[str(s) for s in seeds])
        ax.set_ylabel(yaxis,fontsize=8.5)
        ax.grid(axis="y")
    handles=[Line2D([0],[0],marker="o",color=color,linestyle="None",label=label)
             for color,label in zip(labels,("Higher upgrade, mutation 0.1","Higher upgrade, mutation 0.5","Passive minus matched active"))]
    fig.subplots_adjust(left=.11,right=.976,bottom=.14,top=.815,hspace=.39,wspace=.36)
    fig.legend(handles=handles,loc="lower center",bbox_to_anchor=(.53,.042),ncol=3,frameon=False)
    heading(fig,"Paired effects in each world",
            "Seed 123456 is the matched E2 archive. The other seeds are E3. Differences follow the sign in each contrast label.")
    save(fig,root/"paired-effects.png")


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("analysis",type=Path)
    root=parser.parse_args().analysis
    rows=json.loads((root/"arm-summary.json").read_text(encoding="utf-8"))
    seeds=list(dict.fromkeys(row["world_seed"] for row in rows))
    plt.rcParams.update({"font.family":"DejaVu Sans","font.size":9,"axes.spines.top":False,
                         "axes.spines.right":False,"grid.color":"#DCE5ED","grid.alpha":.75})
    chart_photo(root,seeds,csv_groups(root,"time-series.csv"))
    chart_sites(root,seeds,csv_groups(root,"mutation-origins.csv"))
    chart_paired(root,seeds,root/"paired-differences.csv")


if __name__=="__main__":
    main()

