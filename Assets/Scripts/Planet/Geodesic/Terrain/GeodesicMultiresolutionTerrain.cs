#if UNITY_EDITOR
using System;
using UnityEngine;

// H4.1 preview only. Refines altitude, then leaves routing to a fresh production TIN solve.
internal static class GeodesicMultiresolutionTerrain
{
    internal sealed class ParentEdges
    {
        private readonly int[] first, second;
        internal int CoarseCount { get; }
        internal ParentEdges(IGeodesicHydrologyTopology fine, int coarseCount)
        {
            CoarseCount = coarseCount;
            first = new int[fine.CellCount - coarseCount];
            second = new int[first.Length];
            for (int v = coarseCount; v < fine.CellCount; v++)
            {
                int a = -1, b = -1;
                for (int slot = 0; slot < fine.NeighborCounts[v]; slot++)
                {
                    int n = fine.Neighbors6[v * 6 + slot];
                    if (n >= coarseCount) continue;
                    if (a < 0) a = n;
                    else if (b < 0) b = n;
                    else throw new InvalidOperationException("A midpoint has more than two coarse endpoints.");
                }
                if (b < 0) throw new InvalidOperationException("A midpoint has fewer than two coarse endpoints.");
                first[v - coarseCount] = a;
                second[v - coarseCount] = b;
            }
        }

        internal int First(int v) => first[v - CoarseCount];
        internal int Second(int v) => second[v - CoarseCount];
        internal float Mean(float[] values, int v) => .5f * (values[First(v)] + values[Second(v)]);

        internal float[] Interpolate(float[] values)
        {
            if (values.Length != CoarseCount) throw new ArgumentException("Expected one value per coarse vertex.");
            var result = new float[CoarseCount + first.Length];
            Array.Copy(values, result, CoarseCount);
            for (int v = CoarseCount; v < result.Length; v++) result[v] = Mean(values, v);
            return result;
        }
    }

    [Serializable]
    internal sealed class Measurement
    {
        public int protectedBasins, protectedChannelVertices, protectedDivideVertices, landMidpoints, changedMidpoints;
        public double nativeResidualRms, retainedResidualRms, largestEdit;
    }

    internal static Measurement Refine(IGeodesicHydrologyTopology coarse, IGeodesicHydrologyTopology fine,
        ParentEdges parent, float[] coarseHeight, float[] height, float[] native, bool[] ocean, float sea, float radius)
    {
        var metrics = new Measurement();
        var drainage = GeodesicDrainageGraph.Build(coarse, coarseHeight, ocean, sea, radius, shareElevationInput: true);
        double meanArea = 4d * Math.PI * radius * radius / coarse.CellCount;
        var weight = new float[coarse.CellCount];
        Array.Fill(weight, 1f);
        var positions = new Vector3[coarse.CellCount];
        for (int v = 0; v < positions.Length; v++) positions[v] = coarse.CellDirections[v] * coarseHeight[v];
        var tin = new GeodesicTinHydrology(coarse.CellDirections, coarse.Triangles, coarseHeight, coarseHeight,
            ocean, sea, radius, GeodesicRiverSystem.RoutingEpsilon(radius, 0f),
            subdivisionLevel: coarse.SubdivisionLevel, completedSurface: positions);
        var basins = GeodesicTinBasins.Build(tin, .001d, radius * .000625d);
        foreach (var basin in basins.Basins)
        {
            if (basin.Area < meanArea * coarse.CellCount * .001d || basin.NumericalShelf ||
                (!basin.Terminal && basin.MaximumDepth < radius * .000625d)) continue;
            metrics.protectedBasins++;
            foreach (int t in basin.MemberTriangles)
                for (int slot = 0; slot < 3; slot++) Protect(coarse.Triangles[t * 3 + slot], .25f);
            Pin(basin.Floor);
            if (basin.Spill.HasValue) Pin(basin.Spill.Value);
        }

        for (int v = 0; v < weight.Length; v++)
        {
            if (ocean[v]) { Protect(v, 0f); continue; }
            if (drainage.DrainageArea[v] >= 16d * meanArea)
            {
                Protect(v, .2f);
                metrics.protectedChannelVertices++;
            }
            int outlet = drainage.OutletCell[v];
            for (int slot = 0; slot < coarse.NeighborCounts[v]; slot++)
            {
                int n = coarse.Neighbors6[v * 6 + slot];
                if (ocean[n]) { Protect(v, 0f); continue; }
                int otherOutlet = drainage.OutletCell[n];
                if (outlet == otherOutlet || Vector3.Dot(coarse.CellDirections[outlet],
                    coarse.CellDirections[otherOutlet]) >= .99875f) continue;
                Protect(v, .35f);
                metrics.protectedDivideVertices++;
                break;
            }
        }
        // Spread the attenuation over the coarse neighbors before interpolating it.
        var softened = (float[])weight.Clone();
        for (int v = 0; v < weight.Length; v++)
            for (int slot = 0; slot < coarse.NeighborCounts[v]; slot++)
                softened[v] = Mathf.Min(softened[v], .5f + .5f * weight[coarse.Neighbors6[v * 6 + slot]]);

        var limit = new float[height.Length];
        for (int v = coarse.CellCount; v < height.Length; v++)
        {
            int a = parent.First(v), b = parent.Second(v);
            if (ocean[a] || ocean[b]) continue;
            limit[v] = Mathf.Min(radius * .001f * parent.Mean(softened, v), Mathf.Abs(height[v] - sea) * .45f);
        }
        // Leave at least one downhill neighbor for each descending interpolated vertex.
        // Reduce both budgets for the selected edge so simultaneous edits cannot reverse it.
        for (int v = 0; v < height.Length; v++)
        {
            int down = v;
            for (int slot = 0; slot < fine.NeighborCounts[v]; slot++)
            {
                int n = fine.Neighbors6[v * 6 + slot];
                if (height[n] < height[down]) down = n;
            }
            if (down == v) { limit[v] = 0f; continue; }
            float margin = .4f * (height[v] - height[down]);
            limit[v] = Mathf.Min(limit[v], margin);
            limit[down] = Mathf.Min(limit[down], margin);
        }

        double nativeSquares = 0, retainedSquares = 0;
        for (int v = coarse.CellCount; v < height.Length; v++)
        {
            if (ocean[parent.First(v)] || ocean[parent.Second(v)]) continue;
            float residual = native[v] - height[v];
            // Smooth saturation avoids a hard transition to clipped residuals.
            float cap = limit[v];
            float edit = cap > 0f ? cap * (float)Math.Tanh(residual / cap) : 0f;
            float original = height[v];
            height[v] += edit;
            edit = height[v] - original;
            metrics.landMidpoints++;
            if (edit != 0f) metrics.changedMidpoints++;
            nativeSquares += (double)residual * residual;
            retainedSquares += (double)edit * edit;
            metrics.largestEdit = Math.Max(metrics.largestEdit, Math.Abs(edit));
        }
        metrics.nativeResidualRms = Math.Sqrt(nativeSquares / Math.Max(1, metrics.landMidpoints));
        metrics.retainedResidualRms = Math.Sqrt(retainedSquares / Math.Max(1, metrics.landMidpoints));
        return metrics;

        void Protect(int v, float scale) => weight[v] = Mathf.Min(weight[v], scale);
        void Pin(TinPoint point)
        {
            for (int slot = 0; slot < 3; slot++) Protect(coarse.Triangles[point.Triangle * 3 + slot], 0f);
        }
    }
}
#endif
