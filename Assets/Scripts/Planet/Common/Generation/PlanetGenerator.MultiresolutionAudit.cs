#if UNITY_EDITOR
using System;
using UnityEngine;

internal enum GeodesicMultiresolutionMode { Native, Interpolated, Refined }

public partial class PlanetGenerator
{
    internal GeodesicMultiresolutionMode AuditMultiresolution { get; set; }
    internal GeodesicMultiresolutionTerrain.Measurement AuditRefinement { get; private set; }

    private GeodesicRenderTerrainData BuildMultiresolutionAuditSurface(
        IcosphereRenderGeometry fine, IcosphereDirectionMapping fineMapping)
    {
        int level = GeodesicTopology.SubdivisionLevel;
        if (!BypassGeodesicCarvingCache || fine.SubdivisionLevel != level + 1 ||
            hydrologyTerrainMode != HydrologyTerrainMode.Visible)
            throw new InvalidOperationException("Multiresolution previews require visible hydrology, no snapshots and one refinement level.");

        var coarse = IcosphereRenderGeometryCache.GetOrBuild(level);
        var coarseMapping = GetOrBuildDirectionMapping(coarse);
        var coarseMesh = IcosphereRenderMeshBuilder.BuildSurfaceMesh(coarse, BasePlanetRadius);
        GeodesicRenderTerrainData coarseData;
        Vector3[] coarseSurface;
        try
        {
            coarseData = ApplyGeodesicTerrainDisplacement(coarseMesh, coarse, coarseMapping, false, false, true);
            coarseSurface = coarseMesh.vertices;
        }
        finally { ReleaseGeneratedObject(coarseMesh); }

        var graph = GeodesicHydrologyTopology.Build(fine);
        var parent = new GeodesicMultiresolutionTerrain.ParentEdges(graph, coarse.VertexCount);
        var data = new GeodesicRenderTerrainData
        {
            InlandDiagnostics = coarseData.InlandDiagnostics,
            SurfaceRadii = parent.Interpolate(coarseData.SurfaceRadii),
            RawRadii = parent.Interpolate(coarseData.RawRadii),
            Heights = parent.Interpolate(coarseData.Heights),
            NormalizedHeights = parent.Interpolate(coarseData.NormalizedHeights),
            MountainMasks = parent.Interpolate(coarseData.MountainMasks)
        };
        if (AuditMultiresolution == GeodesicMultiresolutionMode.Refined)
        {
            var native = ApplyGeodesicTerrainDisplacement(mesh, fine, fineMapping, false, false, true);
            var coarseGraph = GeodesicHydrologyTopology.Build(coarse);
            bool[] ocean = MapGeodesicRenderOcean(coarseGraph, coarseSurface, coarseMapping);
            AuditRefinement = GeodesicMultiresolutionTerrain.Refine(coarseGraph, graph, parent,
                coarseData.SurfaceRadii, data.SurfaceRadii, native.SurfaceRadii, ocean,
                GeodesicSeaLevelRadius, BasePlanetRadius);
            float min = GetGeodesicMinimumTerrainOffset();
            float max = GetGeodesicMaximumTerrainOffset();
            for (int vertex = coarse.VertexCount; vertex < fine.VertexCount; vertex++)
            {
                float detail = data.SurfaceRadii[vertex] - parent.Mean(coarseData.SurfaceRadii, vertex);
                data.Heights[vertex] += detail;
                data.RawRadii[vertex] += detail;
                data.NormalizedHeights[vertex] = Mathf.InverseLerp(min, max, data.Heights[vertex]);
            }
        }
        // The visible test modes feed the same heightfield into geometry and hydrology.
        data.HydrologicalRadii = (float[])data.RawRadii.Clone();
        var positions = new Vector3[fine.VertexCount];
        for (int vertex = 0; vertex < positions.Length; vertex++)
            positions[vertex] = fine.UnitVertices[vertex] * data.SurfaceRadii[vertex];
        mesh.vertices = positions;
        return data;
    }
}
#endif
