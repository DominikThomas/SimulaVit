"""Verify and summarize a native H4.1 campaign. Requires only Python 3.10+."""

import argparse
from collections import Counter
import csv
import json
import math
from pathlib import Path
from statistics import median

ARMS = {"T0": "A", "T_RENDER_DOWN": "B", "T_H4_C": "C", "T_H4_D": "D"}
KINDS = {"network": "ordinary", "lake": "lake_outlet", "bed": "bed", "corridor": "corridor"}


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def q90(values):
    ordered = sorted(values)
    return ordered[math.ceil(0.9 * len(ordered)) - 1] if ordered else 0


def stages(audit):
    return {entry["stage"]: entry for entry in audit["globalTerrain"]["surfaces"]}


def components(position):
    return tuple(position[axis] for axis in "xyz")


def direction(position):
    xyz = components(position)
    length = math.hypot(*xyz)
    return tuple(value / length for value in xyz) if length else (0, 0, 0)


def distance(a, b):
    return math.dist(a, b)


def significant(surface, radius):
    min_area = 0.001 * 4 * math.pi * radius ** 2
    return [b for b in surface["basins"] if b["area"] >= min_area and not b["numericalShelf"]
            and (not b["hasSpill"] or b["depth"] >= 0.000625 * radius)]


def immediate_receiver(route):
    return route.get("geometricNext") or route["next"]


def metrics(measurement, native):
    audit = measurement["audit"]
    terrain = audit["globalTerrain"]
    surface = stages(audit)
    raw = [n["length"] for n in terrain["networks"]]
    routes = native["routes"]
    emitted = {kind: [] for kind in KINDS.values()}
    for route in routes:
        group = KINDS[route["id"].partition(":")[0]]
        emitted[group].extend(reach["length"] for reach in route["reaches"])

    sea = [r for r in routes if r["reaches"] and not r["next"] and r["terminal"].startswith("OceanCoast")]
    handoffs = [r for r in routes if r["reaches"] and immediate_receiver(r).startswith(("lake:", "bed:"))]
    lake_river = [r for r in routes if r["id"].startswith("lake:") and r["reaches"]
                  and immediate_receiver(r).startswith("network:")]
    fits = [r for r in sea if r["fitted"] and r["preFitRise"] >= 0 and r["postFitRise"] >= 0]
    bump = native["visibleBumpTolerance"]
    end = Counter(n["termination"] for n in terrain["networks"])
    row = {
        "seed": audit["seed"], "simulation": audit["simulationSubdivision"], "render": audit["renderSubdivision"],
        "threshold": terrain["riverAreaThreshold"], "seconds": measurement["generationMs"] / 1000,
        "seconds_with_audit": measurement["generationIncludingAuditMs"] / 1000,
        "sampled_unity_peak_mib": measurement.get("sampledPeakUnityBytes", 0) / 2**20,
        "unity_allocated_delta_mib": (measurement.get("unityAllocatedAfterBytes", 0)
                                      - measurement.get("unityAllocatedBeforeBytes", 0)) / 2**20,
        "managed_delta_mib": (measurement.get("managedAfterBytes", 0)
                              - measurement.get("managedBeforeBytes", 0)) / 2**20,
        "raw_networks": len(raw), "raw_length": sum(raw), "raw_p50": median(raw) if raw else 0, "raw_p90": q90(raw),
        "raw_confluences": end["Confluence"], "raw_ocean": end["OceanCoast"],
        "raw_closed": end["TrueClosedBasin"], "raw_incidental": end["TinyNoiseDepression"],
        "raw_flat": end["FlatRequiringRouting"], "raw_failed": end["RoutingFailure"],
        "unexpected_broken": native.get("unexpectedBroken"),
        "uncovered_active_components": (native["unexpectedBroken"] - end["RoutingFailure"]
                                        if "unexpectedBroken" in native else None),
        "routing_failure_triangles": terrain["routingFailureTriangles"],
        "raw_material_uphill": native.get("rawMaterialUphill"),
        "routing_minima": next(x["sampled"] for x in native["minima"] if x["stage"] == "production-routing"),
        "raw_significant_basins": len(significant(surface["production-routing"], audit["radius"])),
        "displaced_significant_basins": len(significant(surface["displaced"], audit["radius"])),
        "routing_basins": len(surface["production-routing"]["basins"]),
        "displaced_roughness": surface["displaced"]["roughness"]["mean"],
        "displaced_slope": surface["displaced"]["slope"]["mean"],
        "sea_contacts": sum(r["state"] == "Contact" for r in sea), "sea_checks": len(sea),
        "bed_handoff_contacts": sum(r["state"] == "Contact" for r in handoffs), "bed_handoff_checks": len(handoffs),
        "lake_river_contacts": sum(r["state"] == "Contact" for r in lake_river), "lake_river_checks": len(lake_river),
        "fitted_mouths": len(fits), "pre_fit_uphill": sum(r["preFitRise"] > bump for r in fits),
        "post_fit_uphill": sum(r["postFitRise"] > bump for r in fits),
        "new_fit_uphill": sum(r["preFitRise"] <= bump < r["postFitRise"] for r in fits),
        "logical_lakes": native["logicalLakes"], "visible_lakes": native["visibleLakes"],
        "sediment_beds": native["sedimentBeds"], "corridors": audit["corridorConnections"],
        "corridor_failure": native["corridorFailure"],
        "direct_ocean_runoff": native.get("directOceanRunoff"), "lake_ocean_runoff": native.get("lakeOceanRunoff"),
        "closed_runoff": native.get("closedRunoff"), "unresolved_runoff": native.get("unresolvedRunoff"),
        "emitted_length": sum(sum(lengths) for lengths in emitted.values()),
    }
    for group, lengths in emitted.items():
        row.update({f"{group}_length": sum(lengths), f"{group}_reaches": len(lengths), f"{group}_p90": q90(lengths)})
    return row


def paired_parcels(base, arm):
    coarse, fine = base["sourceOutcomes"], arm["sourceOutcomes"]
    scale = 4 if arm["renderSubdivision"] > base["renderSubdivision"] else 1
    if len(fine) != len(coarse) * scale:
        raise ValueError("Missing or incompatible parcel audit")
    # L6 centroids correspond approximately to the L7 central child. This is
    # a count of matched locations and carries no parcel-area weighting.
    counts = Counter()
    for i, a in enumerate(coarse):
        b = fine[scale * i + scale - 1]
        if (a & 1) and (b & 1):
            counts["common"] += 1
            for name, flag in (("raw_ocean", 2), ("logical_ocean", 4), ("via_corridor", 8),
                               ("via_lake", 16), ("logical_closed", 32)):
                if (a ^ b) & flag:
                    counts[f"{name}_changed"] += 1
                    counts[f"{name}_{'lost' if a & flag else 'gained'}"] += 1
        elif (a ^ b) & 1:
            counts["single_arm_only"] += 1
    return dict(counts)


def paired_basins(base, arm, stage):
    radius = base["radius"]
    reference = significant(stages(base)[stage], radius)
    observed = stages(arm)[stage]["basins"]
    unused = set(range(len(observed)))
    output = []
    for basin in sorted(reference, key=lambda x: -x["area"]):
        point = direction(basin["direction"])
        choices = [(distance(point, direction(observed[i]["direction"])), i) for i in unused
                   if observed[i]["area"] >= 0.5 * basin["area"]]
        separation, index = min(choices, default=(math.inf, -1))
        # About one coarse mean vertex spacing at radius 8.
        match = observed[index] if separation <= 0.018 else None
        if match:
            unused.remove(index)
        output.append({"stage": stage, "floor": basin["floor"], "direction": basin["direction"],
                       "matched_floor": match["floor"] if match else None,
                       "floor_shift": separation * radius if match else None,
                       "area": basin["area"], "matched_area": match["area"] if match else None,
                       "volume": basin["volume"], "matched_volume": match["volume"] if match else None,
                       "spill": basin["spillRelativeSea"] if basin["hasSpill"] else None,
                       "matched_spill": match["spillRelativeSea"] if match and match["hasSpill"] else None,
                       "subsea": basin["seaBand"] == "below",
                       "matched_subsea": match["seaBand"] == "below" if match else None})
    return output


def high_flow(native, threshold):
    return [r for r in native["routes"] if r["sourceFacet"] >= 0 and r["peakRunoff"] >= 2 * threshold]


def selected_sources(native, threshold):
    selected = []
    for route in sorted(high_flow(native, threshold), key=lambda r: (-r["peakRunoff"], r["sourceFacet"])):
        point = direction(route["sourceDirection"])
        if all(distance(point, prior) >= 0.025 for _, prior in selected):
            selected.append((route, point))
        if len(selected) == 20:
            break
    return selected


def describe_path(route, native, terrain):
    by_id = {r["id"]: r for r in native["routes"]}
    terminal = route
    logical_seen = {route["id"]}
    while terminal["next"] in by_id and terminal["next"] not in logical_seen:
        terminal = by_id[terminal["next"]]
        logical_seen.add(terminal["id"])
    geometric = route
    geometric_seen = {route["id"]}
    while geometric["state"] == "Contact" and immediate_receiver(geometric) in by_id:
        receiver = immediate_receiver(geometric)
        if receiver in geometric_seen:
            break
        geometric = by_id[receiver]
        geometric_seen.add(receiver)
    networks = terrain["networks"]
    network = networks[int(route["id"].partition(":")[2])]
    raw_end = network
    raw_seen = {raw_end["id"]}
    while 0 <= raw_end["junctionNetwork"] < len(networks) and raw_end["junctionNetwork"] not in raw_seen:
        raw_end = networks[raw_end["junctionNetwork"]]
        raw_seen.add(raw_end["id"])
    return {"route": route["id"], "raw_reach_length": network["length"], "raw_termination": network["termination"],
            "raw_end_termination": raw_end["termination"], "raw_end_facet": raw_end["profile"][-1]["facet"],
            "destination": terminal["destination"], "source": route["sourceDirection"], "runoff": route["peakRunoff"],
            "emitted": bool(route["reaches"]), "local_state": route["state"], "terminal_route": terminal["id"],
            "terminal": terminal["terminal"], "end": terminal["end"], "component": terminal["oceanComponent"],
            "end_state": terminal["state"], "handoffs": len(logical_seen) - 1,
            "geometric_end_route": geometric["id"], "geometric_end_state": geometric["state"],
            "verified_handoffs": len(geometric_seen) - 1}


def paired_paths(base, arm):
    base_terrain = base[0]["audit"]["globalTerrain"]
    arm_terrain = arm[0]["audit"]["globalTerrain"]
    threshold = base_terrain["riverAreaThreshold"]
    candidates = [(r, direction(r["sourceDirection"])) for r in high_flow(arm[1], threshold)]
    output = []
    for route, point in selected_sources(base[1], threshold):
        choice = min(candidates, key=lambda item: distance(item[1], point), default=None)
        separation = distance(choice[1], point) if choice else math.inf
        match = describe_path(choice[0], arm[1], arm_terrain) if separation <= 0.009 else None
        if match:
            candidates.remove(choice)
        output.append({"coarse": describe_path(route, base[1], base_terrain), "matched": match,
                       "source_shift": separation * base[0]["audit"]["radius"] if match else None})
    return output


def basin_catchments(base, arm):
    """Compare substantial reported inland deliveries by receiving position."""
    radius = base["radius"]
    reference = [t for t in base["terminals"] if t["destination"] == "InlandClosed" and t["located"]
                 and t["catchment"] >= 0.001 * 4 * math.pi * radius ** 2]
    observed = [t for t in arm["terminals"] if t["destination"] == "InlandClosed" and t["located"]]
    output = []
    for terminal in sorted(reference, key=lambda x: -x["catchment"]):
        point = direction(terminal["position"])
        match = min(observed, key=lambda t: distance(point, direction(t["position"])), default=None)
        if match and distance(point, direction(match["position"])) > 0.018:
            match = None
        if match:
            observed.remove(match)
        output.append({"terminal": terminal["id"], "area": terminal["catchment"], "runoff": terminal["runoff"],
                       "matched_terminal": match["id"] if match else None,
                       "matched_area": match["catchment"] if match else None,
                       "matched_runoff": match["runoff"] if match else None})
    return output


def witness(audit):
    facet = 67312 if audit["renderSubdivision"] == 6 else 4 * 67312 + 3
    flags = audit["sourceOutcomes"][facet]
    return {"facet": facet, "sampled": bool(flags & 1), "raw_ocean": bool(flags & 2),
            "logical_ocean": bool(flags & 4), "via_corridor": bool(flags & 8),
            "via_lake": bool(flags & 16), "logical_closed": bool(flags & 32)}


def paired_row(comparison):
    parcels = comparison["parcels"]
    common = parcels.get("common", 0)
    basins = comparison["protected_basins"]
    routing = [b for b in basins if b["stage"] == "production-routing"]
    displaced = [b for b in basins if b["stage"] == "displaced"]
    paths = comparison["paths"]
    matches = [p for p in paths if p["matched"] is not None]
    return {
        "seed": comparison["seed"], "arm": comparison["arm"], "common_parcels": common,
        "single_arm_parcels": parcels.get("single_arm_only", 0),
        "raw_ocean_switch_pct": 100 * parcels.get("raw_ocean_changed", 0) / common if common else None,
        "logical_ocean_switch_pct": 100 * parcels.get("logical_ocean_changed", 0) / common if common else None,
        "logical_closed_switch_pct": 100 * parcels.get("logical_closed_changed", 0) / common if common else None,
        "displaced_basin_inventory": len(displaced),
        "displaced_basin_matches": sum(b["matched_floor"] is not None for b in displaced),
        "routing_basin_inventory": len(routing),
        "routing_basin_matches": sum(b["matched_floor"] is not None for b in routing),
        "inland_catchments": len(comparison["inland_catchments"]),
        "inland_catchment_matches": sum(t["matched_terminal"] is not None for t in comparison["inland_catchments"]),
        "high_flow_sources": len(paths), "high_flow_matches": len(matches),
        "high_flow_raw_destination_switches": sum(p["matched"]["raw_end_termination"] != p["coarse"]["raw_end_termination"]
                                                  for p in matches),
        "high_flow_logical_destination_switches": sum(p["matched"]["destination"] != p["coarse"]["destination"]
                                                      or p["matched"]["component"] != p["coarse"]["component"]
                                                      for p in matches),
        "retained_residual_rms": (comparison["refinement"] or {}).get("retainedResidualRms"),
        "native_residual_rms": (comparison["refinement"] or {}).get("nativeResidualRms"),
    }


def summarize(campaign):
    manifest = load(campaign / "campaign.json")
    rows, comparisons, jobs, configs, witnesses = [], [], {}, {}, {}
    seen = set()
    for job in manifest["experiments"]:
        seed, variant = job["seed"], job["variant"]
        arm = ARMS[variant]
        if (seed, arm) in seen:
            raise ValueError(f"Duplicate H4.1 job {seed}/{arm}")
        seen.add((seed, arm))
        directory = campaign / "experiments" / f"{seed}-{variant}"
        config = load(directory / "configuration.json")
        if seed in configs and configs[seed] != config:
            raise ValueError(f"Saved configuration fields differ for {seed}/{arm}")
        configs[seed] = config
        if job["status"] != "complete":
            continue
        result, native = load(directory / "audit.json"), load(directory / "native-hydrology.json")
        audit = result["audit"]
        if (result["configurationHash"] != job["configurationHash"]
                or result["sourceFingerprint"] != manifest["sourceFingerprint"]
                or seed != audit["seed"] or seed != native["seed"]
                or audit["simulationSubdivision"] != 6 or audit["renderSubdivision"] != (6 if arm == "B" else 7)
                or audit["renderSubdivision"] != native["subdivision"]
                or audit["globalTerrain"]["filterStrength"] != 0):
            raise ValueError(f"Mismatched H4.1 inputs or result in {directory}")
        physical_threshold = native["extractionMultiplier"] * 4 * math.pi * audit["radius"] ** 2 / (10 * 4**6 + 2)
        if not math.isclose(physical_threshold, audit["globalTerrain"]["riverAreaThreshold"], rel_tol=1e-6):
            raise ValueError(f"Extraction threshold is not in mean L6 cell areas for {seed}/{arm}")
        rows.append({"arm": arm, **metrics(result, native)})
        jobs.setdefault(seed, {})[arm] = (result, native)
        if seed == 123456:
            witnesses[arm] = witness(audit)
    for seed, arms in jobs.items():
        if "B" not in arms:
            continue
        base = arms["B"][0]["audit"]
        expected = base["globalTerrain"]["riverAreaThreshold"]
        for arm, pair in sorted(arms.items()):
            if arm == "B":
                continue
            audit = pair[0]["audit"]
            if (audit["oceanMaskHash"] != base["oceanMaskHash"] or audit["sea"] != base["sea"]
                    or audit["globalTerrain"]["riverAreaThreshold"] != expected):
                raise ValueError(f"Sea, mask or physical extraction threshold differs for {seed}/{arm}")
            comparisons.append({"seed": seed, "arm": arm, "parcels": paired_parcels(base, audit),
                                "protected_basins": paired_basins(base, audit, "displaced")
                                + paired_basins(base, audit, "production-routing"),
                                "inland_catchments": basin_catchments(base, audit),
                                "paths": paired_paths(arms["B"], pair), "refinement": pair[0].get("refinement")})
    return {"campaign": campaign.name, "revision": manifest["revision"], "unity": manifest["unityVersion"],
            "source_fingerprint": manifest["sourceFingerprint"], "status": dict(Counter(j["status"] for j in manifest["experiments"])),
            "rows": sorted(rows, key=lambda r: (r["seed"], r["arm"])), "comparisons_vs_b": comparisons,
            "seed_123456_destination_witness": witnesses}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("campaign", type=Path)
    parser.add_argument("output_directory", type=Path)
    args = parser.parse_args()
    summary = summarize(args.campaign)
    args.output_directory.mkdir(parents=True, exist_ok=True)
    (args.output_directory / "summary.json").write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")
    tables = {"metrics": summary["rows"], "paired": [paired_row(pair) for pair in summary["comparisons_vs_b"]]}
    for name, rows in tables.items():
        if rows:
            with (args.output_directory / f"{name}.csv").open("w", newline="", encoding="utf-8") as file:
                writer = csv.DictWriter(file, fieldnames=rows[0].keys())
                writer.writeheader()
                writer.writerows(rows)
    print(summary["status"])
