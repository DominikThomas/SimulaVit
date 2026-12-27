using NUnit.Framework;
using UnityEngine;

public sealed class GeodesicMultiresolutionTerrainTests
{
    [Test]
    public void InterpolationPreservesCoarseVerticesAndUsesTheTwoEdgeEndpoints()
    {
        var coarse = IcosphereRenderGeometryCache.GetOrBuild(1);
        var fine = IcosphereRenderGeometryCache.GetOrBuild(2);
        var graph = GeodesicHydrologyTopology.Build(fine);
        var edges = new GeodesicMultiresolutionTerrain.ParentEdges(graph, coarse.VertexCount);
        var values = new float[coarse.VertexCount];
        for (int v = 0; v < values.Length; v++) values[v] = v;

        var result = edges.Interpolate(values);

        for (int v = 0; v < coarse.VertexCount; v++) Assert.That(result[v], Is.EqualTo(values[v]));
        for (int v = coarse.VertexCount; v < fine.VertexCount; v++)
        {
            int a = edges.First(v), b = edges.Second(v);
            Assert.That(fine.UnitVertices[v], Is.EqualTo((coarse.UnitVertices[a] + coarse.UnitVertices[b]).normalized));
            Assert.That(result[v], Is.EqualTo(.5f * (a + b)));
        }
    }

    [Test]
    public void RefinementRetainsReliefWithoutReversingTheSelectedDescentOrCrossingSea()
    {
        var coarse = GeodesicHydrologyTopology.Build(IcosphereRenderGeometryCache.GetOrBuild(2));
        var fine = GeodesicHydrologyTopology.Build(IcosphereRenderGeometryCache.GetOrBuild(3));
        var parent = new GeodesicMultiresolutionTerrain.ParentEdges(fine, coarse.CellCount);
        const float radius = 8f;
        var values = new float[coarse.CellCount];
        var ocean = new bool[coarse.CellCount];
        for (int v = 0; v < values.Length; v++)
        {
            values[v] = radius + .2f * coarse.CellDirections[v].y;
            ocean[v] = values[v] < radius;
        }
        var interpolated = parent.Interpolate(values);
        var refined = (float[])interpolated.Clone();
        var native = (float[])interpolated.Clone();
        for (int v = coarse.CellCount; v < native.Length; v++) native[v] += v % 2 == 0 ? .02f : -.02f;

        var metrics = GeodesicMultiresolutionTerrain.Refine(coarse, fine, parent, values, refined, native, ocean, radius, radius);
        Assert.That(metrics.retainedResidualRms, Is.GreaterThan(0));
        for (int v = 0; v < fine.CellCount; v++)
        {
            if (v < coarse.CellCount) Assert.That(refined[v], Is.EqualTo(interpolated[v]));
            Assert.That(Mathf.Sign(refined[v] - radius), Is.EqualTo(Mathf.Sign(interpolated[v] - radius)));
            int down = v;
            for (int s = 0; s < fine.NeighborCounts[v]; s++)
            {
                int n = fine.Neighbors6[v * 6 + s];
                if (interpolated[n] < interpolated[down]) down = n;
            }
            if (down != v) Assert.That(refined[v], Is.GreaterThan(refined[down]));
        }
    }
}
