"""Consolidate validated E2 files and join quantitative ecology to sampled process load."""
import argparse
from bisect import bisect_right
from collections import Counter, defaultdict
import csv
import json
import math
from pathlib import Path
import statistics

PLANET_RESOURCES = ("O2", "H2", "CH4", "CO2", "OrganicC")
BINS = ("<5000", "5000-9999", "10000-19999", "20000-30000")


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def dump(path, payload):
    path.write_text(json.dumps(payload, indent=2, allow_nan=False) + "\n", encoding="utf-8")


def tabulate(path, rows):
    if not rows:
        raise ValueError(f"No data for {path}")
    with path.open("w", newline="", encoding="utf-8") as stream:
        writer = csv.DictWriter(stream, fieldnames=list(rows[0]))
        writer.writeheader()
        writer.writerows(rows)


def integer_marginal(cube, metabolism, locomotions, layers, selected=None):
    return [
        sum(cube[(metabolism * locomotions + l) * layers + z]
            for l in range(locomotions) if selected is None or l in selected)
        for z in range(layers)
    ]


def trapezoid_seconds(times, observations):
    return sum((b - a) * (x + y) / 2 for a, b, x, y in zip(times, times[1:], observations, observations[1:]))


def start_interval(times, indices):
    if not indices:
        return None, None
    i = indices[0]
    return (times[i - 1] if i else times[0], times[i])


def arm_data(job_id, run_dir):
    receipt = load(run_dir / job_id / "completed.json")
    path = Path(receipt["path"])
    metadata = load(path / "metadata.json")
    config = load(path / "resolved-startup.json")
    request = metadata["request"]
    if receipt["status"] != "complete" or request["durationSeconds"] != 3600 or request["sampleSeconds"] != 15:
        raise ValueError(f"Unexpected run protocol for {job_id}")
    beds = read_sites(path, job_id, config["geodesicBiologySpawnDelaySeconds"])
    with (path / "samples.jsonl").open(encoding="utf-8-sig") as stream:
        samples = [json.loads(line) for line in stream]
    release = config["geodesicBiologySpawnDelaySeconds"]
    times = [s["age"] - release for s in samples]
    if times != list(range(0, 3601, 15)):
        raise ValueError(f"Incomplete samples for {job_id}")
    resource_dt = config["geodesicResourceTransportIntervalSeconds"]
    thermal_dt = config["approximateThermalIntervalSeconds"]
    if any(row["resourceTicks"] != math.floor(row["age"]/resource_dt)
           or row["thermalTicks"] != math.floor(row["age"]/thermal_dt) for row in samples):
        raise ValueError(f"Missed or extra environment epochs for {job_id}")
    metabolisms, locomotions = metadata["metabolisms"], metadata["locomotions"]
    resources, gases = metadata["oceanResources"], metadata["atmosphericGases"]
    h, photo = [metabolisms.index(m) for m in ("Hydrogenotrophy", "Photosynthesis")]
    p = locomotions.index("PassiveDrift")
    active = [locomotions.index(l) for l in ("Amoeboid", "Flagellum")]
    layers = metadata["oceanLayers"] + 1
    final = samples[-1]
    geography = sum(site["events"] for site in beds)
    gates = {name: final["photosynthesisByGate"][i] for i, name in enumerate(metadata["photosynthesisGates"])}
    newborn_changes = final["finalTransitions"][h * len(metabolisms) + photo]
    if geography != gates["Eligible"] or newborn_changes != geography:
        raise ValueError(f"Photo success accounting mismatch at {job_id}")
    event_samples = [i for i, row in enumerate(samples) if row["photosynthesisByGate"][0] > 0]
    gate_lower, gate_upper = start_interval(times, event_samples)
    caps = [i for i, row in enumerate(samples) if row["population"] == config["biology"]["maxPopulation"]]
    cap_lower, cap_upper = start_interval(times, caps)
    photo_counts = [row["byMetabolism"][photo] for row in samples]
    h_counts = [row["byMetabolism"][h] for row in samples]
    occupation = [row["occupiedOceanCells"][photo] for row in samples]
    origin_cells = {site["cell"] for site in beds}
    active_counts = []
    hydrogen_active_counts, hydrogen_passive_counts, vent_active_counts, vent_passive_counts = [], [], [], []
    layer_tracks = []
    trajectories = []
    for time, row in zip(times, samples):
        cube = row["byMetabolismLocomotionLayer"]
        depth = integer_marginal(cube, h, len(locomotions), layers)
        pass_depth = integer_marginal(cube, h, len(locomotions), layers, [p])
        active_depth = integer_marginal(cube, h, len(locomotions), layers, active)
        anchored_depth = integer_marginal(cube, h, len(locomotions), layers, [locomotions.index("Anchored")])
        layer_tracks.append(depth)
        active_counts.append(sum(row["byLocomotion"][i] for i in active))
        hydrogen_active_counts.append(sum(active_depth))
        hydrogen_passive_counts.append(sum(pass_depth))
        vent_active_counts.append(sum(row["hydrogenVentBottomByLocomotion"][i] for i in active))
        vent_passive_counts.append(row["hydrogenVentBottomByLocomotion"][p])
        trajectories.append(dict(
            arm=job_id, observation_s=time, world_age_s=row["age"], population=row["population"],
            **dict(zip(metabolisms, row["byMetabolism"])),
            **{f"locomotion_{name}": count for name, count in zip(locomotions, row["byLocomotion"])},
            **{f"H2_{group}_layer_{z if z < layers-1 else 'outside'}": count
               for group, series in zip(("all", "passive", "active", "anchored"), (depth, pass_depth, active_depth, anchored_depth))
               for z, count in enumerate(series)},
            hydrogen_photo_eligible=sum(row["hydrogenPhotoHabitatByLocomotion"]),
            hydrogen_vent_bottom=row["hydrogenAtVentBottom"],
            active_hydrogen_vent_bottom=vent_active_counts[-1], passive_hydrogen_vent_bottom=vent_passive_counts[-1],
            photosynthetic_occupied_cells=row["occupiedOceanCells"][photo],
            cumulative_photo_origins=row["photosynthesisByGate"][0],
            cumulative_photo_light_blocks=row["photosynthesisByGate"][metadata["photosynthesisGates"].index("Light")],
            passive_horizontal_arrivals=row["passiveHorizontalArrivals"],
            passive_vertical_arrivals=row["passiveVerticalArrivals"],
            **{f"ocean_{r}": row["oceanInventory"][resources.index(r)] for r in PLANET_RESOURCES},
            **{f"atmosphere_{r}": row["atmosphereInventory"][gases.index(r)] for r in PLANET_RESOURCES if r in gases}
        ))
    cap_indices = set(caps)
    cap_bits = [i in cap_indices for i in range(len(times))]
    origin_by_layer = Counter()
    for site in beds:
        origin_by_layer[site["layer"]] += site["events"]
    layers_final = dict(zip([str(z) for z in range(layers-1)]+["outside"], layer_tracks[-1]))
    landmarks = {}
    for second in (600, 1200, 2400):
        i = times.index(second)
        row = samples[i]
        passive_exposure = trapezoid_seconds(times[:i+1], hydrogen_passive_counts[:i+1])
        early_arrivals = row["passiveHorizontalArrivals"] + row["passiveVerticalArrivals"]
        landmarks[str(second)] = dict(
            population=row["population"], sampled_cap_by_landmark=any(j <= i for j in caps),
            photo_origins=row["photosynthesisByGate"][0], photo_population=row["byMetabolism"][photo],
            photo_light_blocks=row["photosynthesisByGate"][metadata["photosynthesisGates"].index("Light")],
            passive_horizontal_arrivals=row["passiveHorizontalArrivals"], passive_vertical_arrivals=row["passiveVerticalArrivals"],
            passive_arrivals_per_million_passive_hydrogen_organism_s=1e6*early_arrivals/passive_exposure if passive_exposure else None,
            hydrogen_photo_eligible=sum(row["hydrogenPhotoHabitatByLocomotion"]),
            hydrogen_active=hydrogen_active_counts[i], hydrogen_total=h_counts[i])
    area = lambda values: trapezoid_seconds(times, values)
    active_h_area, passive_h_area = area(hydrogen_active_counts), area(hydrogen_passive_counts)
    selected_photo_candidates = sum(gates.values())
    passive_arrivals = final["passiveHorizontalArrivals"] + final["passiveVerticalArrivals"]
    summary = dict(
        arm=job_id, locomotion_mutation=round(request["locomotionMutation"], 4),
        locomotion_upgrade=round(request["locomotionUpgrade"], 4), passive_only=request["passiveOnly"],
        biology_seed=metadata["biologySeed"], samples=len(samples), observation_seconds=times[-1],
        total_final=final["population"], sampled_peak_population=max(s["population"] for s in samples),
        first_photo_origin_t_gt_s=gate_lower, first_photo_origin_t_le_s=gate_upper,
        independent_photo_origins=geography, photo_birth_transitions=newborn_changes,
        origin_cells=len(origin_cells), origin_cell_layer_sites=len({(s["cell"], s["layer"]) for s in beds}),
        origin_layers=dict(sorted(origin_by_layer.items())),
        photo_light_blocks=gates["Light"], photo_other_blocks=sum(v for k,v in gates.items() if k not in ("Light","Eligible")),
        photo_blocks_by_reason={k:v for k,v in gates.items() if k != "Eligible"},
        selected_photo_candidates=selected_photo_candidates,
        photo_gate_success_fraction=geography/selected_photo_candidates if selected_photo_candidates else None,
        integrated_hydrogen_organism_s=area(h_counts),
        integrated_passive_hydrogen_organism_s=passive_h_area,
        integrated_active_hydrogen_organism_s=active_h_area,
        passive_arrivals_per_million_passive_hydrogen_organism_s=1e6*passive_arrivals/passive_h_area if passive_h_area else None,
        common_age_landmarks=landmarks,
        passive_horizontal_arrivals=final["passiveHorizontalArrivals"], passive_vertical_arrivals=final["passiveVerticalArrivals"],
        final_hydrogen_photo_eligible=sum(final["hydrogenPhotoHabitatByLocomotion"]),
        integrated_hydrogen_photo_eligible_organism_s=area([sum(row["hydrogenPhotoHabitatByLocomotion"]) for row in samples]),
        final_hydrogen_depth=layers_final,
        integrated_hydrogen_depth_organism_s={name: area([d[i] for d in layer_tracks]) for i,name in enumerate(layers_final)},
        mean_active_fraction=area([n / max(1,s["population"]) for n,s in zip(active_counts,samples)])/times[-1],
        mean_anchored_fraction=area([s["byLocomotion"][locomotions.index("Anchored")]/max(1,s["population"]) for s in samples])/times[-1],
        vent_bottom_occupancy_active_h_fraction=area(vent_active_counts)/active_h_area if active_h_area else None,
        vent_bottom_occupancy_passive_h_fraction=area(vent_passive_counts)/passive_h_area if passive_h_area else None,
        final_populations=dict(zip(metabolisms,final["byMetabolism"])),
        peak_populations={name:max(s["byMetabolism"][i] for s in samples) for i,name in enumerate(metabolisms)},
        final_locomotions=dict(zip(locomotions,final["byLocomotion"])),
        photo_final=photo_counts[-1], photo_sampled_peak=max(photo_counts),
        photo_peak_first_sample_s=times[photo_counts.index(max(photo_counts))] if max(photo_counts) else None,
        photo_positive_samples=sum(n>0 for n in photo_counts),
        photo_longest_positive_sample_span_s=continuous_span(times, [n>0 for n in photo_counts]),
        photo_presence_trapezoid_s=area([n>0 for n in photo_counts]),
        photo_population_organism_s=area(photo_counts),
        photo_final_occupied_cells=occupation[-1],
        photo_peak_occupied_cells=max(occupation),
        photo_min_final_cells_beyond_all_recorded_origin_cells=max(0,occupation[-1]-len(origin_cells)),
        first_cap_t_gt_s=cap_lower, first_cap_t_le_s=cap_upper, cap_samples=len(caps),
        cap_sample_grid_trapezoid_s=area(cap_bits),
        cap_intervals_both_endpoints_s=sum(b-a for a,b,x,y in zip(times,times[1:],cap_bits,cap_bits[1:]) if x and y),
        ocean_start={r:samples[0]["oceanInventory"][resources.index(r)] for r in PLANET_RESOURCES},
        ocean_final={r:final["oceanInventory"][resources.index(r)] for r in PLANET_RESOURCES},
        atmosphere_final={g:final["atmosphereInventory"][gases.index(g)] for g in PLANET_RESOURCES if g in gases},
        startup_wall_s=metadata["startupWallSeconds"], prebiotic_wall_s=metadata["prebioticWallSeconds"],
        observed_runtime_wall_s=metadata["runtimeWallSeconds"],
        process_wall_s=receipt["wallSeconds"], e2_sim_s_per_runtime_wall_s=metadata["simulatedSecondsPerWallSecond"],
        authority_hash=receipt["authorityHash"], telemetry_hash=receipt["telemetryHash"], raw_attempt=str(path),
    )
    return summary, trajectories, beds, samples, path


def continuous_span(times, flags):
    start = None
    longest = 0
    for time, flag in zip(times, flags):
        if not flag:
            start = None
        else:
            if start is None:
                start = time
            longest = max(longest, time-start)
    return longest


def read_sites(path, arm, release):
    with (path / "photosynthesis-sites.csv").open(newline="", encoding="utf-8-sig") as stream:
        return [
            dict(arm=arm, origin_t_gt_s=float(row["sample_age"])-release-15, origin_t_le_s=float(row["sample_age"])-release,
                 cell=int(row["cell"]), layer=int(row["layer"]), latitude_degrees=float(row["latitude_degrees"]),
                 longitude_degrees=float(row["longitude_degrees"]), events=int(row["successful_gate_events_since_previous_sample"]))
            for row in csv.DictReader(stream)
        ]


def pop_bin(population):
    return BINS[(population >= 5000) + (population >= 10000) + (population >= 20000)]


def p95(values):
    return sorted(values)[math.ceil(.95 * len(values)) - 1]


def build_performance(run_dirs, data, out, *, target_arms=None):
    if target_arms is None:
        target_arms = len(data)
    scientific = {(rec["arm"], path.name): samples for rec, _, _, samples, path in data}
    complete_keys = set(scientific)
    for directory in run_dirs:
        for attempt in directory.glob("*/a-*"):
            key = attempt.parent.name, attempt.name
            raw = attempt / "samples.jsonl"
            if key not in scientific and raw.is_file():
                samples = []
                for line in raw.read_bytes().splitlines(keepends=True):
                    if not line.endswith(b"\n"):
                        break
                    samples.append(json.loads(line))
                if len(samples) > 1:
                    scientific[key] = samples
    process = {key: [] for key in scientific}
    global_windows = {}
    monitor_files = sorted(file for directory in run_dirs for file in directory.glob("resources-*.csv"))
    timelines = {}
    for source in monitor_files:
        prior = {}
        snapshots = {}
        with source.open(newline="", encoding="utf-8-sig") as stream:
            for row in csv.DictReader(stream):
                epoch = float(row["event_time_s"])
                if row["system_cpu_pct"]:
                    snapshot = snapshots.setdefault(epoch, dict(system_cpu_pct=float(row["system_cpu_pct"]),
                                                    available_ram_mib=float(row["available_ram_mib"]), children={}))
                    if row["pid"]:
                        snapshot["children"][int(row["pid"])] = float(row["working_set_mib"])
                key = row["arm"], row["attempt"]
                if key not in scientific or not row["population"] or not row["system_cpu_pct"]:
                    continue
                elapsed = float(row["elapsed_s"])
                cpu_s = float(row["process_cpu_s"]) if row["process_cpu_s"] else None
                worker_cpu = None
                if key in prior:
                    prev_elapsed, prev_cpu = prior[key]
                    if cpu_s is not None and prev_cpu is not None and elapsed > prev_elapsed:
                        worker_cpu = 100 * (cpu_s - prev_cpu) / (elapsed - prev_elapsed)
                prior[key] = (elapsed, cpu_s)
                process[key].append(dict(arm=key[0], attempt=key[1], world_age_s=float(row["world_age_s"]),
                                         bin=pop_bin(int(row["population"])), successful_attempt=key in complete_keys,
                                         elapsed_s=elapsed, event_time_s=epoch, monitor=source.stem,
                                         tick_second=round(epoch), cpu_pct_of_one_logical_core=worker_cpu,
                                         process_working_set_mib=float(row["working_set_mib"])))
        timelines[source.stem] = sorted(snapshots), snapshots

    def host_at(epoch, monitor):
        stats = timelines[monitor][1][epoch].copy()
        children = stats.pop("children").copy()
        for other,(times,snapshots) in timelines.items():
            if other == monitor:
                continue
            index = bisect_right(times, epoch) - 1
            if index >= 0 and epoch - times[index] < 2:
                for pid, working_set in snapshots[times[index]]["children"].items():
                    children.setdefault(pid, working_set)
        return dict(**stats, concurrency=len(children), combined_working_set_mib=sum(children.values()))

    for values in process.values():
        for point in values:
            point.update(host_at(point["event_time_s"], point["monitor"]))
            global_windows[point["tick_second"]] = point
    intervals = []
    for (arm, attempt), samples in scientific.items():
        for left, right in zip(samples,samples[1:]):
            dt = right["runtimeWallSeconds"] - left["runtimeWallSeconds"]
            if dt <= 0:
                raise ValueError(f"Non-monotone runtime at {arm}")
            low, high = min(left["population"],right["population"]), max(left["population"],right["population"])
            stable = pop_bin(low) == pop_bin(high)
            intervals.append(dict(arm=arm, attempt=attempt, successful_attempt=(arm, attempt) in complete_keys,
                                  age_start=left["age"], age_end=right["age"],
                                  population_start=left["population"], population_end=right["population"],
                                  band=pop_bin(low) if stable else "crossing", sim_seconds=15, wall_seconds=dt,
                                  sim_seconds_per_wall_second=15/dt))
    tabulate(out / "performance-intervals.csv", intervals)
    if any(process.values()):
        tabulate(out / "performance-process-samples.csv", [point for values in process.values() for point in values])
    bins = []
    for name in BINS:
        points = [p for values in process.values() for p in values if p["bin"] == name]
        groups = [row for row in intervals if row["band"] == name]
        host = {p["tick_second"]: p for p in points}.values()
        cpu = [p["cpu_pct_of_one_logical_core"] for p in points if p["cpu_pct_of_one_logical_core"] is not None]
        ram = [p["process_working_set_mib"] for p in points]
        wall = sum(g["wall_seconds"] for g in groups)
        bins.append(dict(population_band=name, arms_with_speed_data=len({g["arm"] for g in groups}),
                         stable_band_intervals=len(groups), summed_player_runtime_s=wall,
                         pooled_individual_sim_s_per_wall_s=15*len(groups)/wall if groups else None,
                         process_monitor_points=len(points), paired_host_monitor_points=len(host),
                         median_active_processes=statistics.median(p["concurrency"] for p in host) if host else None,
                         mean_host_cpu_percent_when_band_present=statistics.mean(p["system_cpu_pct"] for p in host) if host else None,
                         p95_host_cpu_percent_when_band_present=p95([p["system_cpu_pct"] for p in host]) if host else None,
                         mean_process_cpu_pct_of_one_logical_core=statistics.mean(cpu) if cpu else None,
                         median_process_working_set_mib=statistics.median(ram) if ram else None,
                         peak_sampled_process_working_set_mib=max(ram) if ram else None,
                         peak_sampled_combined_working_set_mib=max(p["combined_working_set_mib"] for p in host) if host else None,
                         minimum_available_ram_mib=min(p["available_ram_mib"] for p in host) if host else None))
    tabulate(out / "performance-by-population.csv", bins)
    receipts = [directory / ("summary.json" if (directory / "summary.json").is_file() else "handoff.json")
                for directory in run_dirs]
    queues = [load(receipt) for receipt in receipts]
    first_epoch = min(next(iter(timeline[0])) for timeline in timelines.values() if timeline[0])
    last_epoch = max(receipt.stat().st_mtime for receipt in receipts)
    wall = last_epoch - first_epoch
    host = global_windows.values()
    dump(out / "performance.json", dict(queues=queues, population_bands=bins, observed_epoch_span_wall_s=wall,
         end_to_end_aggregate_sim_s_per_wall_s=target_arms*3600/wall,
         timed_partial_attempts=len(scientific)-len(complete_keys),
         sampled_mean_host_cpu_percent=statistics.mean(p["system_cpu_pct"] for p in host),
         max_observed_active_players=max(p["concurrency"] for p in host),
         peak_sampled_combined_working_set_mib=max(p["combined_working_set_mib"] for p in host),
         minimum_available_ram_mib=min(p["available_ram_mib"] for p in host),
         mixed_population_host_samples=len(host),
         threshold_crossing_intervals=sum(row["band"]=="crossing" for row in intervals),
         resource_trace_paths=[str(path) for path in monitor_files]))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("campaign", type=Path)
    args = parser.parse_args()
    root = args.campaign.resolve()
    run_dir, out = root/"run", root/"analysis"
    out.mkdir(exist_ok=True)
    job_ids = [entry["id"] for entry in load(root/"matrix.json")]
    run_dirs = [run_dir]
    recovery_dir = root / "recovery"
    if (recovery_dir / "summary.json").is_file():
        run_dirs.append(recovery_dir)
    succeeded = {f.parent.name: directory for directory in run_dirs for f in directory.glob("*/completed.json")}
    if len(set(job_ids)) != 17 or set(job_ids) != set(succeeded):
        raise ValueError("The complete validated 17-arm matrix is required")
    data = [arm_data(job_id,succeeded[job_id]) for job_id in job_ids]
    paired_prefix = {}
    nondeterministic_fields = {"runtimeWallSeconds", "schedulerWallSeconds", "telemetryWallSeconds", "simulatedSecondsPerWallSecond"}
    for record, _, _, samples, completed_attempt in data:
        if succeeded[record["arm"]] == run_dir:
            continue
        for abandoned in (run_dir / record["arm"]).glob("a-*/samples.jsonl"):
            prefix = [json.loads(line) for line in abandoned.read_bytes().splitlines(keepends=True) if line.endswith(b"\n")]
            for old, new in zip(prefix, samples):
                if {k:v for k,v in old.items() if k not in nondeterministic_fields} != {k:v for k,v in new.items() if k not in nondeterministic_fields}:
                    raise ValueError(f"Retry of {record['arm']} failed same-seed replay at world age {old['age']}.")
            paired_prefix[record["arm"]] = {"matching_prefix_samples": len(prefix),
                                             "original_age_through_s": prefix[-1]["age"] if prefix else None,
                                             "original_attempt": str(abandoned.parent),
                                             "completed_attempt": str(completed_attempt)}
    if paired_prefix:
        dump(out/"retry-prefix-equivalence.json", paired_prefix)
    protocol = None
    for (_, _, _, _, attempt) in data:
        resolved = load(attempt / "resolved-startup.json")
        biology = resolved["biology"]
        biology.pop("locomotionMutationChance")
        biology.pop("locomotionUpgradeChance")
        biology["geodesicAvailability"].pop("locomotionMask")
        if protocol is None:
            protocol = resolved
        elif resolved != protocol:
            raise ValueError("An arm differs in its resolved non-treatment settings.")
    dump(out/"arm-summary.json",[rec for rec, *_ in data])
    tabulate(out/"time-series.csv",[row for _, rows, *_ in data for row in rows])
    tabulate(out/"mutation-origins.csv",[row for _, _, rows, *_ in data for row in rows])
    build_performance(run_dirs, data, out)
    print(f"Verified and consolidated {len(data)} arms into {out}")


if __name__ == "__main__":
    main()
