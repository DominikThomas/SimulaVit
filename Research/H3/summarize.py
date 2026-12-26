"""Summarize a coastal campaign run with -coastalNativeHydrology."""

import argparse
import collections
import json
from pathlib import Path


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def summarize(directory):
    manifest = load(directory / "campaign.json")
    captures = []
    for job in manifest["experiments"]:
        name = f'{job["seed"]}-{job["variant"]}'
        path = directory / "experiments" / name
        measurement = load(path / "audit.json")
        capture = load(path / "native-hydrology.json")
        if job["status"] != "complete" or measurement["configurationHash"] != job["configurationHash"]:
            raise ValueError(f"Incomplete or mismatched job {name}")
        if measurement["sourceFingerprint"] != manifest["sourceFingerprint"]:
            raise ValueError(f"Source fingerprint mismatch in {name}")
        if capture["seed"] != job["seed"] or capture["subdivision"] != measurement["audit"]["renderSubdivision"]:
            raise ValueError(f"Native capture mismatch in {name}")
        captures.append(summarize_capture(name, measurement, capture))
    return {"campaign": directory.name, "revision": manifest["revision"], "unity": manifest["unityVersion"],
            "sourceFingerprint": manifest["sourceFingerprint"], "captures": captures}


def summarize_capture(name, measurement, capture):
    audit = measurement["audit"]
    terrain = audit["globalTerrain"]
    routes = {route["id"]: route for route in capture["routes"]}
    lengths = collections.Counter()
    reach_counts = collections.Counter()
    route_lengths = {}
    for route in routes.values():
        group = route["id"].split(":", 1)[0]
        reach_count = len(route["reaches"])
        route_lengths[route["id"]] = sum(reach["length"] for reach in route["reaches"])
        lengths[group] += route_lengths[route["id"]]
        reach_counts[group] += reach_count
    total = sum(lengths.values())
    direct = [r for r in routes.values() if r["reaches"] and not r["next"]
              and r["terminal"].startswith("OceanCoast")]
    lake = [r for r in routes.values() if r["reaches"] and r["next"].startswith("lake:")]
    joins = [r for r in routes.values() if r["reaches"] and r["next"].startswith(("network:", "corridor:"))]
    ordinary = [r for r in routes.values() if r["id"].startswith("network:")]
    high = [r for r in ordinary if r["peakRunoff"] >= 2 * terrain["riverAreaThreshold"]]
    material = [r for r in direct if r["fitted"] and r["preFitRise"] <= capture["visibleBumpTolerance"] < r["postFitRise"]]

    def contacts(items):
        return dict(collections.Counter(r["state"] for r in items))

    def trace(start):
        chain = []
        seen = set()
        route = start
        while route:
            key = route["id"]
            if key in seen:
                return chain, "Cycle"
            seen.add(key)
            chain.append(key)
            if route["state"] != "Contact" or not route["next"]:
                return chain, route["state"]
            route = routes.get(route["next"])
        return chain, "MissingReceiver"

    def witness(route):
        chain, state = trace(route)
        end = routes[chain[-1]]
        values = {k: route[k] for k in ("id", "sourceFacet", "state", "reason", "peakRunoff", "next", "gap",
                                       "end", "expected", "hasWaterShell", "wetMargin", "preFitRise", "postFitRise")}
        values.update(chain=chain, chainState=state, chainReason=end["reason"], chainEnd=end["end"],
                      length=route_lengths[route["id"]])
        if route["reaches"]:
            points = route["reaches"][0]["points"]
            values["pathStart"] = points[0]
            values["pathMiddle"] = points[len(points) // 2]
        return values

    def select(items, by):
        return [witness(r) for r in sorted(items, key=by, reverse=True)[:3]]

    surfaces = {s["stage"]: {"basins": len(s["basins"]),
                            "aboveSeaFloors": sum(b["seaBand"] == "above" for b in s["basins"]),
                            "landArea": s["landArea"], "hash": s["hash"], "oceanMaskHash": s["oceanMaskHash"]}
                for s in terrain["surfaces"]}
    return {
        "job": name, "simulation": audit["simulationSubdivision"], "render": audit["renderSubdivision"],
        "sea": audit["sea"], "terrainSeed": terrain["terrainSeed"], "bathymetrySeed": terrain["bathymetrySeed"],
        "seconds": measurement["generationMs"] / 1000, "withAuditSeconds": measurement["generationIncludingAuditMs"] / 1000,
        "cache": audit["cacheProvenance"], "oceanMaskHash": audit["oceanMaskHash"],
        "retainedInlandSeas": terrain["retainedInlandSeas"], "threshold": terrain["riverAreaThreshold"],
        "filter": terrain["filterStrength"], "minima": capture["minima"], "surfaces": surfaces,
        "rawNetworks": len(terrain["networks"]), "rawLength": terrain["networkLength"],
        "rawTerminations": dict(collections.Counter(n["termination"] for n in terrain["networks"])),
        "routingFailureTriangles": terrain["routingFailureTriangles"], "reachCounts": dict(reach_counts),
        "lengths": dict(lengths), "totalLength": total, "ordinaryPercent": 100 * lengths["network"] / total,
        "logicalLakes": capture["logicalLakes"], "visibleLakes": capture["visibleLakes"], "sedimentBeds": capture["sedimentBeds"],
        "bedRaisedArea": audit["convertedLakeBeds"]["raisedArea"],
        "bedRaisedVertices": audit["convertedLakeBeds"]["raisedVertices"],
        "corridorCandidates": audit["corridorCandidates"], "corridors": audit["corridorConnections"],
        "corridorFailure": capture["corridorFailure"], "outletSummary": capture["outletSummary"], "delivery": capture["delivery"],
        "directSea": {group: contacts(r for r in direct if r["id"].startswith(group + ":"))
                      for group in ("network", "lake", "corridor")},
        "directSeaNoShell": sum(r["state"] != "Contact" and not r["hasWaterShell"] for r in direct),
        "lakeHandoffs": contacts(lake), "bedGapOver001": sum(r["state"] == "Gap" and r["gap"] > .001 for r in lake),
        "riverAndCorridorHandoffs": contacts(joins), "fitOrdinaryMouths": sum(r["fitted"] for r in direct),
        "visibleBumpTolerance": capture["visibleBumpTolerance"], "newMaterialMouthRises": [witness(r) for r in material],
        "emittedHighFlowChains": dict(collections.Counter(trace(r)[1] for r in high if r["reaches"])),
        "absentHighFlow": sum(not r["reaches"] for r in high),
        "absentOrdinary": sum(not r["reaches"] for r in ordinary),
        "examples": {
            "seaGaps": select((r for r in direct if r["state"] == "Gap"), lambda r: r["gap"]),
            "bedGaps": select((r for r in lake if r["state"] == "Gap"), lambda r: r["gap"]),
            "bedContacts": select((r for r in lake if r["state"] == "Contact" and r["id"].startswith("network:")), lambda r: r["peakRunoff"]),
            "brokenHighFlow": select((r for r in high if r["reaches"] and trace(r)[1] not in ("Contact", "Closed")), lambda r: r["peakRunoff"]),
            "verifiedJoins": select((r for r in joins if r["state"] == "Contact" and r["id"].startswith("network:")), lambda r: r["peakRunoff"]),
            "ocean": select((r for r in high if r["reaches"] and trace(r)[1] == "Contact"), lambda r: r["peakRunoff"]),
            "inland": select((r for r in high if r["reaches"] and trace(r)[1] == "Closed"), lambda r: r["peakRunoff"]),
            "longOrdinary": select((r for r in high if r["reaches"]), lambda r: route_lengths[r["id"]]),
        },
    }


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("campaign", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    args.output.write_text(json.dumps(summarize(args.campaign), indent=2) + "\n", encoding="utf-8")
