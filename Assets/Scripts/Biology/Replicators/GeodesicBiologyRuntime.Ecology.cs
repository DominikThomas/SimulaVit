using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class GeodesicBiologyRuntime
{
    internal GeodesicEcologyObserver EcologyObserver { get; set; }
    internal int BiologySeed => biologySeed;

    internal Vector3? EcologySun(double time) =>
        surfaceTemperature.TryGetSimulationTimeSun(time, out var direction) ? direction : null;

    internal bool IsEcologyPhotosynthesisHabitat(int cell, int layer, Vector3 position, Vector3? sun) =>
        CheckPhotosyntheticHabitat(cell, layer, position, EcologyLight(cell, layer, sun)) == PhotosynthesisGate.Eligible;

    private float EcologyLight(int cell, int layer, Vector3? sun) =>
        grid.IsNodeActive(cell, layer)
            ? ResolvePhotosyntheticLight(sun.HasValue
                ? surfaceTemperature.GetCellInsolationCosineInDirection(cell, sun.Value)
                : surfaceTemperature.GetCellInsolationCosine(cell), layer)
            : 0f;

    private void ObservePassiveArrival(int cell, int layer, int destination, int destinationLayer, bool vertical)
    {
        if (cell == destination && layer == destinationLayer) return;
        var sun = EcologyObserver.MovementSun(this, abSimulationTime);
        if (EcologyLight(destination, destinationLayer, sun) > 0f && EcologyLight(cell, layer, sun) <= 0f)
        {
            if (vertical) EcologyObserver.PassiveVerticalArrivals++;
            else EcologyObserver.PassiveHorizontalArrivals++;
        }
    }

    internal void CopyEcologyBlocks(long[] counts)
    {
        Array.Copy(EcologyObserver.Blocked, counts, counts.Length);
        int hydrogen = (int)MetabolismType.Hydrogenotrophy * GeodesicEcologyObserver.MetabolismCount;
        counts[hydrogen + (int)MetabolismType.SulfurChemosynthesis] = sulfurMutationsBlocked;
        counts[hydrogen + (int)MetabolismType.Fermentation] = fermentationBlocked;
    }
}

internal sealed class GeodesicEcologyObserver
{
    internal static readonly int MetabolismCount = Enum.GetValues(typeof(MetabolismType)).Length;
    internal readonly long[] FinalTransitions = new long[MetabolismCount * MetabolismCount];
    internal readonly long[] Blocked = new long[MetabolismCount * MetabolismCount];
    internal readonly long[] PhotosynthesisByGate = new long[Enum.GetValues(typeof(GeodesicBiologyRuntime.PhotosynthesisGate)).Length];
    internal readonly Dictionary<int, long> PhotosynthesisSites = new();
    internal long PassiveVerticalArrivals, PassiveHorizontalArrivals;
    private double sunTime = double.NaN;
    private Vector3? sun;

    internal Vector3? MovementSun(GeodesicBiologyRuntime runtime, double time)
    {
        if (sunTime != time)
        {
            sunTime = time;
            sun = runtime.EcologySun(time);
        }
        return sun;
    }

    internal void RecordFinalTransition(MetabolismType parent, MetabolismType child)
    {
        if (parent != child) FinalTransitions[(int)parent * MetabolismCount + (int)child]++;
    }

    internal void RecordBlock(MetabolismType parent, MetabolismType target) =>
        Blocked[(int)parent * MetabolismCount + (int)target]++;

    internal void RecordPhotosynthesis(GeodesicBiologyRuntime.PhotosynthesisGate gate, int node)
    {
        PhotosynthesisByGate[(int)gate]++;
        if (gate != GeodesicBiologyRuntime.PhotosynthesisGate.Eligible)
        {
            RecordBlock(MetabolismType.Hydrogenotrophy, MetabolismType.Photosynthesis);
            return;
        }
        PhotosynthesisSites.TryGetValue(node, out long previous);
        PhotosynthesisSites[node] = previous + 1;
    }
}
