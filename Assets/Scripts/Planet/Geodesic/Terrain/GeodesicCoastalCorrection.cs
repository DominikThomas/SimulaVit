using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEngine;

/// <summary>Proposes bounded edits on dry land and checks them with the production facet tracer.</summary>
internal sealed class GeodesicCoastalCorrection
{
    private const int MaximumLocalVertices = 1400, MaximumProbedComponents = 192, TraceSteps = 192;

    [Serializable]
    internal sealed class Site
    {
        public int floor, primaryEdges, witnessFacet = -1, localProbes, deliveredParcel = -1;
        public float depth, distance, barrier, rimMinimum, rimRelief, maxLift, maxCut;
        public double beforeArea, afterArea, affectedArea, fillVolume, cutVolume, routeLength;
        public bool eligible, accepted, renderOnly, breached, productionPrimary;
        public string reason, floorTin, sourceTin;
        public string protection, adjacentProtection;
        public float depthLimit, barrierLimit, numericalDepthLimit, rimMinimumRequired;
        public int patchVertices;
        public TraceEvidence initialTrace;
        public List<Attempt> attempts;
    }

    [Serializable]
    internal sealed class Attempt
    {
        public float allowedCut, arcBudget, approachArc;
        public int edgeBudget, approachEdges, primaryRoots;
        public int edgeStops, arcStops, patchStops, wetStops, headStops, dryFloorStops, crestStops, dominatedLabels;
        public int crestCutLimited, crestHeadLimited, crestDryFloorLimited, crestUncut;
        public int blockedCutVertices;
        public string reason, blockedCutProtection;
        public GradeEvidence grade;
        public TraceEvidence floorTrace, nearbyTrace;
        public double verifiedArc;
    }

    [Serializable]
    internal sealed class GradeEvidence
    {
        public int vertex, neighbor;
        public string edgeRole;
        public float original, proposed, permitted, excess;
    }

    [Serializable]
    internal sealed class TraceEvidence
    {
        public string termination, failure, contact, cornerWitnesses;
        public int samples, endpointFacet = -1, failureStartFacet = -1, failureEndFacet = -1;
        public int retainedComponent = -1, primaryComponent;
        public bool endpointOnPatchBoundary, retainedBoundary, primaryRenderWitness;
        public double endpointRelativeSea, lastAcceptedHydrology, lastAcceptedVisible;
    }

    internal sealed class Result
    {
        internal readonly List<Site> Sites = new();
        internal readonly Dictionary<int, float> Changes = new();
        internal bool[] AffectedFacets, Ocean;
        internal int Surveyed, ProtectedVertices, NewIsolatedComponents, ConnectedWaterChanges, ProtectedPocketChanges;
        internal double Milliseconds;
        internal string Unavailable;
    }

    private readonly GeodesicCoastalCorrectionSettings limits;
    private readonly GeodesicCoastalTerrainAudit survey;
    private readonly GeodesicCoastalTerrainAudit.Stage stage;
    private readonly GeodesicHydrologyTopology graph;
    private readonly GeodesicOceanConnectivity authority;
    private readonly Vector3[] surface;
    [Flags]
    private enum Protection
    {
        None = 0, PrimaryOcean = 1, OtherRetainedSea = 2, ConnectedWetTerrain = 4,
        SubstantialSimulationBasin = 8, GeologicalInfill = 16, PriorCorrectionWitness = 32,
        NeighboringPocket = 64, NonTargetWetTerrain = 128, UnmappedRetainedWater = 256
    }

    private readonly bool[] frozenOcean;
    private readonly Protection[] directProtection, adjacentProtection;
    private readonly HashSet<int> reserved = new();
    private readonly int[] facetStarts, incidents;
    private readonly float lift, barrier, cut, radius, sea, tolerance;
    private readonly double epsilon;

    internal static Result Plan(PlanetGenerator owner, GeodesicHydrologyTopology graph, IcosphereDirectionMapping mapping,
        IcosphereRenderGeometry ocean, Vector3[] surface, bool[] retained, float[] heights, double epsilon)
    {
        // The caller supplies a detached mesh vertex array. A rolled-back batch never
        // publishes that array to the terrain mesh or the generation caches.
        var watch = Stopwatch.StartNew();
        var planner = new GeodesicCoastalCorrection(owner, graph, mapping, ocean, surface, retained, heights, epsilon);
        var result = planner.Run();
        result.Milliseconds = watch.Elapsed.TotalMilliseconds;
        return result;
    }

    private GeodesicCoastalCorrection(PlanetGenerator owner, GeodesicHydrologyTopology graph, IcosphereDirectionMapping mapping,
        IcosphereRenderGeometry ocean, Vector3[] surface, bool[] retained, float[] heights, double epsilon)
    {
        limits = owner.CoastalCorrection;
        this.graph = graph; this.surface = surface; this.epsilon = epsilon;
        survey = new GeodesicCoastalTerrainAudit(owner, graph, mapping, ocean, heights);
        stage = survey.Survey(heights);
        authority = owner.OceanConnectivity;
        radius = survey.Radius; sea = survey.Sea; tolerance = survey.Tolerance;
        lift = radius * limits.lift; barrier = radius * limits.barrier; cut = radius * limits.cut;
        frozenOcean = retained;
        if (stage.PrimarySeeds == 0) return;

        survey.MeasureRoutes(stage, primaryOnly: true);
        survey.MeasureRegions(stage);
        directProtection = new Protection[graph.CellCount];
        adjacentProtection = new Protection[graph.CellCount];
        // A pocket mapped to a larger excluded sea must never act as a proxy for
        // filling the whole simulation basin or lowering its rim.
        double maximumCellComponent = limits.diameter * (double)limits.diameter / 16d;
        for (int v = 0; v < graph.CellCount; v++)
        {
            int simulation = survey.Cells[v], id = authority.ComponentId[simulation];
            if (retained[v] || authority.OceanMask[simulation])
                directProtection[v] |= id < 0 ? Protection.UnmappedRetainedWater :
                    id == authority.PrimaryRetainedComponent ? Protection.PrimaryOcean : Protection.OtherRetainedSea;
            if (stage.Labels[v] == GeodesicCoastalTerrainAudit.Connected) directProtection[v] |= Protection.ConnectedWetTerrain;
            if (id >= 0 && authority.Components[id].PlanetAreaFraction > maximumCellComponent)
                directProtection[v] |= Protection.SubstantialSimulationBasin;
            if (owner.GeodesicInfilledRenderVertices?[v] == true) directProtection[v] |= Protection.GeologicalInfill;
        }
        for (int v = 0; v < graph.CellCount; v++)
            foreach (int neighbor in Neighbors(v)) adjacentProtection[v] |= directProtection[neighbor];

        facetStarts = new int[graph.CellCount + 1];
        foreach (int v in graph.Triangles) facetStarts[v + 1]++;
        for (int v = 0; v < graph.CellCount; v++) facetStarts[v + 1] += facetStarts[v];
        incidents = new int[graph.Triangles.Length];
        var offsets = (int[])facetStarts.Clone();
        for (int i = 0; i < graph.Triangles.Length; i++)
            incidents[offsets[graph.Triangles[i]]++] = i / 3;
    }

    private Result Run()
    {
        var result = new Result { Surveyed = stage.Regions.Count };
        if (stage.PrimarySeeds == 0) { result.Unavailable = "no-primary-ocean-witness"; return result; }
        for (int v = 0; v < graph.CellCount; v++)
            if ((directProtection[v] | adjacentProtection[v]) != Protection.None) result.ProtectedVertices++;
        var coastal = Enumerable.Range(0, stage.Regions.Count).Where(i => stage.Regions[i].PrimaryEdges <= limits.oceanEdges)
            .OrderBy(i => stage.Regions[i].PrimaryEdges).ThenBy(i => stage.Regions[i].Floor)
            .ToDictionary(i => i, _ => new List<int>());
        for (int v = 0; v < graph.CellCount; v++)
            if (coastal.TryGetValue(stage.Labels[v], out var members)) members.Add(v);

        double areaRemaining = 4d * Math.PI * radius * radius * limits.area;
        int probed = 0;
        foreach (int id in coastal.Keys.OrderBy(i => stage.Regions[i].PrimaryEdges).ThenBy(i => stage.Regions[i].Floor))
        {
            var region = stage.Regions[id];
            var members = coastal[id];
            var site = new Site
            {
                floor = region.Floor, primaryEdges = region.PrimaryEdges, depth = sea - region.Minimum,
                distance = region.PrimaryDistance, barrier = Mathf.Max(0f, region.PrimaryCrest - sea),
                rimMinimum = region.RimMin, rimRelief = region.RimMax - region.RimMin,
                beforeArea = region.Area, afterArea = region.Area,
                renderOnly = members.All(v => authority.ComponentId[survey.Cells[v]] < 0),
                depthLimit = limits.depth * radius, barrierLimit = barrier, rimMinimumRequired = sea + tolerance
            };
            result.Sites.Add(site);
            site.reason = Screen(region, site, members);
            if (site.reason != null) continue;
            site.eligible = true;
            if (areaRemaining <= 0d) { site.reason = "generation-area-budget"; continue; }
            if (probed >= MaximumProbedComponents) { site.reason = "generation-probe-budget"; continue; }
            probed++;
            var local = Neighborhood(members, limits.routeEdges + limits.blendEdges + 1);
            if (local == null) { site.reason = "local-footprint-limit"; continue; }
            site.patchVertices = local.Count;
            var patch = new Patch(this, local.Keys);
            var before = patch.Build(null);
            if (!HasDryFacetRim(id, members, patch, before))
            { site.reason = "sub-triangle-rim-ambiguous"; continue; }
            int floorFacet = patch.IncidentFacet(site.floor);
            var floor = before.BasinPoint(floorFacet, patch.LocalVertex(site.floor));
            GeodesicTinHydrology.TraceFailure initialFailure = default;
            var initialPath = before.TraceLakeOutlet(floor, null, out var initial, TraceSteps,
                failure: f => initialFailure = f, requireCompletedGrade: true);
            site.initialTrace = DescribeTrace(patch, before, initialPath, initial, initialFailure);
            if (initial != TinTermination.TrueClosedBasin)
            { site.reason = "no-witnessed-closed-floor:" + initial; continue; }
            site.witnessFacet = patch.GlobalFacets[floorFacet];

            var accepted = TryProposal(0f);
            if (accepted == null && limits.mode == GeodesicCoastalCorrectionMode.FillAndLimitedBreach && cut > tolerance)
                accepted = TryProposal(cut * .5f) ?? TryProposal(cut);
            if (accepted == null) continue;

            result.AffectedFacets ??= new bool[graph.TriangleCount];
            foreach (int facet in accepted.Facets) result.AffectedFacets[facet] = true;
            foreach (var t in accepted.Positions)
            {
                surface[t.Key] = t.Value;
                result.Changes.Add(t.Key, t.Value.magnitude - stage.Heights[t.Key]);
            }
            reserved.UnionWith(accepted.WitnessVertices);
            areaRemaining -= site.affectedArea;
            site.accepted = true;
            site.reason = "verified-local-primary-ocean";
            site.afterArea = 0d;

            Proposal TryProposal(float allowedCut)
            {
                var attempt = new Attempt { allowedCut = allowedCut };
                (site.attempts ??= new List<Attempt>()).Add(attempt);
                site.maxLift = site.maxCut = 0f;
                site.fillVolume = site.cutVolume = site.affectedArea = site.routeLength = 0d;
                site.breached = false;
                var candidate = Probe();
                attempt.reason = candidate == null ? site.reason : "verified-local-primary-ocean";
                return candidate;

                Proposal Probe()
                {
                    var route = FindRoute(id, local, attempt);
                    if (route == null)
                    {
                        site.reason = attempt.primaryRoots == 0 ? "no-primary-root-in-patch" : "no-bounded-dry-route";
                        return null;
                    }
                    var proposal = BuildProposal(id, members, route, attempt, site);
                    if (proposal == null) return null;
                    if (site.affectedArea > areaRemaining) { site.reason = "total-area-limit"; return null; }
                    return Verify(patch, before, floor, proposal, site, attempt) ? proposal : null;
                }
            }
        }

        if (result.Changes.Count == 0) return result;
        var after = survey.Survey(GeodesicCoastalAudit.Radii(surface));
        var surviving = new bool[after.Regions.Count];
        var removed = new HashSet<int>(result.Sites.Where(s => s.accepted).Select(s => stage.Labels[s.floor]));
        var afterByOriginal = new Dictionary<int, int>();
        for (int v = 0; v < graph.CellCount; v++)
        {
            int previous = stage.Labels[v], next = after.Labels[v];
            bool connected = previous == GeodesicCoastalTerrainAudit.Connected;
            if (connected != (next == GeodesicCoastalTerrainAudit.Connected)) result.ConnectedWaterChanges++;
            if (previous < 0) continue;
            if (next >= 0) surviving[next] = true;
            if (removed.Contains(previous))
            {
                if (next != GeodesicCoastalTerrainAudit.Dry) result.ProtectedPocketChanges++;
                continue;
            }
            if (next < 0 || (afterByOriginal.TryGetValue(previous, out int seen) && seen != next)) result.ProtectedPocketChanges++;
            else afterByOriginal[previous] = next;
        }
        result.NewIsolatedComponents = surviving.Count(s => !s);
        if (result.NewIsolatedComponents == 0 && result.ConnectedWaterChanges == 0 && result.ProtectedPocketChanges == 0)
            result.Ocean = frozenOcean;
        else
        {
            foreach (var site in result.Sites.Where(s => s.accepted))
            {
                site.accepted = false;
                site.afterArea = site.beforeArea;
                site.reason = "batch-rolled-back-wet-connectivity";
            }
            result.Changes.Clear();
            result.AffectedFacets = null;
        }
        return result;
    }

    private string Screen(GeodesicCoastalTerrainAudit.Region region, Site site, List<int> members)
    {
        if (region.Diameter > limits.diameter * radius) return "diameter";
        if (limits.distance > 0 && site.distance > limits.distance * radius) return "coastal-distance";
        if (site.depth > site.depthLimit && site.barrier > barrier) return "depth-and-barrier-limit";
        if (site.depth > site.depthLimit) return "depth-limit";
        if (site.barrier > barrier) return "barrier-limit";
        float sag = sea * (1f - Mathf.Sqrt((1f + Neighbors(site.floor).Min(n => Cosine(site.floor, n))) * .5f));
        site.numericalDepthLimit = Math.Max(4f * tolerance, sag * .25f);
        if (site.depth <= site.numericalDepthLimit) return "numerical-depth";
        if (region.RimMin < site.rimMinimumRequired) return "wet-rim";
        if (!float.IsFinite(site.rimRelief) || site.rimRelief > Math.Max(barrier * 4f, limits.depth * radius * 2f))
            return "rim-relief";
        Protection direct = Protection.None, adjacent = Protection.None;
        foreach (int v in members)
        {
            direct |= directProtection[v];
            adjacent |= adjacentProtection[v];
            if (reserved.Contains(v)) direct |= Protection.PriorCorrectionWitness;
        }
        site.protection = ProtectionText(direct);
        site.adjacentProtection = ProtectionText(adjacent);
        var protection = direct | adjacent;
        return protection == Protection.None ? null : "protected:" + protection;
    }

    private bool HasDryFacetRim(int id, IEnumerable<int> members, Patch patch, GeodesicTinHydrology before)
    {
        // A vertex component can miss a passage underneath an edge between two
        // nominally dry vertices. Leave the pocket alone if its incident facets
        // do not have a provably dry outer edge against the sea sphere.
        foreach (int global in members.SelectMany(Facets).Distinct())
            for (int corner = 0; corner < 3; corner++)
            {
                int a = graph.Triangles[global * 3 + corner];
                int b = graph.Triangles[global * 3 + (corner + 1) % 3];
                if (stage.Labels[a] == id || stage.Labels[b] == id) continue;
                int facet = patch.LocalFacet(global);
                var start = before.BasinPoint(facet, patch.LocalVertex(a));
                var end = before.BasinPoint(facet, patch.LocalVertex(b));
                if (before.MinimumOutletSegmentRadius(start, end) <= sea + tolerance) return false;
            }
        return true;
    }

    private sealed class Route
    {
        internal int Vertex, Edges, Entry;
        internal float Height, Distance;
        internal Route Downstream;
    }

    private Route FindRoute(int id, Dictionary<int, int> local, Attempt attempt)
    {
        float lengthLimit = limits.routeEdges * MeanEdgeScale;
        attempt.arcBudget = lengthLimit;
        attempt.edgeBudget = limits.routeEdges;
        float allowedCut = attempt.allowedCut;
        Protection blockedCut = Protection.None;
        var blockedCutVertices = allowedCut > 0f ? new HashSet<int>() : null;
        var queue = new GeodesicInlandUplift.DistanceHeap();
        var labels = new Dictionary<int, Route>();
        foreach (int v in local.Keys.OrderBy(v => v))
        {
            if (!frozenOcean[v] || !survey.PrimaryWater(stage, v)) continue;
            labels.Add(v, new Route { Vertex = v, Height = stage.Heights[v] });
            queue.Push(v, labels[v].Height);
        }
        attempt.primaryRoots = labels.Count;
        while (queue.TryPop(out int v, out float value))
        {
            var route = labels[v];
            if (value != route.Height) continue;
            if (route.Edges >= limits.routeEdges) { attempt.edgeStops++; continue; }
            foreach (int next in Neighbors(v))
            {
                if (!local.ContainsKey(next)) { attempt.patchStops++; continue; }
                float length = route.Distance + survey.ArcDistance(graph.CellDirections[v], graph.CellDirections[next]);
                if (length > lengthLimit) { attempt.arcStops++; continue; }
                if (stage.Labels[next] == id && route.Edges > 0)
                {
                    attempt.approachEdges = route.Edges + 1;
                    attempt.approachArc = length;
                    RecordCutProtection();
                    return new Route { Vertex = next, Entry = next, Height = route.Height, Distance = length, Downstream = route };
                }
                float original = surface[next].magnitude;
                if (stage.Labels[next] != GeodesicCoastalTerrainAudit.Dry || original <= sea + tolerance)
                { attempt.wetStops++; continue; }
                float required = Head(route.Height, next, v);
                bool canCut = allowedCut > 0f && CanEdit(next, id);
                float dryFloor = canCut ? DryFloor(next) : 0f;
                float height = canCut ? Mathf.Max(original - allowedCut, dryFloor, required) : original;
                if (height < required) { attempt.headStops++; continue; }
                if (height > original) { attempt.dryFloorStops++; continue; }
                if (height > sea + barrier + tolerance)
                {
                    attempt.crestStops++;
                    if (!canCut) attempt.crestUncut++;
                    else
                    {
                        if (height == original - allowedCut) attempt.crestCutLimited++;
                        if (height == required) attempt.crestHeadLimited++;
                        if (height == dryFloor) attempt.crestDryFloorLimited++;
                    }
                    if (blockedCutVertices != null && !canCut && blockedCutVertices.Add(next))
                        blockedCut |= EditProtection(next, id);
                    continue;
                }
                if (labels.TryGetValue(next, out var prior) && prior.Height <= height) { attempt.dominatedLabels++; continue; }
                labels[next] = new Route { Vertex = next, Height = height, Edges = route.Edges + 1, Distance = length, Downstream = route };
                queue.Push(next, height);
            }
        }
        RecordCutProtection();
        return null;

        void RecordCutProtection()
        {
            attempt.blockedCutVertices = blockedCutVertices?.Count ?? 0;
            attempt.blockedCutProtection = ProtectionText(blockedCut);
        }
    }

    private sealed class Proposal
    {
        internal readonly Dictionary<int, Vector3> Positions = new();
        internal readonly HashSet<int> Facets = new(), WitnessVertices = new();
    }

    private Proposal BuildProposal(int id, List<int> members, Route route, Attempt attempt, Site site)
    {
        float allowedCut = attempt.allowedCut;
        var heights = new Dictionary<int, float>();
        var queue = new GeodesicInlandUplift.DistanceHeap();
        float entryHeight = Mathf.Max(DryFloor(route.Entry), Head(route.Downstream.Height, route.Entry, route.Downstream.Vertex));
        heights.Add(route.Entry, entryHeight);
        queue.Push(route.Entry, entryHeight);
        while (queue.TryPop(out int v, out float height))
        {
            if (heights[v] != height) continue;
            foreach (int next in Neighbors(v))
            {
                if (stage.Labels[next] != id) continue;
                float target = Mathf.Max(DryFloor(next), Head(height, next, v));
                if (heights.TryGetValue(next, out float existing) && existing <= target) continue;
                heights[next] = target;
                queue.Push(next, target);
            }
        }
        if (heights.Count != members.Count) { site.reason = "incomplete-pocket-propagation"; return null; }
        if (members.Any(v => heights[v] - stage.Heights[v] > lift)) { site.reason = "fill-lift-limit"; return null; }

        // Restore as much of the original saddle as the descending route permits.
        var routeVertices = new HashSet<int>();
        float upstream = entryHeight;
        for (var link = route; link.Downstream != null; link = link.Downstream)
        {
            int from = link.Vertex, to = link.Downstream.Vertex;
            float original = surface[to].magnitude;
            float restored = Mathf.Min(original, upstream * Cosine(from, to) - 2f * tolerance);
            routeVertices.Add(to);
            if (link.Downstream.Edges == 0)
            {
                if (restored < original) { site.reason = "immutable-ocean-handoff"; return null; }
                break;
            }
            if (restored + tolerance < link.Downstream.Height) { site.reason = "route-rounding"; return null; }
            if (restored < original - tolerance)
            {
                if (allowedCut <= 0f) { site.reason = "cut-disabled"; return null; }
                if (!CanEdit(to, id)) { site.reason = "cut-protected:" + EditProtection(to, id); return null; }
                if (original - restored > allowedCut + tolerance) { site.reason = "cut-limit"; return null; }
                heights[to] = restored;
            }
            upstream = restored;
        }

        var core = heights.Keys.ToArray();
        var halo = Neighborhood(core, limits.blendEdges);
        if (halo == null) { site.reason = "blend-footprint-limit"; return null; }
        // Blend only where the new profile overtops a low shoulder or would leave a
        // sharp cut bank. The approach is never raised to manufacture a connection.
        foreach (var item in halo)
        {
            int v = item.Key;
            if (item.Value == 0 || routeVertices.Contains(v) || !CanEdit(v, id)) continue;
            float original = surface[v].magnitude, change = 0f;
            foreach (int source in core)
            {
                float a = surface[source].magnitude, b = heights[source];
                float distance = survey.ArcDistance(graph.CellDirections[v], graph.CellDirections[source]);
                float width = (limits.blendEdges + 1) * MeanEdgeScale;
                float weight = 1f - Mathf.SmoothStep(0f, 1f, distance / width);
                float offer = b > a ? Mathf.Clamp(b - original, 0f, b - a) : Mathf.Clamp(b - original, b - a, 0f);
                if (Mathf.Abs(offer * weight) > Mathf.Abs(change)) change = offer * weight;
            }
            if (Mathf.Abs(change) > tolerance && original + change >= DryFloor(v)) heights[v] = original + change;
        }

        var result = new Proposal();
        foreach (var edit in heights)
        {
            int v = edit.Key;
            Vector3 position = surface[v].normalized * edit.Value;
            float delta = position.magnitude - surface[v].magnitude;
            if (Mathf.Abs(delta) <= tolerance) continue;
            if (!CanEdit(v, id)) { site.reason = "edit-protected:" + EditProtection(v, id); return null; }
            if (delta > lift) { site.reason = "edit-lift-limit"; return null; }
            if (-delta > allowedCut + tolerance) { site.reason = "edit-cut-limit"; return null; }
            result.Positions.Add(v, position);
            foreach (int facet in Facets(v)) result.Facets.Add(facet);
            if (delta > 0f) { site.maxLift = Math.Max(site.maxLift, delta); site.fillVolume += survey.Area(v) * delta; }
            else { site.maxCut = Math.Max(site.maxCut, -delta); site.cutVolume -= survey.Area(v) * delta; }
        }
        foreach (var item in result.Positions)
            foreach (int next in Neighbors(item.Key))
            {
                float original = Mathf.Abs(surface[item.Key].magnitude - surface[next].magnitude);
                float gradient = Mathf.Abs(item.Value.magnitude - Position(next).magnitude);
                float length = survey.ArcDistance(graph.CellDirections[item.Key], graph.CellDirections[next]);
                float permitted = tolerance + Mathf.Max(original, limits.grade * length);
                if (gradient > permitted)
                {
                    bool approach = false;
                    for (var link = route; link.Downstream != null; link = link.Downstream)
                        if ((link.Vertex == item.Key && link.Downstream.Vertex == next) ||
                            (link.Vertex == next && link.Downstream.Vertex == item.Key)) { approach = true; break; }
                    bool blend = !core.Contains(item.Key) || result.Positions.ContainsKey(next) && !core.Contains(next);
                    attempt.grade = new GradeEvidence
                    {
                        vertex = item.Key, neighbor = next, edgeRole = approach ? "approach" : blend ? "blend" : "core-neighbor",
                        original = original / length, proposed = gradient / length, permitted = permitted / length,
                        excess = (gradient - permitted) / length
                    };
                    site.reason = "transition-grade";
                    return null;
                }
            }
        foreach (int facet in result.Facets)
        {
            int offset = facet * 3;
            var a = graph.CellDirections[graph.Triangles[offset]];
            var b = graph.CellDirections[graph.Triangles[offset + 1]];
            var c = graph.CellDirections[graph.Triangles[offset + 2]];
            site.affectedArea += radius * (double)radius * GeodesicHydrologyTopology.SphericalTriangleArea(a, b, c);
        }
        site.routeLength = route.Distance;
        site.breached = site.maxCut > 0f;
        if (result.Positions.Count > 0) return result;
        site.reason = "no-effective-edits";
        return null;

        Vector3 Position(int v) => result.Positions.TryGetValue(v, out var position) ? position : surface[v];
    }

    private bool Verify(Patch patch, GeodesicTinHydrology before, TinPoint floor, Proposal proposal, Site site, Attempt attempt)
    {
        var after = patch.Build(proposal.Positions);
        GeodesicTinHydrology.TraceFailure floorFailure = default;
        var floorPath = after.TraceLakeOutlet(floor, null, out var floorEnd, TraceSteps,
            failure: f => floorFailure = f, requireCompletedGrade: true);
        attempt.floorTrace = DescribeTrace(patch, after, floorPath, floorEnd, floorFailure);
        if (attempt.floorTrace.contact != "primary-ocean")
        {
            string detail = attempt.floorTrace.contact ?? attempt.floorTrace.failure;
            site.reason = "local-floor:" + floorEnd + (detail == null ? "" : ":" + detail);
            return false;
        }
        double floorLength = 0d;
        for (int i = 1; i < floorPath.Length; i++)
            floorLength += survey.ArcDistance(after.Direction(floorPath[i - 1]), after.Direction(floorPath[i]));
        attempt.verifiedArc = floorLength;
        if (floorLength > limits.routeEdges * MeanEdgeScale) { site.reason = "verified-route-length"; return false; }
        site.routeLength = floorLength;
        Retain(floorPath);
        var probes = new SortedSet<int>();
        foreach (int global in proposal.Facets)
        {
            int facet = patch.LocalFacet(global);
            int offset = global * 3;
            var corners = new TinPoint[3];
            for (int k = 0; k < 3; k++)
            {
                int vertex = graph.Triangles[offset + k];
                corners[k] = after.BasinPoint(facet, patch.LocalVertex(vertex));
                proposal.WitnessVertices.Add(vertex);
                foreach (int neighbor in Facets(vertex)) probes.Add(neighbor);
            }
            // These are exact facet minima, including chord sag and interior minima.
            if (after.MinimumCompletedRadius(corners) <= sea + tolerance)
            { site.reason = "wet-edited-facet"; return false; }
        }
        int validated = 1;
        foreach (int global in probes)
        {
            int facet = patch.LocalFacet(global);
            if (facet < 0) { site.reason = "incomplete-local-neighborhood"; return false; }
            TinPoint start = before.Centroid(facet);
            var oldPath = before.TraceLakeOutlet(start, null, out var oldEnd, TraceSteps, requireCompletedGrade: true);
            GeodesicTinHydrology.TraceFailure probeFailure = default;
            var newPath = after.TraceLakeOutlet(start, null, out var newEnd, TraceSteps,
                failure: f => probeFailure = f, requireCompletedGrade: true);
            bool fedFloor = Closed(oldEnd) && EndsInPocket(before, oldPath, site.floor);
            bool sameTerminal = (before.Direction(oldPath[oldPath.Length - 1]) -
                after.Direction(newPath[newPath.Length - 1])).sqrMagnitude <= 1e-12f;
            bool movedSink = Closed(newEnd) && (!Closed(oldEnd) || !sameTerminal);
            bool changedOtherBasin = oldEnd == TinTermination.TrueClosedBasin && !fedFloor &&
                (newEnd != TinTermination.TrueClosedBasin || !sameTerminal);
            bool preservedSea = true;
            if (oldEnd == TinTermination.OceanCoast && newEnd == TinTermination.OceanCoast)
            {
                int oldSea = RetainedSea(patch, oldPath[oldPath.Length - 1].Triangle, out _);
                int newSea = RetainedSea(patch, newPath[newPath.Length - 1].Triangle, out _);
                preservedSea = oldSea < 0 || oldSea == newSea;
            }
            if (fedFloor && CoastContact(patch, after, newPath, newEnd) != "primary-ocean" ||
                oldEnd == TinTermination.OceanCoast && newEnd != TinTermination.OceanCoast ||
                movedSink || changedOtherBasin || !preservedSea ||
                newEnd == TinTermination.RoutingFailure && oldEnd != TinTermination.RoutingFailure)
            {
                attempt.nearbyTrace = DescribeTrace(patch, after, newPath, newEnd, probeFailure);
                site.reason = changedOtherBasin ? "neighboring-closed-basin-changed" :
                    preservedSea ? "nearby-trace:" + oldEnd + "-to-" + newEnd : "nearby-sea-attribution-changed";
                return false;
            }
            if (fedFloor || oldEnd == TinTermination.OceanCoast) Retain(newPath);
            validated++;
        }
        site.localProbes = validated;
        return true;

        bool EndsInPocket(GeodesicTinHydrology tin, TinPoint[] path, int vertex) =>
            Corners(patch, path[path.Length - 1].Triangle).Any(v => stage.Labels[v] == stage.Labels[vertex]) &&
            tin.CompletedVisibleRadius(path[path.Length - 1]) < sea - tolerance;

        void Retain(TinPoint[] path)
        {
            foreach (var point in path) proposal.WitnessVertices.UnionWith(Corners(patch, point.Triangle));
        }
    }

    private TraceEvidence DescribeTrace(Patch patch, GeodesicTinHydrology tin, TinPoint[] path,
        TinTermination termination, GeodesicTinHydrology.TraceFailure failure)
    {
        var evidence = new TraceEvidence
        {
            termination = termination.ToString(), samples = path.Length, primaryComponent = authority.PrimaryRetainedComponent,
            contact = CoastContact(patch, tin, path, termination)
        };
        if (failure.Kind != GeodesicTinHydrology.TraceFailureKind.None)
        {
            evidence.failure = failure.Kind.ToString();
            evidence.failureStartFacet = GlobalFacet(failure.Start.Triangle);
            evidence.failureEndFacet = GlobalFacet(failure.End.Triangle);
            evidence.lastAcceptedHydrology = failure.LowestHydrology;
            evidence.lastAcceptedVisible = failure.LowestVisibleHeight;
        }
        if (path.Length == 0) return evidence;
        TinPoint end = path[path.Length - 1];
        evidence.endpointFacet = GlobalFacet(end.Triangle);
        if (evidence.endpointFacet < 0) return evidence;
        int edge = end.Triangle * 3;
        evidence.endpointOnPatchBoundary = (end.A <= 1e-10 && tin.Neighbors[edge] < 0) ||
            (end.B <= 1e-10 && tin.Neighbors[edge + 1] < 0) || (end.C <= 1e-10 && tin.Neighbors[edge + 2] < 0);
        evidence.endpointRelativeSea = tin.CompletedVisibleRadius(end) - sea;
        evidence.retainedBoundary = tin.IsRetainedOceanBoundary(end);
        evidence.primaryRenderWitness = Corners(patch, end.Triangle).Any(v => frozenOcean[v] && survey.PrimaryWater(stage, v));
        evidence.retainedComponent = RetainedSea(patch, end.Triangle, out _);
        evidence.cornerWitnesses = string.Join(";", Corners(patch, end.Triangle).Select(v =>
            $"{v}:{authority.ComponentId[survey.Cells[v]]}:{(authority.OceanMask[survey.Cells[v]] ? 1 : 0)}:{(frozenOcean[v] ? 1 : 0)}:{(survey.PrimaryWater(stage, v) ? 1 : 0)}"));
        return evidence;

        int GlobalFacet(int local) => local >= 0 && local < patch.GlobalFacets.Length ? patch.GlobalFacets[local] : -1;
    }

    private string CoastContact(Patch patch, GeodesicTinHydrology tin, TinPoint[] path, TinTermination termination)
    {
        if (termination != TinTermination.OceanCoast) return null;
        if (path.Length < 2) return "no-descending-segment";
        TinPoint end = path[path.Length - 1];
        if (!tin.IsRetainedOceanBoundary(end)) return "missing-retained-boundary";
        int component = RetainedSea(patch, end.Triangle, out string attribution);
        bool primaryWitness = Corners(patch, end.Triangle).Any(v => frozenOcean[v] && survey.PrimaryWater(stage, v));
        if (primaryWitness && component == authority.PrimaryRetainedComponent) return "primary-ocean";
        if (attribution != null) return attribution;
        if (component != authority.PrimaryRetainedComponent) return "non-primary-retained-sea";
        return "missing-exposed-primary-witness";
    }

    private int RetainedSea(Patch patch, int facet, out string attribution)
    {
        int component = -1;
        foreach (int v in Corners(patch, facet))
        {
            if (!frozenOcean[v]) continue;
            int label = authority.ComponentId[survey.Cells[v]];
            if (label < 0) { attribution = "unmapped-retained-corner"; return -1; }
            if (component >= 0 && component != label) { attribution = "mixed-retained-components"; return -1; }
            component = label;
        }
        attribution = component < 0 ? "no-retained-corner" : null;
        return component;
    }

    private IEnumerable<int> Corners(Patch patch, int facet)
    {
        int offset = patch.GlobalFacets[facet] * 3;
        for (int k = 0; k < 3; k++) yield return graph.Triangles[offset + k];
    }

    private static bool Closed(TinTermination termination) => termination == TinTermination.TrueClosedBasin ||
        termination == TinTermination.TinyNoiseDepression || termination == TinTermination.FlatRequiringRouting;
    private static string ProtectionText(Protection reason) => reason == Protection.None ? null : reason.ToString();
    private bool CanEdit(int v, int component) => (directProtection[v] | adjacentProtection[v]) == Protection.None && !reserved.Contains(v) &&
        (stage.Labels[v] == component || stage.Labels[v] == GeodesicCoastalTerrainAudit.Dry) &&
        !Neighbors(v).Any(n => stage.Labels[n] >= 0 && stage.Labels[n] != component);
    private Protection EditProtection(int v, int component)
    {
        Protection reason = directProtection[v] | adjacentProtection[v];
        if (reserved.Contains(v)) reason |= Protection.PriorCorrectionWitness;
        if (stage.Labels[v] != component && stage.Labels[v] != GeodesicCoastalTerrainAudit.Dry)
            reason |= Protection.NonTargetWetTerrain;
        if (Neighbors(v).Any(n => stage.Labels[n] >= 0 && stage.Labels[n] != component))
            reason |= Protection.NeighboringPocket;
        return reason;
    }
    private float Cosine(int a, int b) => 1f - .5f * (graph.CellDirections[a] - graph.CellDirections[b]).sqrMagnitude;
    private float Head(float height, int a, int b) => (height + 4f * tolerance) / Cosine(a, b);
    private float DryFloor(int vertex) => (sea + 4f * tolerance) / Neighbors(vertex).Min(n => Cosine(vertex, n));
    private float MeanEdgeScale => radius * Mathf.Sqrt(4f * Mathf.PI / graph.CellCount);

    private IEnumerable<int> Neighbors(int vertex)
    {
        int start = vertex * 6;
        for (int i = 0; i < graph.NeighborCounts[vertex]; i++) yield return graph.Neighbors6[start + i];
    }

    private IEnumerable<int> Facets(int vertex)
    {
        for (int i = facetStarts[vertex]; i < facetStarts[vertex + 1]; i++) yield return incidents[i];
    }

    private Dictionary<int, int> Neighborhood(IEnumerable<int> sources, int edges)
    {
        var distances = sources.Distinct().ToDictionary(v => v, _ => 0);
        var pending = new Queue<int>(distances.Keys);
        while (pending.Count > 0)
        {
            int v = pending.Dequeue();
            if (distances[v] >= edges) continue;
            foreach (int next in Neighbors(v))
            {
                if (!distances.TryAdd(next, distances[v] + 1)) continue;
                if (distances.Count > MaximumLocalVertices) return null;
                pending.Enqueue(next);
            }
        }
        return distances;
    }

    private sealed class Patch
    {
        private readonly GeodesicCoastalCorrection owner;
        private readonly int[] vertices, indices;
        private readonly Dictionary<int, int> vertexMap, facetMap;
        private readonly Vector3[] directions;
        private readonly bool[] ocean;
        internal readonly int[] GlobalFacets;

        internal Patch(GeodesicCoastalCorrection owner, IEnumerable<int> local)
        {
            this.owner = owner;
            GlobalFacets = local.SelectMany(owner.Facets).Distinct().OrderBy(id => id).ToArray();
            facetMap = GlobalFacets.Select((global, id) => (global, id)).ToDictionary(p => p.global, p => p.id);
            int[] corners = new int[GlobalFacets.Length * 3];
            for (int i = 0; i < GlobalFacets.Length; i++)
                Array.Copy(owner.graph.Triangles, GlobalFacets[i] * 3, corners, i * 3, 3);
            vertices = corners.Distinct().OrderBy(v => v).ToArray();
            vertexMap = vertices.Select((global, id) => (global, id)).ToDictionary(p => p.global, p => p.id);
            indices = Array.ConvertAll(corners, v => vertexMap[v]);
            directions = Array.ConvertAll(vertices, v => owner.graph.CellDirections[v]);
            ocean = Array.ConvertAll(vertices, v => owner.frozenOcean[v]);
        }

        internal int LocalVertex(int global) => vertexMap[global];
        internal int LocalFacet(int global) => facetMap.TryGetValue(global, out int id) ? id : -1;
        internal int IncidentFacet(int vertex) => facetMap[owner.Facets(vertex).First()];

        internal GeodesicTinHydrology Build(Dictionary<int, Vector3> edits)
        {
            var positions = Array.ConvertAll(vertices, v => edits != null && edits.TryGetValue(v, out var p) ? p : owner.surface[v]);
            var heights = GeodesicCoastalAudit.Radii(positions);
            return new GeodesicTinHydrology(directions, indices, heights, heights, ocean, owner.sea,
                owner.radius, owner.epsilon, onSphere: true, allowBoundaryOutflow: false, completedSurface: positions);
        }
    }
}
