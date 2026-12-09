using System;
using System.Globalization;
using System.Linq;
using UnityEngine;

public partial class PlanetGenerator
{
    internal GeodesicCoastalCorrectionSettings CoastalCorrection { get; set; }
    internal GeodesicCoastalCorrection.Result CoastalCorrectionResult { get; private set; }
    internal bool[] ConditionedOceanMask => CoastalCorrectionResult?.Ocean ?? GeodesicInfillOceanMask;
    private GeodesicRiverTerrain coastalCorrectedSurface;
    private bool[] coastalAdjustedFacets;

    private void ClearCoastalCorrection()
    {
        CoastalCorrectionResult = null;
        coastalCorrectedSurface = null;
        coastalAdjustedFacets = null;
    }

    private void CorrectCoastalDepressions(IcosphereRenderGeometry geometry, IcosphereDirectionMapping mapping,
        IcosphereRenderGeometry ocean, float[] before)
    {
        var rivers = GetComponent<GeodesicRiverSystem>();
        if (!enableOcean || OceanConnectivity.PrimaryRetainedComponent < 0 ||
            hydrologyTerrainMode != HydrologyTerrainMode.Visible || (rivers != null && rivers.tinFilterStrength != 0f))
        {
            CoastalCorrectionResult = new GeodesicCoastalCorrection.Result
            {
                Unavailable = !enableOcean || OceanConnectivity.PrimaryRetainedComponent < 0
                    ? "no-primary-ocean" : "requires-visible-unfiltered-tin"
            };
            LogCoastalCorrection();
            return;
        }
        var graph = GeodesicHydrologyTopology.Build(geometry);
        var positions = mesh.vertices;
        var retained = GeodesicInfillOceanMask ?? MapGeodesicRenderOcean(graph, positions, mapping);
        double epsilon = GeodesicRiverSystem.RoutingEpsilon(BasePlanetRadius, rivers != null ? rivers.uphillTolerance : .000002f);
        var result = GeodesicCoastalCorrection.Plan(this, graph, mapping, ocean, positions, retained, before, epsilon);
        if (result.Changes.Count > 0)
        {
            mesh.vertices = positions;
            float min = GetGeodesicMinimumTerrainOffset(), max = GetGeodesicMaximumTerrainOffset();
            foreach (var edit in result.Changes)
            {
                int v = edit.Key;
                geodesicCurrentRenderTerrainData.SurfaceRadii[v] = positions[v].magnitude;
                geodesicCurrentRenderTerrainData.Heights[v] += edit.Value;
                geodesicCurrentRenderTerrainData.RawRadii[v] += edit.Value;
                geodesicCurrentRenderTerrainData.HydrologicalRadii[v] += edit.Value;
                geodesicCurrentRenderTerrainData.NormalizedHeights[v] = Mathf.InverseLerp(min, max, geodesicCurrentRenderTerrainData.Heights[v]);
            }
            coastalCorrectedSurface = new GeodesicRiverTerrain(geometry, positions);
            coastalAdjustedFacets = result.AffectedFacets;
            if (geodesicInfilledFacets != null)
            {
                coastalAdjustedFacets = (bool[])result.AffectedFacets.Clone();
                for (int facet = 0; facet < coastalAdjustedFacets.Length; facet++)
                    coastalAdjustedFacets[facet] |= geodesicInfilledFacets[facet];
            }
        }
        CoastalCorrectionResult = result;
        LogCoastalCorrection();
    }

    private void LogCoastalCorrection()
    {
        var result = CoastalCorrectionResult;
        var accepted = result.Sites.Where(s => s.accepted).ToArray();
        int eligible = result.Sites.Count(s => s.eligible);
        string reasons = string.Join(",", result.Sites.Where(s => !s.accepted).GroupBy(s => s.reason)
            .OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key}:{g.Count()}"));
        Debug.Log(FormattableString.Invariant($"[GeodesicCoastalAudit] seed={randomSeed} correction={CoastalCorrection.mode} skipped={result.Unavailable ?? "none"} surveyed={result.Surveyed} nearPrimary={result.Sites.Count} eligible={eligible} accepted={accepted.Length} eligibleRejected={eligible - accepted.Length} protectedVertices={result.ProtectedVertices} newIsolatedValidation={result.NewIsolatedComponents} connectedWaterChanges={result.ConnectedWaterChanges} protectedPocketChanges={result.ProtectedPocketChanges} area={accepted.Sum(s => s.affectedArea):G9} fillVolume={accepted.Sum(s => s.fillVolume):G9} cutVolume={accepted.Sum(s => s.cutVolume):G9} maxLift={accepted.Select(s => s.maxLift).DefaultIfEmpty().Max():G9} maxCut={accepted.Select(s => s.maxCut).DefaultIfEmpty().Max():G9} correctionMs={result.Milliseconds:F1} reasons={reasons}"), this);
    }

    internal void ObserveCoastalCorrectionDrainage(GeodesicTinHydrology tin, GeodesicDrainageDelivery delivery)
    {
        if (CoastalCorrectionResult == null || tin == null) return;
        var accepted = CoastalCorrectionResult.Sites.Where(s => s.accepted).ToArray();
        foreach (var site in accepted)
        {
            int facet = site.witnessFacet;
            var floor = tin.BasinPoint(facet, site.floor);
            var path = tin.TraceLakeOutlet(floor, null, out var end, 192, requireCompletedGrade: true);
            site.floorTin = end.ToString();
            if (end == TinTermination.OceanCoast && path.Length > 1)
            {
                var coast = path[path.Length - 1];
                int primary = OceanConnectivity.PrimaryRetainedComponent;
                bool primaryVertex = false, foreignVertex = false;
                for (int corner = 0; corner < 3; corner++)
                {
                    int vertex = tin.BasinVertex(coast.Triangle, corner);
                    if (!tin.BasinVertexRetained(vertex)) continue;
                    int cell = GeodesicCurrentRenderMapping.Samples[vertex].NearestCell;
                    if (OceanConnectivity.ComponentId[cell] == primary) primaryVertex = true;
                    else foreignVertex = true;
                }
                site.productionPrimary = primaryVertex && !foreignVertex && tin.IsRetainedOceanBoundary(coast);
            }
            var parcels = tin.ParcelDestinations;
            site.sourceTin = parcels != null && tin.ParcelRunoff(facet) > 0 ? parcels[facet].Termination.ToString() : "unavailable";
            site.deliveredParcel = delivery != null && tin.ParcelRunoff(facet) > 0 ? (delivery.IsConfirmedOceanParcel(facet) ? 1 : 0) : -1;
        }
        Debug.Log($"[GeodesicCoastalAudit] seed={randomSeed} coastalProductionFloorProbes={accepted.Length} floorOcean={accepted.Count(s => s.floorTin == nameof(TinTermination.OceanCoast))} floorPrimary={accepted.Count(s => s.productionPrimary)} sourceOcean={accepted.Count(s => s.sourceTin == nameof(TinTermination.OceanCoast))} sourceDelivered={accepted.Count(s => s.deliveredParcel == 1)}", this);
        foreach (var site in accepted.OrderByDescending(s => s.beforeArea).Take(10))
            Debug.Log(FormattableString.Invariant($"[GeodesicCoastalAudit] seed={randomSeed} coastalFloor={site.floor} sourceFacet={site.witnessFacet} renderOnly={site.renderOnly} beforeArea={site.beforeArea:G9} afterArea={site.afterArea:G9} probes={site.localProbes} routeLength={site.routeLength:G9} breached={site.breached} floorTin={site.floorTin} sourceTin={site.sourceTin} sourceDelivered={site.deliveredParcel}"), this);
    }
}
