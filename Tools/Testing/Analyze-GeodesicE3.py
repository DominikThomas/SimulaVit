"""Audit E3 controls and analyze matched E2/E3 worlds without pooling their trajectories."""
import argparse
from collections import defaultdict
import csv
import hashlib
import importlib.util
import json
from pathlib import Path
import statistics

SPEC = importlib.util.spec_from_file_location("e2_analysis", Path(__file__).with_name("Analyze-GeodesicE2.py"))
e2 = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(e2)

TREATMENTS = ("m010u050", "m010u100", "m050u050", "m050u100", "passive")
CONTRASTS = (
    ("upgrade_at_mutation_0.1", "m010u100", "m010u050"),
    ("upgrade_at_mutation_0.5", "m050u100", "m050u050"),
    ("mutation_at_upgrade_0.5", "m050u050", "m010u050"),
    ("mutation_at_upgrade_1.0", "m050u100", "m010u100"),
    ("passive_minus_matched_active", "passive", "m010u050"),
)
LANDMARKS = (600, 1200, 3600)


def same_untested_controls(config):
    config = json.loads(json.dumps(config))
    config.pop("planetSeed")
    for key in ("locomotionMutationChance", "locomotionUpgradeChance"):
        config["biology"].pop(key)
    config["biology"]["geodesicAvailability"].pop("locomotionMask")
    return config


def ratio(numerator, exposure, scale=1e6):
    return scale * numerator / exposure if exposure else None


def local_vent_mean(record, resource):
    import re
    match = re.search(r" ventBottom=\{([^}]*)\}", record)
    if not match:
        return None
    match = re.search(rf"(?:^|,){resource}Mean=([-+]?\d+(?:[.,]\d+)?(?:[Ee][-+]?\d+)?)", match[1])
    return float(match[1].replace(",", ".")) if match else None


def inspect(job_id, folder, seed, treatment, campaign):
    summary, base_track, sites, rows, attempt = e2.arm_data(job_id, folder)
    meta = e2.load(attempt / "metadata.json")
    config = e2.load(attempt / "resolved-startup.json")
    expected = {"m010u050": (.1,.5,False), "m010u100": (.1,1.,False),
                "m050u050": (.5,.5,False), "m050u100": (.5,1.,False), "passive": (.1,.5,True)}
    observed = (summary["locomotion_mutation"], summary["locomotion_upgrade"], summary["passive_only"])
    if observed != expected[treatment] or config["planetSeed"] != seed or meta["workerCount"] != 1:
        raise ValueError(f"Incorrect treatment, seed or worker count in {job_id}")
    types, motions, causes = meta["metabolisms"], meta["locomotions"], meta["deathCauses"]
    H, P = types.index("Hydrogenotrophy"), types.index("Photosynthesis")
    layers = meta["oceanLayers"] + 1
    times = [int(x["observation_s"]) for x in base_track]
    duration = times[-1]
    cap = config["biology"]["maxPopulation"]
    sample_cap = [row["population"] == cap for row in rows]
    metrics = [defaultdict(int) for _ in motions]
    movement_time = defaultdict(list)
    sites_by_age = defaultdict(set)
    for site in sites:
        sites_by_age[site["origin_t_le_s"]].add(site["cell"])
        site.update(campaign=campaign, world_seed=seed, biology_seed=meta["biologySeed"], treatment=treatment)
    visited = set()
    tracks = []
    for seconds, base, row in zip(times, base_track, rows):
        visited.update(sites_by_age[seconds])
        counts = row["byMetabolismLocomotionLayer"]
        point = dict(campaign=campaign, world_seed=seed, biology_seed=meta["biologySeed"], treatment=treatment, **base)
        point.update(vent_bottom_h2_mean=local_vent_mean(row["chemistryTelemetry"],"H2"),
                     vent_bottom_o2_mean=local_vent_mean(row["chemistryTelemetry"],"O2"),
                     hydrogen_occupied_ocean_cells=row["occupiedOceanCells"][H],
                     unique_origin_cells_to_date=len(visited),
                     min_photosynthetic_cells_beyond_all_origins=max(0,row["occupiedOceanCells"][P]-len(visited)),
                     at_population_cap=int(row["population"] == cap))
        for index, locomotion in enumerate(motions):
            hydro = counts[(H*len(motions)+index)*layers:(H*len(motions)+index+1)*layers]
            photo = counts[(P*len(motions)+index)*layers:(P*len(motions)+index+1)*layers]
            event = dict(hydrogen_total=sum(hydro), hydrogen_photic_layers=sum(hydro[:2]),
                         hydrogen_photo_eligible=row["hydrogenPhotoHabitatByLocomotion"][index],
                         hydrogen_exact_vent_bottom=row["hydrogenVentBottomByLocomotion"][index],
                         photo_total=sum(photo), photo_photic_layers=sum(photo[:2]))
            for name, value in event.items():
                movement_time[(locomotion,name)].append(value)
                point[f"{locomotion}_{name}"]=value
        tracks.append(point)

    for index, locomotion in enumerate(motions):
        time = {k:e2.trapezoid_seconds(times,v) for (motion,k),v in movement_time.items() if motion==locomotion}
        photos = movement_time[(locomotion,"photo_total")]
        metrics[index] = dict(locomotion=locomotion, organism_seconds=time,
                              mean_photo_abundance=time["photo_total"]/duration,
                              peak_sampled_photo_abundance=max(photos), final_photo_abundance=photos[-1],
                              longest_positive_sample_span_s=e2.continuous_span(times,[n>0 for n in photos]),
                              photo_photic_layer_fraction=ratio(time["photo_photic_layers"],time["photo_total"],1),
                              h_photic_layer_fraction=ratio(time["hydrogen_photic_layers"],time["hydrogen_total"],1),
                              h_photo_eligible_fraction=ratio(time["hydrogen_photo_eligible"],time["hydrogen_total"],1),
                              h_exact_vent_bottom_fraction=ratio(time["hydrogen_exact_vent_bottom"],time["hydrogen_total"],1))

    flux = []
    for previous, current, previous_s, current_s in zip(rows, rows[1:], times,times[1:]):
        dt=current_s-previous_s
        for index, metabolism in enumerate(types):
            counts_a=previous["deathCausesByMetabolism"][index*len(causes):(index+1)*len(causes)]
            counts_b=current["deathCausesByMetabolism"][index*len(causes):(index+1)*len(causes)]
            deaths=[b-a for a,b in zip(counts_a,counts_b)]
            pop_a,pop_b=previous["byMetabolism"][index],current["byMetabolism"][index]
            births=pop_b-pop_a+sum(deaths)
            new_met=sum(current["finalTransitions"][src*len(types)+index]-previous["finalTransitions"][src*len(types)+index]
                        for src in range(len(types)) if src!=index)
            if births<new_met or new_met<0 or min(deaths)<0:
                raise ValueError(f"Lifecycle totals disagree for {job_id} at {current_s}: {metabolism}")
            flux.append(dict(campaign=campaign,world_seed=seed,treatment=treatment,from_s=previous_s,to_s=current_s,
                             metabolism=metabolism,organism_seconds=(pop_a+pop_b)*dt/2,child_births=births,
                             births_with_changed_metabolism=new_met,births_retaining_parent_metabolism=births-new_met,
                             deaths=sum(deaths),child_births_per_sim_s=births/dt,deaths_per_sim_s=sum(deaths)/dt,
                             **{f"death_{cause}":n for cause,n in zip(causes,deaths)}))
        interval=flux[-len(types):]
        if (sum(x["child_births"] for x in interval) != current["births"]-previous["births"]
            or sum(x["deaths"] for x in interval) != current["deaths"]-previous["deaths"]):
            raise ValueError(f"Interval totals disagree for {job_id} at {current_s}")

    def window(start,end):
        first,last=times.index(start),times.index(end)
        x,y=rows[first],rows[last]
        t=times[first:last+1]
        local=rows[first:last+1]
        time=lambda values:e2.trapezoid_seconds(t,values)
        photo_exposure=time([r["byMetabolism"][P] for r in local])
        eligible_exposure=time([sum(r["hydrogenPhotoHabitatByLocomotion"]) for r in local])
        passive_exposure=time(movement_time[("PassiveDrift","hydrogen_total")][first:last+1])
        cap_time=time(sample_cap[first:last+1])
        density=[r["byMetabolism"][H]/max(1,r["occupiedOceanCells"][H]) for r in local]
        vent_h2=[r["vent_bottom_h2_mean"] for r in tracks[first:last+1]]
        independent=y["photosynthesisByGate"][0]-x["photosynthesisByGate"][0]
        horizontal=y["passiveHorizontalArrivals"]-x["passiveHorizontalArrivals"]
        vertical=y["passiveVerticalArrivals"]-x["passiveVerticalArrivals"]
        photo_intervals=[a for a in flux if a["metabolism"]=="Photosynthesis" and start<a["to_s"]<=end]
        return dict(start_s=start,end_s=end,origin_events=independent,gate_eligible_h_organism_s=eligible_exposure,
                    origins_per_million_eligible_h_organism_s=ratio(independent,eligible_exposure),
                    origins_per_600_sim_s=600*independent/(end-start) if end>start else None,
                    photo_organism_s=photo_exposure,mean_photo_abundance=photo_exposure/(end-start) if end>start else None,
                    mean_hydrogen_per_occupied_cell=time(density)/(end-start) if end>start else None,
                    mean_vent_bottom_h2_concentration=time(vent_h2)/(end-start)
                        if end>start and all(value is not None for value in vent_h2) else None,
                    photo_births=sum(a["child_births"] for a in photo_intervals),
                    photo_descendant_births=sum(a["births_retaining_parent_metabolism"] for a in photo_intervals),
                    photo_deaths=sum(a["deaths"] for a in photo_intervals),
                    passive_h_organism_s=passive_exposure,horizontal_passive_arrivals=horizontal,
                    vertical_passive_arrivals=vertical,
                    passive_arrivals_per_million_passive_h_organism_s=ratio(horizontal+vertical,passive_exposure),
                    cap_time_grid_estimate_s=cap_time,population_at_window_end=y["population"])
    phases={"initial_0_600":window(0,600), "middle_600_1200":window(600,1200),
            "late_1200_3600":window(1200,duration),"full":window(0,duration)}
    for t in LANDMARKS:
        phases[f"through_{t}"]=window(0,t)
    first_cap=summary["first_cap_t_le_s"]
    phases["through_first_observed_cap"]=window(0,int(first_cap)) if first_cap and first_cap>0 else None
    phases["after_first_observed_cap"]=window(int(first_cap),duration) if first_cap is not None and first_cap<duration else None
    photo_at_least_100 = [i for i,row in enumerate(rows) if row["byMetabolism"][P]>=100]
    establish_100_lower,establish_100_upper = e2.start_interval(times,photo_at_least_100)
    locomotion_mutations = rows[-1]["locomotionTransitions"]
    timing_fields = {"runtimeWallSeconds", "schedulerWallSeconds", "telemetryWallSeconds", "simulatedSecondsPerWallSecond"}
    release_signature = hashlib.sha256(json.dumps({key:value for key,value in rows[0].items() if key not in timing_fields},
                                                  sort_keys=True).encode()).hexdigest()
    summary.update(campaign=campaign,world_seed=seed,treatment=treatment,mutation_window_metrics=phases,
                   founder_release_science_hash=release_signature,
                   first_sampled_photo_100_t_gt_s=establish_100_lower,first_sampled_photo_100_t_le_s=establish_100_upper,
                   locomotion_mutation_birth_transitions={motion:{destination:locomotion_mutations[i*len(motions)+j]
                       for j,destination in enumerate(motions)} for i,motion in enumerate(motions)},
                   observations_by_locomotion=metrics,cap_fraction_sample_grid=summary["cap_sample_grid_trapezoid_s"]/duration,
                   final_hydrogen_occupied_ocean_cells=rows[-1]["occupiedOceanCells"][H],
                   final_vent_bottom_h2_mean=tracks[-1]["vent_bottom_h2_mean"])
    return summary,tracks,sites,flux,config,window


def descriptive(values):
    values = [value for value in values if value is not None]
    return dict(n=len(values),median=statistics.median(values) if values else None,
                minimum=min(values) if values else None,maximum=max(values) if values else None,
                negative=sum(v<0 for v in values),zero=sum(v==0 for v in values),positive=sum(v>0 for v in values))


def paired(data, seeds):
    records=[]
    for seed in seeds:
        for comparison,a,b in CONTRASTS:
            if (seed,a) not in data or (seed,b) not in data:
                continue
            left,right=data[seed,a][0],data[seed,b][0]
            range_a,range_b=left["mutation_window_metrics"],right["mutation_window_metrics"]
            def delta(x,y):
                return x-y if x is not None and y is not None else None
            metric_a,metric_b=range_a["full"],range_b["full"]
            pre_cap=min(left["first_cap_t_le_s"] or 3600,right["first_cap_t_le_s"] or 3600)
            prefix_a,prefix_b=data[seed,a][-1](0,int(pre_cap)),data[seed,b][-1](0,int(pre_cap))
            records.append(dict(world_seed=seed,campaign=left["campaign"],contrast=comparison,left=a,right=b,
                d_normalized_passive_arrivals=delta(metric_a["passive_arrivals_per_million_passive_h_organism_s"],
                                                     metric_b["passive_arrivals_per_million_passive_h_organism_s"]),
                d_full_origins=metric_a["origin_events"]-metric_b["origin_events"],
                d_initial_origins=range_a["initial_0_600"]["origin_events"]-range_b["initial_0_600"]["origin_events"],
                d_middle_origins=range_a["middle_600_1200"]["origin_events"]-range_b["middle_600_1200"]["origin_events"],
                d_late_origins_per_600_s=range_a["late_1200_3600"]["origins_per_600_sim_s"]-range_b["late_1200_3600"]["origins_per_600_sim_s"],
                d_abs_late_vs_initial_origin_gap_per_600_s=abs(range_a["late_1200_3600"]["origins_per_600_sim_s"]-range_b["late_1200_3600"]["origins_per_600_sim_s"])-abs(range_a["initial_0_600"]["origin_events"]-range_b["initial_0_600"]["origin_events"]),
                d_origins_per_million_eligible_h=delta(metric_a["origins_per_million_eligible_h_organism_s"],metric_b["origins_per_million_eligible_h_organism_s"]),
                d_mean_photo_abundance=metric_a["mean_photo_abundance"]-metric_b["mean_photo_abundance"],
                d_eligible_h_organism_s=metric_a["gate_eligible_h_organism_s"]-metric_b["gate_eligible_h_organism_s"],
                d_mean_hydrogen_per_occupied_cell=delta(metric_a["mean_hydrogen_per_occupied_cell"],metric_b["mean_hydrogen_per_occupied_cell"]),
                d_mean_vent_bottom_h2_concentration=delta(metric_a["mean_vent_bottom_h2_concentration"],metric_b["mean_vent_bottom_h2_concentration"]),
                d_peak_photo_abundance=left["photo_sampled_peak"]-right["photo_sampled_peak"],
                d_final_photo_abundance=left["photo_final"]-right["photo_final"],
                d_longest_positive_sample_span_s=left["photo_longest_positive_sample_span_s"]-right["photo_longest_positive_sample_span_s"],
                d_first_origin_by_s=delta(left["first_photo_origin_t_le_s"],right["first_photo_origin_t_le_s"]),
                d_cap_fraction=left["cap_fraction_sample_grid"]-right["cap_fraction_sample_grid"],
                common_prefix_end_s=pre_cap,d_origins_through_common_prefix=prefix_a["origin_events"]-prefix_b["origin_events"],
                d_mean_photo_through_common_prefix=delta(prefix_a["mean_photo_abundance"],prefix_b["mean_photo_abundance"])))
    return records


def render_report_tables(out, records, data, seeds):
    table={}
    for name,_,_ in CONTRASTS:
        r=[x for x in records if x["contrast"]==name]
        table[name]={"paired_records":r,"combined":{key:descriptive([x[key] for x in r]) for key in r[0] if key.startswith("d_")},
                    "e3_only":{key:descriptive([x[key] for x in r if x["campaign"]=="E3"]) for key in r[0] if key.startswith("d_")}}
    treatment={}
    vent=[]
    for name in TREATMENTS:
        by_seed=[]
        for seed in seeds:
            rec=data[seed,name][0]
            by_seed.append(rec)
            if not rec["passive_only"]:
                a,b=rec["vent_bottom_occupancy_active_h_fraction"],rec["vent_bottom_occupancy_passive_h_fraction"]
                vent.append(dict(world_seed=seed,campaign=rec["campaign"],treatment=name,active_fraction=a,passive_fraction=b,
                                 active_minus_passive_percentage_points=100*(a-b) if a is not None and b is not None else None))
        def measures(arms):
            return dict(
                first_origin_by_s=descriptive([r["first_photo_origin_t_le_s"] for r in arms]),
                origins=descriptive([r["independent_photo_origins"] for r in arms]),
                mean_photo=descriptive([r["mutation_window_metrics"]["full"]["mean_photo_abundance"] for r in arms]),
                final_photo=descriptive([r["photo_final"] for r in arms]),
                cap_fraction=descriptive([r["cap_fraction_sample_grid"] for r in arms]))
        treatment[name]={"combined":measures(by_seed),"e3_only":measures([r for r in by_seed if r["campaign"]=="E3"])}
    e2.dump(out/"paired-and-treatment-summary.json",dict(contrasts=table,treatments=treatment,
            exact_outlet_active_minus_passive=descriptive([x["active_minus_passive_percentage_points"] for x in vent]),
            exact_outlet_active_minus_passive_e3=descriptive([x["active_minus_passive_percentage_points"] for x in vent if x["campaign"]=="E3"])))
    e2.tabulate(out/"paired-differences.csv",records)
    e2.tabulate(out/"exact-outlet-occupancy.csv",vent)


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("e3",type=Path)
    parser.add_argument("e2",type=Path)
    args=parser.parse_args()
    root,previous=args.e3.resolve(),args.e2.resolve()
    out=root/"analysis"
    out.mkdir(exist_ok=True)
    jobs=e2.load(root/"effective-matrix.json")
    queues=[directory for directory in (root/"run",root/"reserve",root/"continuation") if (directory/"summary.json").is_file() or (directory/"handoff.json").is_file()]
    source={f.parent.name:directory for directory in queues for f in directory.glob("*/completed.json")}
    if len(jobs)!=15 or any(job["id"] not in source for job in jobs):
        raise ValueError("The complete validated 15-arm E3 matrix is required")
    archive_seed=123456
    accepted_build=e2.load(previous/"run"/"queue.json")["build"]
    if any(e2.load(directory/"queue.json")["build"] != accepted_build for directory in queues):
        raise ValueError("A queue did not use the validated E2 build fingerprint")
    data={(archive_seed,name):inspect(name,previous/"run",archive_seed,name,"E2") for name in TREATMENTS}
    seeds=[archive_seed]
    for job in jobs:
        key=job["id"]
        seed=job["request"]["planetSeed"]
        name=key.split("-",1)[1]
        if seed not in seeds:
            seeds.append(seed)
        data[seed,name]=inspect(key,source[key],seed,name,"E3")
    baseline=same_untested_controls(data[archive_seed,"passive"][4])
    if len(data)!=20 or len(seeds)!=4:
        raise ValueError("Expected five matched arms on each of four worlds.")
    for seed in seeds:
        if len({data[seed,name][0]["biology_seed"] for name in TREATMENTS})!=1:
            raise ValueError(f"Biology seed varies across the treatment block for {seed}.")
        if len({data[seed,name][0]["founder_release_science_hash"] for name in TREATMENTS})!=1:
            raise ValueError(f"Sampled founder state differs across the treatment block for {seed}.")
    entries=[]
    for frame in data.values():
        if same_untested_controls(frame[4])!=baseline:
            raise ValueError(f"Controls differ from E2 in {frame[0]['arm']}.")
        entries.append(frame)
    e2.dump(out/"arm-summary.json",[a[0] for a in entries])
    e2.tabulate(out/"time-series.csv",[r for a in entries for r in a[1]])
    e2.tabulate(out/"mutation-origins.csv",[r for a in entries for r in a[2]])
    e2.tabulate(out/"metabolism-birth-and-death-intervals.csv",[r for a in entries for r in a[3]])
    render_report_tables(out,paired(data,seeds),data,seeds)
    # Postprocess scientific timing from just the E3 queues. Earlier E2 profiles are separate.
    for_count=[e2.arm_data(j["id"],source[j["id"]]) for j in jobs]
    replay=[]
    timing_fields={"runtimeWallSeconds","schedulerWallSeconds","telemetryWallSeconds","simulatedSecondsPerWallSecond"}
    for record, _, _, completed_samples, completed_attempt in for_count:
        for directory in queues:
            for partial in (directory / record["arm"]).glob("a-*/samples.jsonl"):
                if partial.parent == completed_attempt:
                    continue
                samples=[json.loads(line) for line in partial.read_bytes().splitlines(keepends=True) if line.endswith(b"\n")]
                if not samples:
                    continue
                for obtained, expected in zip(samples,completed_samples):
                    a={key:value for key,value in obtained.items() if key not in timing_fields}
                    b={key:value for key,value in expected.items() if key not in timing_fields}
                    if a!=b:
                        raise ValueError(f"{record['arm']} replay diverged at {obtained['age']} s.")
                replay.append(dict(arm=record["arm"],matching_snapshots=len(samples),last_world_age_s=samples[-1]["age"],
                                   partial_attempt=str(partial.parent),completed_attempt=str(completed_attempt)))
    e2.dump(out/"replay-prefix-equivalence.json",replay)
    e2.build_performance(queues,for_count,out,target_arms=15)
    print(f"Verified 15 E3 trajectories and 5 matched archived E2 trajectories across {len(seeds)} seeds.")


if __name__=="__main__":
    main()
