using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Vertex-resolution survey of the completed render topology, independent of the TIN ocean flood.</summary>
internal sealed class GeodesicCoastalTerrainAudit
{
    internal const int Dry = -1, Connected = -2;

    internal sealed class Region
    {
        internal int Floor, Vertices, PrimaryEdges = int.MaxValue, Terminals, NetworkTerminals;
        internal float Minimum = float.PositiveInfinity, RimMin = float.PositiveInfinity, RimMax = float.NegativeInfinity;
        internal float Distance = float.PositiveInfinity, PrimaryDistance = float.PositiveInfinity;
        internal float Crest = float.PositiveInfinity, PrimaryCrest = float.PositiveInfinity;
        internal double Area, Volume, WeightedRadius, Catchment, Runoff;
        internal bool Infilled, Carved, CorridorEdited, HasSimulationBasin;
        internal double Diameter => 2d * Math.Sqrt(Area / Math.PI);
    }

    internal sealed class Stage
    {
        internal readonly float[] Heights;
        internal readonly int[] Labels;
        internal readonly List<Region> Regions = new List<Region>();
        internal int Seeds, PrimarySeeds, Wet, ConnectedVertices;
        internal Stage(float[] heights)
        {
            Heights = heights;
            Labels = new int[heights.Length];
            Array.Fill(Labels, Dry);
        }
    }

    internal readonly GeodesicHydrologyTopology Graph;
    internal readonly float Sea, Radius, Tolerance;
    internal readonly int[] Cells;
    private readonly float[] waterRadii;
    private readonly bool[] primaryWitness;
    internal int[] PrimaryHops { get; private set; }
    internal bool HasPrimaryWitnesses { get; private set; }
    internal float[] Distance { get; private set; }
    internal float[] PrimaryDistance { get; private set; }
    internal float[] Crest { get; private set; }
    internal float[] PrimaryCrest { get; private set; }

    internal GeodesicCoastalTerrainAudit(PlanetGenerator planet, IcosphereRenderGeometry geometry,
        IcosphereDirectionMapping mapping, IcosphereRenderGeometry ocean, params float[][] surfaces)
        : this(planet, GeodesicHydrologyTopology.Build(geometry), mapping, ocean, surfaces) { }

    internal GeodesicCoastalTerrainAudit(PlanetGenerator planet, GeodesicHydrologyTopology graph,
        IcosphereDirectionMapping mapping, IcosphereRenderGeometry ocean, params float[][] surfaces)
    {
        Graph = graph;
        Radius = planet.BasePlanetRadius;
        Sea = planet.GeodesicSeaLevelRadius;
        Tolerance = Mathf.Max(0.000001f, Radius * 0.0000001f);
        Cells = new int[Graph.CellCount];
        waterRadii = new float[Graph.CellCount];
        primaryWitness = new bool[Graph.CellCount];
        var connectivity = planet.OceanConnectivity;
        var shoreline = planet.enableOcean && connectivity.RetainedCells > 0
            ? new GeodesicRiverShoreline(planet.GeodesicTopology, connectivity, ocean, Sea,
                connectivity.FilterEnabled && connectivity.RetainedCells < planet.GeodesicTopology.CellCount)
            : null;
        // Use the same water facets but a private shoreline query, preserving the live search hint.
        for (int v = 0; v < Graph.CellCount; v++)
        {
            int cell = Cells[v] = mapping.Samples[v].NearestCell;
            if (shoreline == null || !connectivity.OceanMask[cell]) continue;
            bool possiblyWet = false;
            foreach (var surface in surfaces)
                if (surface[v] < Sea - Tolerance) { possiblyWet = true; break; }
            if (!possiblyWet) continue;
            int component = connectivity.ComponentId[cell];
            if (shoreline.TryWaterRadius(Graph.CellDirections[v], component, out float water))
            {
                waterRadii[v] = water;
                primaryWitness[v] = component == connectivity.PrimaryRetainedComponent;
            }
        }
    }

    private bool Exposed(Stage stage, int vertex) => waterRadii[vertex] > stage.Heights[vertex] + Tolerance;
    internal bool PrimaryWater(Stage stage, int vertex) => primaryWitness[vertex] && Exposed(stage, vertex);
    internal bool Submerged(float height) => height < Sea - Tolerance;
    internal double Area(int vertex) => Graph.UnitCellAreas[vertex] * (double)Radius * Radius;

    internal Stage Survey(float[] heights)
    {
        var stage = new Stage(heights);
        var queue = new int[heights.Length];
        int head = 0, tail = 0;
        for (int v = 0; v < heights.Length; v++)
        {
            if (!Submerged(heights[v])) continue;
            stage.Wet++;
            if (!Exposed(stage, v)) continue;
            stage.Seeds++;
            if (primaryWitness[v]) stage.PrimarySeeds++;
            stage.Labels[v] = Connected;
            queue[tail++] = v;
        }
        Flood(Connected);
        stage.ConnectedVertices = tail;
        for (int v = 0; v < heights.Length; v++)
        {
            if (stage.Labels[v] != Dry || !Submerged(heights[v])) continue;
            int id = stage.Regions.Count;
            var region = new Region();
            stage.Regions.Add(region);
            head = 0;
            tail = 1;
            queue[0] = v;
            stage.Labels[v] = id;
            Flood(id);
            for (int i = 0; i < tail; i++)
            {
                int vertex = queue[i];
                float height = heights[vertex];
                double area = Area(vertex);
                region.Vertices++;
                region.Area += area;
                region.Volume += area * (Sea - height);
                region.WeightedRadius += area * height;
                if (height < region.Minimum) { region.Minimum = height; region.Floor = vertex; }
                int begin = vertex * 6;
                for (int slot = 0; slot < Graph.NeighborCounts[vertex]; slot++)
                {
                    int neighbor = Graph.Neighbors6[begin + slot];
                    if (Submerged(heights[neighbor])) continue;
                    region.RimMin = Math.Min(region.RimMin, heights[neighbor]);
                    region.RimMax = Math.Max(region.RimMax, heights[neighbor]);
                }
            }
        }
        return stage;

        void Flood(int label)
        {
            while (head < tail)
            {
                int current = queue[head++];
                int begin = current * 6;
                for (int slot = 0; slot < Graph.NeighborCounts[current]; slot++)
                {
                    int next = Graph.Neighbors6[begin + slot];
                    if (stage.Labels[next] != Dry || !Submerged(heights[next])) continue;
                    stage.Labels[next] = label;
                    queue[tail++] = next;
                }
            }
        }
    }

    internal void MeasureRoutes(Stage final, bool primaryOnly = false)
    {
        HasPrimaryWitnesses = final.PrimarySeeds > 0;
        PrimaryHops = new int[Graph.CellCount];
        Array.Fill(PrimaryHops, int.MaxValue);
        var pending = new Queue<int>();
        for (int v = 0; v < Graph.CellCount; v++)
            if (PrimaryWater(final, v))
            {
                PrimaryHops[v] = 0;
                pending.Enqueue(v);
            }
        while (pending.Count > 0)
        {
            int vertex = pending.Dequeue(), nextHops = PrimaryHops[vertex] + 1;
            int begin = vertex * 6;
            for (int slot = 0; slot < Graph.NeighborCounts[vertex]; slot++)
            {
                int next = Graph.Neighbors6[begin + slot];
                if (PrimaryHops[next] != int.MaxValue) continue;
                PrimaryHops[next] = nextHops;
                pending.Enqueue(next);
            }
        }
        if (!primaryOnly)
        {
            Distance = Costs(final, primaryOnly: false, minimizeCrest: false);
            Crest = Costs(final, primaryOnly: false, minimizeCrest: true);
        }
        PrimaryDistance = !primaryOnly && final.PrimarySeeds == final.Seeds ? Distance : Costs(final, primaryOnly: true, minimizeCrest: false);
        PrimaryCrest = !primaryOnly && final.PrimarySeeds == final.Seeds ? Crest : Costs(final, primaryOnly: true, minimizeCrest: true);
    }

    private float[] Costs(Stage stage, bool primaryOnly, bool minimizeCrest)
    {
        var costs = new float[Graph.CellCount];
        Array.Fill(costs, float.PositiveInfinity);
        var heap = new GeodesicInlandUplift.DistanceHeap();
        for (int v = 0; v < Graph.CellCount; v++)
        {
            if ((primaryOnly && !primaryWitness[v]) || !Exposed(stage, v)) continue;
            float cost = minimizeCrest ? stage.Heights[v] : 0f;
            costs[v] = cost;
            heap.Push(v, cost);
        }
        while (heap.TryPop(out int vertex, out float cost))
        {
            if (cost != costs[vertex]) continue;
            int begin = vertex * 6;
            for (int slot = 0; slot < Graph.NeighborCounts[vertex]; slot++)
            {
                int next = Graph.Neighbors6[begin + slot];
                float candidate = minimizeCrest ? Math.Max(cost, stage.Heights[next]) :
                    cost + ArcDistance(Graph.CellDirections[vertex], Graph.CellDirections[next]);
                if (candidate >= costs[next]) continue;
                costs[next] = candidate;
                heap.Push(next, candidate);
            }
        }
        return costs;
    }

    internal float ArcDistance(Vector3 a, Vector3 b) =>
        2f * Radius * Mathf.Asin(Mathf.Min(1f, (a - b).magnitude * .5f));

    internal void MeasureRegions(Stage stage)
    {
        for (int v = 0; v < Graph.CellCount; v++)
        {
            int label = stage.Labels[v];
            if (label < 0) continue;
            var region = stage.Regions[label];
            region.PrimaryEdges = Math.Min(region.PrimaryEdges, PrimaryHops[v]);
            if (Distance != null) region.Distance = Math.Min(region.Distance, Distance[v]);
            region.PrimaryDistance = Math.Min(region.PrimaryDistance, PrimaryDistance[v]);
            if (Crest != null) region.Crest = Math.Min(region.Crest, Crest[v]);
            region.PrimaryCrest = Math.Min(region.PrimaryCrest, PrimaryCrest[v]);
        }
    }
}
