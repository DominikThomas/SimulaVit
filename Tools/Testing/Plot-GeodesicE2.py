"""Render publication-sized comparisons from the consolidated E2 tables."""
import argparse
from collections import defaultdict
import csv
import json
from pathlib import Path
import math

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
from matplotlib.lines import Line2D
from matplotlib.ticker import EngFormatter, MaxNLocator


GROUP = ["#0072B2", "#009E73", "#D55E00", "#8F5CA4"]
DASH = ["-", "--", "-.", ":"]
METABOLISM = {"Hydrogenotrophy": "#0072B2", "Photosynthesis": "#D79400",
              "Fermentation": "#009E73", "SulfurChemosynthesis": "#AD4A75"}
RATES = [.01, .1, .5, 1.]
MATTER = ["O2", "H2", "CO2", "OrganicC", "CH4"]
FREQ = "Simulated seconds after founder release"


def style():
    plt.rcParams.update({
        "font.family": "DejaVu Sans", "font.size": 10, "axes.edgecolor": "#C7CCD2",
        "axes.spines.top": False, "axes.spines.right": False, "axes.labelcolor": "#233244",
        "text.color": "#172536", "axes.titleweight": "bold", "axes.titlepad": 8,
        "xtick.color": "#45566A", "ytick.color": "#45566A", "savefig.facecolor": "white",
        "grid.color": "#DAE1E9", "grid.alpha": .6, "axes.axisbelow": True,
    })


def finish(fig, target, title, caption):
    fig.suptitle(title, x=.06, ha="left", y=.98, fontsize=21, fontweight="bold")
    fig.text(.06, .98 - .53 / fig.get_figheight(), caption, ha="left", fontsize=10, color="#45566A")
    fig.savefig(target, dpi=170)
    plt.close(fig)


def curve(axis, xs, ys, **style_options):
    axis.plot(xs, ys, linewidth=1.4, **style_options)


def arm_panel(index, axes):
    return axes[index // 4][index % 4]


def arm_title(arm):
    return "PassiveDrift only" if arm["passive_only"] else f'Mutation {arm["locomotion_mutation"]:g}   Upgrade {arm["locomotion_upgrade"]:g}'


def plot_population(arms, series, directory):
    fig, axes = plt.subplots(5, 4, figsize=(15.4, 12.2), sharex=True, sharey=True)
    visible = {}
    for i, arm in enumerate(arms):
        ax = arm_panel(i, axes)
        rows = series[arm["arm"]]
        xs = [float(row["observation_s"]) for row in rows]
        ax.set_title(arm_title(arm), loc="left", fontsize=9)
        for key, color in {"population": "#657184", **METABOLISM}.items():
            ys = [int(row[key]) for row in rows]
            if max(ys) == 0:
                continue
            label = "Total" if key == "population" else key
            curve(ax, xs, ys, color=color, alpha=.9, zorder=2 if key == "population" else 3)
            visible[label] = color
        ax.set_yscale("symlog", linthresh=20)
        ax.set_ylim(0, 34000)
        ax.set_xlim(0,3600)
        ax.set_yticks([0,20,100,1000,10000,30000], ["0","20","100","1k","10k","30k"])
        ax.set_xticks([0,1200,2400,3600])
        ax.tick_params(labelbottom=i >= 12)
        ax.grid(axis="y")
    for j in (1,2,3):
        axes[4][j].axis("off")
    fig.subplots_adjust(left=.075, right=.985, bottom=.08, top=.88, hspace=.35, wspace=.23)
    fig.supxlabel(FREQ, x=.54, y=.025)
    fig.supylabel("Organisms · symmetric log scale", x=.023, y=.50)
    legend = [Line2D([0],[0],color=c,label=name,linewidth=2) for name,c in visible.items()]
    fig.legend(handles=legend, loc="lower center", bbox_to_anchor=(.66,.08), ncol=2, frameon=False)
    finish(fig, directory/"population-trajectories.png", "Population trajectories across the E2 matrix",
           "Seed 123456 · 1,000 founders per arm · 15-second snapshots · zero trajectories omitted in each panel")


def arm_encoding(arm):
    if arm["passive_only"]:
        return dict(color="#272A32", linestyle=(0,(5,2,1,2)), alpha=.92)
    return dict(color=GROUP[RATES.index(arm["locomotion_mutation"])],
                linestyle=DASH[RATES.index(arm["locomotion_upgrade"])], alpha=.7)


def plot_chemistry(arms, series, directory):
    fig, axes = plt.subplots(2, 3, figsize=(15.4, 7.5), sharex=True)
    for i, resource in enumerate(MATTER):
        ax = axes.flat[i]
        key = "ocean_" + resource
        for arm in arms:
            rows = series[arm["arm"]]
            xs = [float(row["observation_s"]) for row in rows]
            inventory = [float(row[key]) for row in rows]
            # Plot changes for large background reservoirs, levels for low-inventory compartments.
            ys = [y-inventory[0] for y in inventory] if resource in ("O2","CO2") else inventory
            curve(ax, xs, ys, **arm_encoding(arm))
        display = {"O2":"O₂", "H2":"H₂", "CO2":"CO₂", "CH4":"CH₄", "OrganicC":"Dissolved organic carbon"}[resource]
        ax.set_title(display + (" change from release" if resource in ("O2","CO2") else " inventory"), loc="left")
        if resource == "CH4" and all(float(row[key]) == 0 for rows in series.values() for row in rows):
            ax.set_ylim(-.02,.02)
            ax.set_yticks([0])
            ax.text(.5,.75,"Zero in all arms",ha="center",transform=ax.transAxes,color="#45566A")
        ax.yaxis.set_major_formatter(EngFormatter(sep=""))
        ax.set_xlim(0,3600)
        ax.set_xticks([0,1200,2400,3600])
        ax.tick_params(labelbottom=True)
        ax.grid(axis="y")
    key_ax=axes.flat[-1]
    key_ax.axis("off")
    handles=[Line2D([0],[0],color=c,label=f"Mutation {r:g}") for r,c in zip(RATES,GROUP)]
    handles+=[Line2D([0],[0],color="#45566A",linestyle=d,label=f"Upgrade {r:g}") for r,d in zip(RATES,DASH)]
    handles+=[Line2D([0],[0],label="PassiveDrift only",**arm_encoding(arms[-1]))]
    key_ax.legend(handles=handles, loc="center", ncol=2, frameon=False, handlelength=3)
    fig.subplots_adjust(left=.085,right=.98,bottom=.12,top=.83,hspace=.41,wspace=.31)
    fig.supxlabel(FREQ, y=.045)
    fig.supylabel("Dissolved inventory · concentration × km³", x=.025)
    finish(fig, directory/"environmental-trajectories.png", "Ocean chemistry across the E2 matrix",
           "Each trace is an arm. O₂ and CO₂ show change from the common founder-release inventory.")


def plot_atmosphere(arms, series, directory):
    fig, axes = plt.subplots(2, 2, figsize=(14.5, 7.5), sharex=True)
    titles = {"O2":"O₂ change from release", "H2":"H₂ inventory", "CO2":"CO₂ change from release", "CH4":"CH₄ inventory"}
    for ax, (resource, title) in zip(axes.flat, titles.items()):
        key = "atmosphere_" + resource
        for arm in arms:
            rows = series[arm["arm"]]
            xs = [float(row["observation_s"]) for row in rows]
            inventory = [float(row[key]) for row in rows]
            values = [value-inventory[0] for value in inventory] if resource in ("O2","CO2") else inventory
            curve(ax, xs, values, **arm_encoding(arm))
        if resource == "CH4" and all(float(row[key]) == 0 for rows in series.values() for row in rows):
            ax.set_ylim(-.02,.02)
            ax.set_yticks([0])
            ax.text(.5,.75,"Zero in all arms",ha="center",transform=ax.transAxes,color="#45566A")
        ax.set_title(title,loc="left")
        ax.set_xlim(0,3600)
        ax.set_xticks([0,1200,2400,3600])
        ax.yaxis.set_major_formatter(EngFormatter(sep=""))
        ax.grid(axis="y")
    fig.subplots_adjust(left=.085,right=.98,bottom=.12,top=.83,hspace=.41,wspace=.31)
    fig.supxlabel(FREQ,y=.045)
    fig.supylabel("Atmospheric inventory · concentration × km³", x=.025)
    finish(fig,directory/"atmospheric-trajectories.png","Atmospheric chemistry across the E2 matrix",
           "Arm colors and line styles match the ocean chemistry figure. O₂ and CO₂ show change from founder release.")


def plot_geography(arms, series, directory):
    fig, axes = plt.subplots(5, 4, figsize=(15.4, 11), sharex=True, sharey=True)
    layer_colors={0:"#0072B2",1:"#D55E00"}
    for i, arm in enumerate(arms):
        ax=arm_panel(i,axes)
        ax.set_title(arm_title(arm),loc="left",fontsize=9)
        counts=defaultdict(int)
        for row in series[arm["arm"]]:
            counts[(float(row["longitude_degrees"]),float(row["latitude_degrees"]),int(row["layer"]))] += int(row["events"])
        for layer,color in layer_colors.items():
            items=[(lon,lat,count) for (lon,lat,depth),count in counts.items() if depth==layer]
            ax.scatter([item[0] for item in items],[item[1] for item in items],
                       s=[12+14*math.sqrt(item[2]) for item in items], alpha=.6, color=color,
                       edgecolor="white", linewidth=.3)
        ax.set_xlim(-180,180)
        ax.set_ylim(-90,90)
        ax.set_xticks([-150,0,150])
        ax.set_yticks([-60,0,60])
        ax.grid(alpha=.5)
        ax.tick_params(labelbottom=i >= 12)
        ax.text(.98,.04,f'{arm["independent_photo_origins"]:,} events',transform=ax.transAxes,
                ha="right",va="bottom",fontsize=8,color="#34465A")
    for j in (1,2,3):
        axes[4][j].axis("off")
    fig.subplots_adjust(left=.073,right=.985,bottom=.092,top=.875,hspace=.36,wspace=.21)
    fig.supxlabel("Planet-local longitude · degrees", y=.035)
    fig.supylabel("Planet-local latitude · degrees", x=.025)
    symbols=[Line2D([0],[0],marker="o",color=color,label=f"Ocean layer {layer}",linestyle="None")
             for layer,color in layer_colors.items()]
    fig.legend(handles=symbols, loc="lower center", bbox_to_anchor=(.66,.09), ncol=2, frameon=False)
    finish(fig,directory/"mutation-geography.png","Origins of independent photosynthetic mutations",
           "Points mark birth-site cells on the common planet. Marker area increases with repeated origin events.")


def plot_origin_timing(arms, series, directory):
    fig, axes = plt.subplots(1, 3, figsize=(15.4, 5.3), sharex=True)
    metrics = [
        ("cumulative_photo_origins", "Independent origin events"),
        ("photosynthetic_occupied_cells", "Ocean cells occupied by photosynths"),
        ("passive_vertical_arrivals", "Passive vertical entries into light"),
    ]
    for ax, (key, title) in zip(axes, metrics):
        for arm in arms:
            rows = series[arm["arm"]]
            curve(ax, [float(row["observation_s"]) for row in rows], [int(row[key]) for row in rows],
                  **arm_encoding(arm))
        ax.set_title(title, loc="left")
        ax.set_xlim(0,3600)
        ax.set_xticks([0,1200,2400,3600])
        ax.grid(axis="y")
    fig.subplots_adjust(left=.07,right=.98,bottom=.2,top=.76,wspace=.31)
    fig.supxlabel(FREQ,y=.06)
    finish(fig,directory/"origins-and-spread.png","Timing of photosynthetic origins and spread",
           "Arm colors and line styles match the ocean chemistry figure. The occupied-cell series includes descendants.")


def plot_depth(arms, series, directory):
    fig, axes = plt.subplots(5, 4, figsize=(15.4, 11), sharex=True, sharey=True)
    colors=["#9ADDE8","#57ACC7","#387FAD","#2C5185","#192F51"]
    for i, arm in enumerate(arms):
        ax=arm_panel(i,axes)
        rows = series[arm["arm"]]
        xs=[float(row["observation_s"]) for row in rows]
        fractions=[[int(row[f"H2_all_layer_{layer}"])/max(1,int(row["Hydrogenotrophy"])) for row in rows] for layer in range(5)]
        ax.stackplot(xs, *fractions, colors=colors, linewidth=0)
        active=[sum(int(row[f"H2_active_layer_{layer}"]) for layer in range(5))/max(1,int(row["Hydrogenotrophy"])) for row in rows]
        ax.plot(xs,active,color="#FBB357",linewidth=1.6)
        ax.set_title(arm_title(arm),loc="left",fontsize=9)
        ax.set_xlim(0,3600)
        ax.set_ylim(0,1.02)
        ax.set_xticks([0,1200,2400,3600])
        ax.set_yticks([0,.5,1],["0%","50%","100%"])
        ax.tick_params(labelbottom=i >= 12)
    for j in (1,2,3):
        axes[4][j].axis("off")
    fig.subplots_adjust(left=.075,right=.985,bottom=.086,top=.875,hspace=.33,wspace=.21)
    fig.supxlabel(FREQ, y=.027)
    fig.supylabel("Fraction of hydrogenotrophs",x=.025)
    labels=[Line2D([0],[0], color=c, linewidth=6, label=f"Layer {i}") for i,c in enumerate(colors)]
    labels+=[Line2D([0],[0],color="#FBB357",linewidth=2,label="Active locomotion")]
    fig.legend(handles=labels,loc="lower center",bbox_to_anchor=(.68,.082),ncol=3,frameon=False)
    finish(fig,directory/"hydrogenotroph-depth.png","Hydrogenotroph depth and active locomotion",
           "Ocean layers are ordered shallowest to deepest. The line combines Amoeboid and Flagellum hydrogenotrophs.")


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("analysis", type=Path)
    target=parser.parse_args().analysis
    style()
    arms=json.loads((target/"arm-summary.json").read_text(encoding="utf-8-sig"))
    grouped=[]
    for name in ("time-series.csv","mutation-origins.csv"):
        by_arm=defaultdict(list)
        with (target/name).open(newline="",encoding="utf-8-sig") as stream:
            for row in csv.DictReader(stream):
                by_arm[row["arm"]].append(row)
        grouped.append(by_arm)
    plot_population(arms,grouped[0],target)
    plot_chemistry(arms,grouped[0],target)
    plot_atmosphere(arms,grouped[0],target)
    plot_geography(arms,grouped[1],target)
    plot_depth(arms,grouped[0],target)
    plot_origin_timing(arms,grouped[0],target)


if __name__=="__main__":
    main()
