using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using S = GeodesicSnapshotIO;

// Optional read-only companion to the coastal campaign. All paths use planet-local coordinates.
internal sealed class NativeHydrologyCapture
{
    [Serializable]
    private sealed class Capture
    {
        public int seed, subdivision, logicalLakes, visibleLakes, sedimentBeds;
        public float sea;
        public double extractionMultiplier, visibleBumpTolerance;
        public double directOceanRunoff, lakeOceanRunoff, closedRunoff, unresolvedRunoff;
        public int confluences, unexpectedBroken, unexpectedInland, rawMaterialUphill;
        public string corridorFailure, delivery, outletSummary;
        public string tinAuthority, lakeAuthority, deliveryAuthority, surfaceAuthority, mouthAuthority;
        public Minima[] minima;
        public Route[] routes;
    }

    [Serializable]
    private sealed class Minima
    {
        public string stage;
        public int sampled, interpolated = -1;
    }

    [Serializable]
    private sealed class Reach
    {
        public Vector3[] points;
        public double length;
    }

    [Serializable]
    private sealed class Route
    {
        public string id, state, reason, next, geometricNext, terminal, destination;
        public int oceanComponent = -1, sourceFacet = -1;
        public double peakRunoff, gap = -1, preFitRise = -1, postFitRise = -1;
        public bool fitted, hasWaterShell;
        public float wetMargin;
        public Vector3 end, expected, sourceDirection;
        public Reach[] reaches;
    }

    private readonly PlanetGenerator planet;
    private readonly Dictionary<string, (double Rise, GeodesicRiverTerrain Terrain)> mouthFits = new();

    internal NativeHydrologyCapture(PlanetGenerator planet)
    {
        this.planet = planet;
        // The preview creates its river component during generation.
        planet.ObserveAuditMouthFit = ObserveMouthFit;
    }

    private void ObserveMouthFit(string route, Vector3[] before, Vector3[] after, GeodesicRiverTerrain terrain)
    {
        if (ReferenceEquals(before, after)) return;
        // The grade audit normalizes its input positions before sampling the completed facets.
        mouthFits.Add(route, (Rise(before, terrain, planet.BasePlanetRadius), terrain));
    }

    private static double Rise(Vector3[] points, GeodesicRiverTerrain terrain, double radius)
    {
        var grades = new GeodesicRiverVisibleGradeAudit();
        grades.ObserveEmittedPath(0, points.ToList(), 0, points.Length, true, 0, terrain, radius);
        return grades.Samples.Select(s => s.VisibleDeltaH).DefaultIfEmpty().Max();
    }

    internal void Write(string path, GeodesicCoastalAuditResult result)
    {
        var rivers = planet.GetComponent<GeodesicRiverSystem>();
        var tin = rivers?.TinDrainage;
        var audit = rivers?.OutletAudit;
        if (tin == null || audit == null || result.globalTerrain == null)
            throw new InvalidOperationException("Native hydrology capture requires a terrain campaign with TIN and outlet evidence.");
        var geometry = IcosphereRenderGeometryCache.GetOrBuild(result.renderSubdivision);
        var graph = GeodesicHydrologyTopology.Build(geometry);
        var mapping = planet.GeodesicCurrentRenderMapping;
        var capture = new Capture
        {
            seed = result.seed, subdivision = result.renderSubdivision, sea = result.sea,
            logicalLakes = rivers.TinLakeRouting?.Lakes.Count ?? 0,
            visibleLakes = rivers.TinLakeGeometry?.Bodies.Count ?? 0, sedimentBeds = rivers.AuditSedimentLakeCount,
            extractionMultiplier = rivers.riverFlowThreshold, visibleBumpTolerance = tin.VisibleBumpTolerance,
            confluences = tin.Diagnostics.Confluences,
            unexpectedBroken = tin.Diagnostics.UnexpectedBrokenNetworks,
            unexpectedInland = tin.Diagnostics.UnexpectedInlandBreaks,
            rawMaterialUphill = tin.Diagnostics.VisibleMaterialUphillSegments,
            directOceanRunoff = rivers.DrainageDelivery?.DirectOcean ?? 0,
            lakeOceanRunoff = rivers.DrainageDelivery?.ViaLakesOcean ?? 0,
            closedRunoff = rivers.DrainageDelivery?.InlandClosed ?? 0,
            unresolvedRunoff = rivers.DrainageDelivery?.Unresolved ?? 0,
            corridorFailure = rivers.SedimentCorridors?.Failure, delivery = rivers.DrainageDelivery?.Connectivity(tin.Diagnostics.UnexpectedBrokenNetworks),
            outletSummary = audit.Summary,
            tinAuthority = HashTin(tin),
            lakeAuthority = rivers.TinLakeRouting != null ? Hash(writer =>
            {
                rivers.TinLakeBasins.WriteSnapshot(writer);
                rivers.TinLakeGeometry.WriteSnapshot(writer);
                rivers.TinLakeRouting.WriteSnapshot(writer);
            }) : null,
            deliveryAuthority = rivers.SedimentCorridors != null && rivers.DrainageDelivery != null
                ? Hash(rivers.SedimentCorridors.CaptureSnapshot(rivers.DrainageDelivery, 0)) : null,
            surfaceAuthority = Hash(writer =>
            {
                planet.RiverShoreline?.WriteGeometryIdentity(writer);
                foreach (var mesh in new[] { planet.GetComponent<MeshFilter>()?.sharedMesh, planet.GetComponent<MeshCollider>()?.sharedMesh })
                {
                    if (mesh == null) continue;
                    S.Write(writer, mesh.vertices, S.Vector);
                    S.Ints(writer, mesh.triangles);
                }
            }),
            mouthAuthority = Hash(writer => S.Write(writer, rivers.Mouths, (w, mouth) =>
            {
                w.Write(mouth.UpstreamCell); w.Write(mouth.OceanCell); w.Write(mouth.DrainageArea);
                w.Write(mouth.AccumulatedRunoff); w.Write(mouth.Strength); S.Vector(w, mouth.LocalCoastPosition);
            })),
            minima = new[]
            {
                Measure("raw-noise", planet.SampleGlobalAuditRenderRadii(geometry, mapping, false)),
                Measure("after-bathymetry", planet.SampleGlobalAuditRenderRadii(geometry, mapping, true)),
                Measure("production-routing", tin.HydrologyHeight)
            },
            routes = audit.EmittedRoutes.Union(audit.Links.Keys).OrderBy(id => id, StringComparer.Ordinal).Select(RouteFor).ToArray()
        };
        CoastalAuditCampaign.WriteJson(path, capture);

        Minima Measure(string stage, float[] heights)
        {
            var counts = new Minima { stage = stage, sampled = StrictMinima(heights) };
            if (result.renderSubdivision != result.simulationSubdivision + 1) return counts;
            int coarseCount = IcosphereRenderGeometryCache.GetOrBuild(result.simulationSubdivision).VertexCount;
            var interpolated = (float[])heights.Clone();
            for (int vertex = coarseCount; vertex < graph.CellCount; vertex++)
            {
                int endpoints = 0;
                float sum = 0;
                for (int slot = 0; slot < graph.NeighborCounts[vertex]; slot++)
                {
                    int neighbor = graph.Neighbors6[vertex * 6 + slot];
                    if (neighbor >= coarseCount) continue;
                    sum += heights[neighbor];
                    endpoints++;
                }
                if (endpoints != 2) throw new InvalidOperationException("Expected two coarse midpoint endpoints.");
                interpolated[vertex] = sum * .5f;
            }
            counts.interpolated = StrictMinima(interpolated);
            return counts;
        }

        int StrictMinima(float[] heights)
        {
            int count = 0;
            for (int vertex = 0; vertex < graph.CellCount; vertex++)
            {
                float height = heights[vertex];
                if (height <= result.sea) continue;
                int slot = 0;
                for (; slot < graph.NeighborCounts[vertex]; slot++)
                    if (heights[graph.Neighbors6[vertex * 6 + slot]] <= height) break;
                if (slot == graph.NeighborCounts[vertex]) count++;
            }
            return count;
        }

        Route RouteFor(string id)
        {
            var row = new Route { id = id, reaches = audit.Centerlines(id).Select(DescribeReach).ToArray() };
            if (id.StartsWith("network:", StringComparison.Ordinal))
            {
                var network = tin.Networks[int.Parse(id.Substring(8))];
                row.sourceFacet = network.SourceTriangle;
                row.sourceDirection = tin.Direction(tin.Centroid(network.SourceTriangle));
                row.peakRunoff = network.Samples.Select(p => tin.AccumulatedRunoff[p.Triangle]).DefaultIfEmpty().Max();
            }
            if (!audit.Results.TryGetValue(id, out var contact)) return row;
            var link = audit.Links[id];
            row.state = contact.State.ToString(); row.reason = contact.Reason; row.next = link.Next;
            row.geometricNext = audit.GeometricNext(id);
            row.terminal = link.End?.TerminalId; row.destination = link.End?.Destination.ToString();
            row.oceanComponent = link.End?.OceanComponent ?? -1;
            row.end = contact.End.GetValueOrDefault(); row.expected = contact.Expected.GetValueOrDefault();
            if (float.IsFinite(contact.Distance)) row.gap = contact.Distance;
            if (link.Next != null || row.oceanComponent < 0 || !contact.End.HasValue) return row;
            Vector3 direction = row.end.normalized;
            if (planet.RiverShoreline != null && planet.RiverShoreline.TryWaterRadius(direction, row.oceanComponent, out float water))
            {
                row.hasWaterShell = true;
                row.wetMargin = water - rivers.OutletRenderRadius(direction);
            }
            if (mouthFits.TryGetValue(id, out var fit) && row.reaches.Length == 1)
            {
                row.fitted = true;
                row.preFitRise = fit.Rise;
                row.postFitRise = Rise(row.reaches[0].points, fit.Terrain, result.radius);
            }
            return row;
        }

        Reach DescribeReach(Vector3[] points)
        {
            double length = 0;
            for (int i = 1; i < points.Length; i++)
                length += GeodesicRiverVisibleGradeAudit.SurfaceDistance(points[i - 1], points[i], result.radius);
            return new Reach { points = points, length = length };
        }
    }

    private static string Hash(Action<System.IO.BinaryWriter> write) =>
        BitConverter.ToString(PlanetGenerationCache.HashBinaryKey(write)).Replace("-", "");

    private static string HashTin(GeodesicTinHydrology tin)
    {
        bool replay = tin.ParcelDestinations == null;
        try
        {
            tin.EnsureParcelDestinations();
            return Hash(writer =>
            {
                S.Floats(writer, tin.HydrologyHeight);
                S.Ints(writer, tin.TriangleReceiver);
                S.Doubles(writer, tin.AccumulatedRunoff);
                S.Write(writer, tin.ParcelDestinations, (w, end) => { S.Point(w, end.Point); w.Write((byte)end.Termination); });
            });
        }
        finally { if (replay) tin.ReleaseParcelDestinations(); }
    }
}
