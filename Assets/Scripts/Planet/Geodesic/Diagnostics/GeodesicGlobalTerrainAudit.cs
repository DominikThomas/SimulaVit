#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>Observes the generated terrain and the production routing field in the campaign preview.</summary>
internal static class GeodesicGlobalTerrainAudit
{
    internal const int Version = 1;
    private const double SmallDiameterFraction = .02;
    private const int CoastalEdges = 4;
    private const int ProfileSteps = 16;

    [Serializable]
    internal sealed class Result
    {
        public int version = Version, terrainSeed, bathymetrySeed, sharedSampleCount;
        public PlanetTerrainSettings terrain;
        public bool displacement, bathymetry, drainageAvailable;
        public float inlandUplift, bathymetryStrength, seaRadius;
        public string seaLevelMode, hydrologyMode;
        public double filterStrength, riverAreaThreshold, networkLength, drainageDensity;
        public int shortNetworks, unjoinedNetworks, routingFailureTriangles, unmatchedNetworkJunctions;
        public Surface[] surfaces;
        public Distribution simulationMinusRenderAtSharedDirections;
        public Sea[] retainedInlandSeas;
        public Network[] networks;
    }

    [Serializable]
    internal sealed class Surface
    {
        public string stage, hash, oceanMaskHash;
        public int subdivision, sampleCount, landSamples;
        public double landArea, meanEdge, epsilon;
        public Distribution elevation, slope, roughness, curvature;
        public Basin[] basins;
    }

    [Serializable]
    internal sealed class Basin
    {
        public int floor, parent, primaryEdges = -1, coastalRegionFloor = -1, terminalCount, networkTerminalCount;
        public Vector3 direction;
        public string category, firstObservedAtFloor, seaBand;
        public bool hasSpill, hasRim, hasPrimaryDistance, hasTerminalEvidence, numericalShelf, visibleLake, oceanMaskDisagreement;
        public double floorRelativeSea, spillRelativeSea, depth, area, volume, rimRelief, primaryDistance, catchment, runoff, localChordSag;
    }

    [Serializable]
    internal sealed class Sea
    {
        public int component, cells;
        public double area, planetAreaFraction;
    }

    [Serializable]
    internal sealed class Network
    {
        public int id, sourceFacet, junctionNetwork, outletStrahlerOrder;
        public string termination;
        public double length;
        public ProfilePoint[] profile;
    }

    [Serializable]
    internal struct ProfilePoint
    {
        public int facet, strahlerOrder;
        public double distance, routingElevation, visibleElevation, slope, contributingArea, accumulatedRunoff;
    }

    [Serializable]
    internal struct Distribution
    {
        public double minimum, maximum, mean, standardDeviation, weight;
        [NonSerialized] private double squaredDeviation;

        public void Add(double value, double area)
        {
            if (area <= 0d) return;
            minimum = weight == 0d ? value : Math.Min(minimum, value);
            maximum = weight == 0d ? value : Math.Max(maximum, value);
            weight += area;
            double delta = value - mean;
            mean += delta * area / weight;
            squaredDeviation += area * delta * (value - mean);
        }

        public void Complete()
        {
            if (weight > 0d) standardDeviation = Math.Sqrt(Math.Max(0d, squaredDeviation / weight));
        }
    }

    internal static Result Run(PlanetGenerator planet, IcosphereRenderGeometry geometry, IcosphereDirectionMapping mapping, GeodesicCoastalTerrainAudit survey,
        GeodesicRiverSystem rivers, GeodesicCoastalAuditResult.Endpoint[] terminals, float[] displaced, float[] infilled,
        float[] corrected, float[] carved, float[] corridors, GeodesicCoastalTerrainAudit.Stage finalCoastal, Func<int, bool> renderOcean)
    {
        var result = new Result
        {
            terrain = planet.GetGeodesicTerrainSettings(), terrainSeed = planet.DerivedTerrainSeed,
            bathymetrySeed = planet.DerivedBathymetrySeed, displacement = planet.enableGeodesicTerrainDisplacement,
            bathymetry = planet.enableGeodesicBathymetry, bathymetryStrength = planet.geodesicBathymetryStrength,
            inlandUplift = planet.inlandElevationMagnitude, seaRadius = survey.Sea,
            seaLevelMode = planet.geodesicSeaLevelControlMode.ToString(), hydrologyMode = planet.hydrologyTerrainMode.ToString(),
            filterStrength = rivers?.TinDiagnostics?.FilterStrength ?? 0d,
            drainageAvailable = rivers?.CoastalAuditDrainage != null
        };
        var stages = new List<Surface>();
        var render = survey.Graph;
        var simulation = planet.GeodesicTopology;
        var authority = planet.OceanConnectivity;
        var retained = Enumerable.Range(0, render.CellCount).Select(renderOcean).ToArray();
        var simRadii = new float[simulation.CellCount];
        var simRaw = new float[simulation.CellCount];
        for (int cell = 0; cell < simRadii.Length; cell++)
        {
            simRadii[cell] = planet.GetGeodesicCellSeafloorRadius(cell);
            simRaw[cell] = planet.GetGeodesicCellRawTerrainRadius(cell);
        }
        result.retainedInlandSeas = authority.Components.Select((sea, component) => new { sea, component })
            .Where(item => item.sea.Retained && item.component != authority.PrimaryRetainedComponent)
            .Select(item => new Sea { component = item.component, cells = item.sea.CellCount, area = item.sea.SurfaceArea,
                planetAreaFraction = item.sea.PlanetAreaFraction }).ToArray();

        float[] sediment = finalCoastal.Heights;
        var firstAtFloor = new Dictionary<int, string>();
        var raw = planet.SampleGlobalAuditRenderRadii(geometry, mapping, bathymetry: false);
        var bath = planet.SampleGlobalAuditRenderRadii(geometry, mapping, bathymetry: true);
        float[] previous = null;
        AddRenderStage("raw-noise", raw);
        AddRenderStage("after-bathymetry", bath);
        AddRenderStage("displaced", displaced);
        AddRenderStage("after-infill", infilled);
        AddRenderStage("after-coastal-correction", corrected);
        AddRenderStage("after-carving", carved);
        AddRenderStage("after-corridors", corridors);
        AddRenderStage("after-sediment", sediment);
        stages.Add(Measure("simulation-raw-cell-terrain", simulation, simRaw, authority.OceanMask));
        stages.Add(Measure("simulation-cell-surface", simulation, simRadii, authority.OceanMask));
        CompareSharedSamples();

        var productionTin = rivers?.TinDrainage;
        if (productionTin != null)
        {
            var routing = Measure("production-routing", render, productionTin.HydrologyHeight, retained, productionTin, rivers.TinLakeBasins);
            stages.Add(routing);
            AttachTerminalEvidence(routing.basins, terminals, rivers.TinLakeGeometry);
            result.riverAreaThreshold = rivers.ResolvedDrainageAreaThreshold;
            result.routingFailureTriangles = productionTin.RoutingFailureTriangles.Count;
            result.networks = DescribeNetworks(productionTin, survey, out result.unmatchedNetworkJunctions);
            result.shortNetworks = result.networks.Count(network => network.length <= 2d * routing.meanEdge);
            var joined = new HashSet<int>(result.networks.Where(network => network.junctionNetwork >= 0)
                .Select(network => network.junctionNetwork));
            result.unjoinedNetworks = result.networks.Count(network => network.junctionNetwork < 0 && !joined.Contains(network.id));
            result.networkLength = result.networks.Sum(network => network.length);
            if (routing.landArea > 0d) result.drainageDensity = result.networkLength / routing.landArea;
        }
        else result.networks = Array.Empty<Network>();
        result.surfaces = stages.ToArray();
        return result;

        void AddRenderStage(string name, float[] radii)
        {
            Surface stage;
            if (previous != null && previous.SequenceEqual(radii))
            {
                var old = stages[stages.Count - 1];
                stage = new Surface
                {
                    stage = name, hash = old.hash, oceanMaskHash = old.oceanMaskHash, subdivision = old.subdivision,
                    sampleCount = old.sampleCount, landSamples = old.landSamples, landArea = old.landArea, meanEdge = old.meanEdge,
                    epsilon = old.epsilon, elevation = old.elevation, slope = old.slope, roughness = old.roughness,
                    curvature = old.curvature, basins = old.basins
                };
            }
            else stage = Measure(name, render, radii, retained);
            stages.Add(stage);
            previous = radii;
        }

        Surface Measure(string name, IGeodesicHydrologyTopology graph, float[] heights, bool[] ocean,
            GeodesicTinHydrology tin = null, GeodesicTinBasins hierarchy = null)
        {
            bool isRender = ReferenceEquals(graph, render);
            if (tin == null)
            {
                var positions = new Vector3[graph.CellCount];
                for (int v = 0; v < positions.Length; v++)
                    positions[v] = graph.CellDirections[v] * heights[v];
                tin = new GeodesicTinHydrology(graph.CellDirections, graph.Triangles, heights, heights, ocean,
                    survey.Sea, survey.Radius, GeodesicRiverSystem.RoutingEpsilon(survey.Radius, rivers != null ? rivers.uphillTolerance : 0f),
                    subdivisionLevel: graph.SubdivisionLevel, completedSurface: positions);
            }
            hierarchy ??= GeodesicTinBasins.Build(tin, 0d, 0d);
            var stage = DescribeSurface(name, graph, heights, ocean, tin, survey.Radius, survey.Sea);
            stage.basins = hierarchy.Basins.Select(basin =>
            {
                var row = DescribeBasin(basin, tin, survey, isRender, finalCoastal);
                if (isRender && name != "production-routing")
                {
                    if (!firstAtFloor.TryGetValue(row.floor, out var first))
                        firstAtFloor.Add(row.floor, first = name);
                    row.firstObservedAtFloor = first;
                }
                return row;
            }).ToArray();
            return stage;
        }

        void CompareSharedSamples()
        {
            // Pair only coincident directions. A nearest render sample several metres away is
            // a sampling comparison at a different location and would bias the residual.
            var seen = new bool[simulation.CellCount];
            for (int v = 0; v < render.CellCount; v++)
            {
                int cell = survey.Cells[v];
                if (seen[cell] || authority.OceanMask[cell] || retained[v] ||
                    (simulation.CellDirections[cell] - render.CellDirections[v]).sqrMagnitude > 1e-12f) continue;
                seen[cell] = true;
                result.sharedSampleCount++;
                result.simulationMinusRenderAtSharedDirections.Add(simRadii[cell] - sediment[v],
                    simulation.UnitCellAreas[cell] * (double)survey.Radius * survey.Radius);
            }
            result.simulationMinusRenderAtSharedDirections.Complete();
        }
    }

    private static Surface DescribeSurface(string name, IGeodesicHydrologyTopology graph, float[] heights,
        bool[] ocean, GeodesicTinHydrology tin, double radius, double sea)
    {
        var result = new Surface
        {
            stage = name, subdivision = graph.SubdivisionLevel, sampleCount = heights.Length, epsilon = tin.Epsilon,
            hash = GeodesicGenerationFingerprint.Heights(heights), oceanMaskHash = GeodesicGenerationFingerprint.Mask(ocean)
        };
        int edgeCount = 0;
        for (int v = 0; v < heights.Length; v++)
        {
            // Flagged ocean vertices exposed above sea still contribute to the land statistics.
            if (ocean[v] && heights[v] <= sea) continue;
            double area = graph.UnitCellAreas[v] * radius * radius;
            result.landSamples++;
            result.landArea += area;
            result.elevation.Add(heights[v] - sea, area);
            double sumSquared = 0d, curvature = 0d;
            int neighbors = 0;
            for (int slot = 0; slot < graph.NeighborCounts[v]; slot++)
            {
                int next = graph.Neighbors6[v * 6 + slot];
                if (ocean[next] && heights[next] <= sea) continue;
                double length = graph.NeighborAngularDistance(v, slot) * radius;
                if (length <= 0d) continue;
                double delta = heights[next] - heights[v];
                sumSquared += delta * delta;
                curvature += delta / (length * length);
                neighbors++;
                if (next <= v) continue;
                result.meanEdge += length;
                edgeCount++;
            }
            if (neighbors == 0) continue;
            result.roughness.Add(Math.Sqrt(sumSquared / neighbors), area);
            result.curvature.Add(curvature / neighbors, area);
        }
        if (edgeCount > 0) result.meanEdge /= edgeCount;
        for (int t = 0; t < tin.TriangleCount; t++)
            if (tin.BasinFaceValid(t) && !tin.BasinFacetIntersectsOcean(t))
                result.slope.Add(tin.DownhillGradient(t).magnitude / radius, tin.LocalArea[t]);
        result.elevation.Complete();
        result.slope.Complete();
        result.roughness.Complete();
        result.curvature.Complete();
        return result;
    }

    private static Basin DescribeBasin(TinBasinDescriptor basin, GeodesicTinHydrology tin, GeodesicCoastalTerrainAudit survey,
        bool render, GeodesicCoastalTerrainAudit.Stage final)
    {
        var row = new Basin
        {
            floor = basin.Id, parent = basin.ParentBasinId, direction = tin.Direction(basin.Floor),
            floorRelativeSea = basin.FloorElevation - survey.Sea, hasSpill = basin.HasEscape,
            numericalShelf = basin.NumericalShelf
        };
        row.seaBand = row.floorRelativeSea < -survey.Tolerance ? "below" :
            row.floorRelativeSea > survey.Tolerance ? "above" : "near";
        if (render)
        {
            int region = final.Labels[basin.Id];
            if (region >= 0) row.coastalRegionFloor = final.Regions[region].Floor;
            int hops = survey.PrimaryHops[basin.Id];
            if (hops != int.MaxValue) row.primaryEdges = hops;
            float distance = survey.PrimaryDistance[basin.Id];
            row.hasPrimaryDistance = float.IsFinite(distance);
            if (row.hasPrimaryDistance) row.primaryDistance = distance;
            bool retained = tin.BasinVertexRetained(basin.Id);
            row.oceanMaskDisagreement = (region == GeodesicCoastalTerrainAudit.Connected && !retained) ||
                (retained && (final.Heights[basin.Id] > survey.Sea + survey.Tolerance ||
                    (final.Seeds > 0 && region >= 0)));
        }

        if (!basin.HasEscape)
        {
            row.category = "ClosedRoot";
            row.area = basin.Area;
            return row;
        }
        row.spillRelativeSea = basin.SpillElevation - survey.Sea;
        row.depth = basin.MaximumDepth;
        for (int corner = 0; corner < 3; corner++)
        {
            var point = tin.BasinPoint(basin.Floor.Triangle, tin.BasinVertex(basin.Floor.Triangle, corner));
            double halfArc = .5d * survey.ArcDistance(row.direction, tin.Direction(point));
            row.localChordSag = Math.Max(row.localChordSag, survey.Radius * (1d - Math.Cos(halfArc / survey.Radius)));
        }
        double rim = basin.SpillElevation;
        foreach (int facet in basin.MemberTriangles)
        {
            if (tin.BasinFacetIntersectsOcean(facet)) continue;
            var polygon = GeodesicTinLakeGeometry.ClipTriangle(tin, facet, basin.SpillElevation);
            if (polygon.Length == 0) continue;
            for (int k = 0; k < 3; k++)
                rim = Math.Max(rim, tin.HydrologyHeight[tin.BasinVertex(facet, k)]);
            for (int k = 1; k < polygon.Length - 1; k++)
            {
                TinPoint a = polygon[0], b = polygon[k], c = polygon[k + 1];
                double fraction = Math.Abs((b.A - a.A) * (c.B - a.B) - (b.B - a.B) * (c.A - a.A));
                double area = fraction * tin.LocalArea[facet];
                row.area += area;
                row.volume += area * Math.Max(0d, basin.SpillElevation - (tin.Height(a) + tin.Height(b) + tin.Height(c)) / 3d);
            }
        }
        row.hasRim = row.area > 0d;
        row.rimRelief = rim - basin.SpillElevation;
        double diameter = 2d * Math.Sqrt(row.area / Math.PI);
        if (diameter > SmallDiameterFraction * survey.Radius) row.category = "SubstantialBasinCandidate";
        else if (basin.NumericalShelf || row.depth <= Math.Max(tin.Epsilon, row.localChordSag))
            row.category = "NumericalOrFacetScaleCandidate";
        else if (row.primaryEdges < 0) row.category = "SmallUnknownCoastDistance";
        else row.category = row.primaryEdges <= CoastalEdges ? "SmallCoastalDepression" : "SmallInlandDepression";
        return row;
    }

    private static void AttachTerminalEvidence(Basin[] basins, GeodesicCoastalAuditResult.Endpoint[] terminals,
        GeodesicTinLakeGeometry lakes)
    {
        var byFloor = basins.ToDictionary(basin => basin.floor);
        if (lakes != null)
            foreach (var lake in lakes.Bodies)
                if (byFloor.TryGetValue(lake.BasinId, out var row))
                    row.visibleLake = true;
        foreach (var terminal in terminals)
        {
            if (terminal.kind == nameof(TinTermination.OceanCoast) || !byFloor.TryGetValue(terminal.firstBasin, out var row)) continue;
            row.hasTerminalEvidence = true;
            row.catchment += terminal.catchment;
            row.runoff += terminal.runoff;
            row.terminalCount++;
            if (terminal.inNetwork) row.networkTerminalCount++;
        }
    }

    private static Network[] DescribeNetworks(GeodesicTinHydrology tin, GeodesicCoastalTerrainAudit survey, out int unmatched)
    {
        var rows = new Network[tin.Networks.Count];
        var inbound = new Dictionary<int, List<int>>[rows.Length];
        unmatched = 0;
        // Extraction registers trunks before the tributaries that join them. Join endpoints
        // are copied from the exact receiving samples, including the facet and barycentrics.
        for (int id = rows.Length - 1; id >= 0; id--)
        {
            var source = tin.Networks[id];
            var samples = source.Samples ?? Array.Empty<TinPoint>();
            var orders = new int[samples.Length];
            int order = 1;
            for (int sample = 0; sample < orders.Length; sample++)
            {
                if (inbound[id] != null && inbound[id].TryGetValue(sample, out var upstream))
                {
                    int maximum = Math.Max(order, upstream.Max());
                    int equal = (order == maximum ? 1 : 0) + upstream.Count(value => value == maximum);
                    order = maximum + (equal >= 2 ? 1 : 0);
                }
                orders[sample] = order;
            }
            rows[id] = DescribeNetwork(tin, source, samples, orders, id, survey);
            int trunk = source.JunctionNetwork;
            if (trunk < 0) continue;
            if (trunk >= id || samples.Length == 0 || tin.Networks[trunk].Samples == null)
            {
                unmatched++;
                continue;
            }
            TinPoint end = samples[samples.Length - 1];
            int junction = Array.FindIndex(tin.Networks[trunk].Samples, point =>
                point.Triangle == end.Triangle && point.A == end.A && point.B == end.B && point.C == end.C);
            if (junction < 0) { unmatched++; continue; }
            // A transfer across an edge can record the same physical confluence in two facets.
            Vector3 junctionDirection = tin.Direction(end);
            while (junction > 0 && (tin.Direction(tin.Networks[trunk].Samples[junction - 1]) - junctionDirection).sqrMagnitude <= 1e-14f)
                junction--;
            var junctions = inbound[trunk] ??= new Dictionary<int, List<int>>();
            if (!junctions.TryGetValue(junction, out var tributaries))
                junctions.Add(junction, tributaries = new List<int>());
            tributaries.Add(order);
        }
        return rows;
    }

    private static Network DescribeNetwork(GeodesicTinHydrology tin, TinRiverNetwork network, TinPoint[] samples,
        int[] orders, int id, GeodesicCoastalTerrainAudit survey)
    {
        var distances = new double[samples.Length];
        for (int i = 1; i < samples.Length; i++)
            distances[i] = distances[i - 1] + survey.ArcDistance(tin.Direction(samples[i - 1]), tin.Direction(samples[i]));
        double length = distances.Length > 0 ? distances[distances.Length - 1] : 0d;
        var result = new Network
        {
            id = id, junctionNetwork = network.JunctionNetwork, sourceFacet = network.SourceTriangle,
            termination = network.Termination.ToString(), length = length,
            outletStrahlerOrder = orders.Length == 0 ? 0 : orders[orders.Length - 1]
        };
        var profile = new List<ProfilePoint>();
        int nextSample = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            if (i != samples.Length - 1 && distances[i] < nextSample * length / ProfileSteps) continue;
            TinPoint point = samples[i];
            profile.Add(new ProfilePoint
            {
                facet = point.Triangle, strahlerOrder = orders[i], distance = distances[i], routingElevation = tin.Height(point) - survey.Sea,
                visibleElevation = tin.CompletedVisibleRadius(point) - survey.Sea,
                slope = tin.DownhillGradient(point.Triangle).magnitude / survey.Radius, contributingArea = tin.DrainageArea[point.Triangle],
                accumulatedRunoff = tin.AccumulatedRunoff[point.Triangle]
            });
            if (length > 0d) nextSample = (int)Math.Floor(ProfileSteps * distances[i] / length) + 1;
            else break;
        }
        result.profile = profile.ToArray();
        return result;
    }
}
#endif
