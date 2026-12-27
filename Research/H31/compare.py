"""Compare matched native H3.1 presentation routes and authority hashes."""

import argparse
import collections
import json
import math
from pathlib import Path


def load(path):
    return json.loads(path.read_bytes())


def capture(directory, name):
    path = directory / "experiments" / name
    data = load(path / "native-hydrology.json")
    measure = load(path / "audit.json")
    manifest = load(directory / "campaign.json")
    job = next(j for j in manifest["experiments"] if name == f'{j["seed"]}-{j["variant"]}')
    if (job["status"] != "complete" or measure["configurationHash"] != job["configurationHash"]
            or measure["sourceFingerprint"] != manifest["sourceFingerprint"] or data["seed"] != job["seed"]):
        raise ValueError(f"Incomplete or mismatched evidence in {path}")
    return data, measure


def point(value):
    return value["x"], value["y"], value["z"]


def subtract(a, b):
    return tuple(x - y for x, y in zip(a, b))


def dot(a, b):
    return sum(x * y for x, y in zip(a, b))


def arc(a, b, radius):
    length_a, length_b = math.hypot(*a), math.hypot(*b)
    chord = math.hypot(*(x / length_a - y / length_b for x, y in zip(a, b)))
    return 2 * radius * math.asin(min(1, chord * 0.5))


class Case:
    def __init__(self, data, measure):
        self.routes = {r["id"]: r for r in data["routes"]}
        self.radius = measure["audit"]["radius"]
        self.tolerance = 0.000002 * self.radius
        self.grade_tolerance = data["visibleBumpTolerance"]
        self.threshold = measure["audit"]["globalTerrain"]["riverAreaThreshold"]
        self.paths = {key: [list(map(point, reach["points"])) for reach in r["reaches"]]
                      for key, r in self.routes.items() if r["reaches"]}

    def next(self, route):
        return self.routes[route].get("geometricNext", self.routes[route]["next"])

    def join(self, start, path):
        best, tail = math.inf, []
        for index, (a, b) in enumerate(zip(path, path[1:])):
            edge = subtract(b, a)
            delta = subtract(start, a)
            station = max(0, min(1, dot(delta, edge) / max(1e-30, dot(edge, edge))))
            candidate = tuple(x + station * y for x, y in zip(a, edge))
            distance = math.dist(start, candidate)
            if distance < best:
                best, tail = distance, [candidate, *path[index + 1:]]
        return best, tail

    def length(self, path):
        return sum(arc(a, b, self.radius) for a, b in zip(path, path[1:]))

    def walk(self, route):
        """H2-style centreline walk. Trim receiver lengths at the join and stop at unproven jumps."""
        if route not in self.paths:
            return 0.0, "absent"
        visited = set()
        path = self.paths[route][0]
        length = 0.0
        while route not in visited:
            visited.add(route)
            length += self.length(path)
            state = self.routes[route]["state"]
            target = self.next(route)
            if state != "Contact" or not target:
                return length, state
            end = path[-1]
            if target.startswith("lake:"):
                choices = self.paths.get("bed:" + target.split(":")[1], [])
                while choices:
                    index, (distance, tail) = min(enumerate(self.join(end, p) for p in choices), key=lambda x: x[1][0])
                    if distance > self.tolerance:
                        break
                    length += self.length(tail)
                    end = tail[-1]
                    choices = choices[:index]
                if target not in self.paths and self.routes[target]["state"] == "Closed":
                    return length, "Closed"
            if target not in self.paths:
                return length, "missingReceiver"
            distance, path = self.join(end, self.paths[target][0])
            if distance > self.tolerance:
                return length, "centrelineUnverified"
            route = target
        return length, "cycle"

    def high_flow(self):
        return {key for key, route in self.routes.items()
                if key.startswith("network:") and route["peakRunoff"] >= 2 * self.threshold}

    def ocean(self):
        return {key for key, r in self.routes.items()
                if key in self.paths and not r["next"] and r["terminal"].startswith("OceanCoast")}

    def bed(self):
        return {key for key, r in self.routes.items() if key in self.paths and r["next"].startswith("lake:")}

    def grade(self, key):
        r = self.routes[key]
        return (r["fitted"] and r["preFitRise"] <= self.grade_tolerance < r["postFitRise"])

    def counts_lengths(self):
        result = collections.defaultdict(lambda: [0, 0.0])
        for key, r in self.routes.items():
            count, length = result[key.split(":")[0]]
            result[key.split(":")[0]] = [count + len(r["reaches"]), length + sum(x["length"] for x in r["reaches"])]
        return dict(result)


def compare(before, after, name, receiver_control=None):
    control, control_measure = capture(before, name)
    candidate, candidate_measure = capture(after, name)
    for key in ("configurationHash", "sourceFingerprint"):
        if control_measure[key] != candidate_measure[key]:
            raise ValueError(f"{key} mismatch in {name}")
    a, b = Case(control, control_measure), Case(candidate, candidate_measure)
    baseline, corrected = control_measure["audit"], candidate_measure["audit"]
    authority = {k: control[k] == candidate[k] and bool(control[k]) for k in (
        "tinAuthority", "lakeAuthority", "deliveryAuthority", "surfaceAuthority", "mouthAuthority")}
    for key in ("displacedHash", "topologyHash", "oceanMaskHash", "sourceOutcomes", "totalRunoff", "totalCatchment"):
        authority[key] = baseline[key] == corrected[key]
    authority["stages"] = [(r["stage"], r["hash"], r["oceanMaskHash"]) for r in baseline["globalTerrain"]["surfaces"]] == [
        (r["stage"], r["hash"], r["oceanMaskHash"]) for r in corrected["globalTerrain"]["surfaces"]]
    authority["logicalLinks"] = {key: (r["next"], r["terminal"], r["sourceFacet"]) for key, r in a.routes.items()} == {
        key: (r["next"], r["terminal"], r["sourceFacet"]) for key, r in b.routes.items()}

    def cohort(first, second):
        same = first & second
        state_a = lambda key: a.routes[key]["state"]
        state_b = lambda key: b.routes[key]["state"]
        return {"counts": [len(first), len(second)],
                "statuses": [dict(sorted(collections.Counter(map(state_a, first)).items())),
                             dict(sorted(collections.Counter(map(state_b, second)).items()))],
                "repaired": sorted(k for k in same if state_a(k) != "Contact" and state_b(k) == "Contact" and a.next(k) == b.next(k)),
                "contactWithCorrectedReceiver": sorted(k for k in same if state_a(k) != "Contact" and state_b(k) == "Contact" and a.next(k) != b.next(k)),
                "lost": sorted(k for k in same if state_a(k) == "Contact" and state_b(k) != "Contact"),
                "removed": sorted(first - second), "added": sorted(second - first)}

    high_a, high_b = a.high_flow(), b.high_flow()
    same_high = high_a & high_b & a.paths.keys() & b.paths.keys()
    walks = [(key, a.walk(key), b.walk(key)) for key in sorted(same_high)]
    p90 = lambda values: sorted(values)[math.ceil(.9 * len(values)) - 1] if values else None
    ocean = cohort(a.ocean(), b.ocean())
    ocean["lostWithBaselineGradeViolation"] = [k for k in ocean["lost"] if a.grade(k)]
    station_repairs = []
    if receiver_control is not None:
        reference, measurement = capture(receiver_control, name)
        if measurement["configurationHash"] != candidate_measure["configurationHash"]:
            raise ValueError(f"Receiver control configuration mismatch in {name}")
        c = Case(reference, measurement)
        station_repairs = sorted(k for k in c.bed() & b.bed() if c.next(k) == b.next(k) and
                                 c.routes[k]["state"] == "Gap" and b.routes[k]["state"] == "Contact")
    return {"job": name, "authority": authority,
            "ocean": ocean, "bed": cohort(a.bed(), b.bed()),
            "stationRepairsAfterReceiverCorrection": station_repairs,
            "materialOrdinaryFits": [sorted(k for k in c.ocean() if c.grade(k)) for c in (a, b)],
            "countsLengths": [c.counts_lengths() for c in (a, b)],
            "generationMs": [control_measure["generationMs"], candidate_measure["generationMs"]],
            "sameEmittedHighFlow": len(walks), "absentHighFlow": [len(high_a - a.paths.keys()), len(high_b - b.paths.keys())],
            "connectedHighFlowP90": [p90([row[i][0] for row in walks]) for i in (1, 2)],
            "connectedHighFlowOutcomes": [dict(collections.Counter(row[i][1] for row in walks)) for i in (1, 2)],
            "highFlowStatusChanges": [row for row in walks if row[1][1] != row[2][1]],
            "changedGeometryWitnesses": {key: [a.routes[key]["reason"], b.routes[key]["reason"], a.routes[key]["gap"], b.routes[key]["gap"]]
                for key in sorted((a.bed() | a.ocean()) & b.routes.keys()) if a.routes[key]["state"] != b.routes[key]["state"]}}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("before", type=Path)
    parser.add_argument("after", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("cases", nargs="+", help="Experiment IDs, such as 123456-T0")
    parser.add_argument("--receiver-control", type=Path, help="Optional capture after receiver correction but before cap fitting")
    args = parser.parse_args()
    result = [compare(args.before, args.after, name, args.receiver_control) for name in args.cases]
    args.output.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
