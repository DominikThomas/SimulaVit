using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

public sealed partial class GeodesicBiologyRuntime
{
    internal static bool HydrogenDemandBurstAvailable => BurstCompiler.IsEnabled;
    internal int HydrogenDemandParallelMinimumCount { get; set; } = 1024;
    private NativeArray<HydrogenDemandInput> hydrogenDemandInputs;
    private NativeArray<HydrogenDemandResult> hydrogenDemandResults;

    private struct HydrogenDemandInput
    {
        internal bool Active;
        internal float Temperature, Min, Max, Margin, OxygenEfficiency, Store;
    }

    private struct HydrogenDemandResult
    {
        internal bool Prepared;
        internal float Temperature, Performance;
        internal double Desired;
    }

    [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Strict, FloatPrecision = FloatPrecision.High)]
    private struct HydrogenDemandJob : IJobParallelFor
    {
        [ReadOnly] internal NativeArray<HydrogenDemandInput> Inputs;
        [WriteOnly] internal NativeArray<HydrogenDemandResult> Results;
        internal float Scale, Co2, H2, Activity, MaximumStore, DormancyFloor;

        public void Execute(int index)
        {
            var input = Inputs[index];
            if (!input.Active)
            {
                Results[index] = default;
                return;
            }

            float performance = CalculateTemperaturePerformance(input.Temperature, input.Min, input.Max,
                input.Margin, DormancyFloor);
            double desired = Math.Max(0, Scale * performance * input.OxygenEfficiency);
            Results[index] = new HydrogenDemandResult
            {
                Prepared = true,
                Temperature = input.Temperature,
                Performance = performance,
                Desired = GeodesicHydrogenotrophyBalance.LimitExtent(desired * Activity, Co2, H2,
                    input.Store, MaximumStore)
            };
        }
    }

    private bool PrepareHydrogenDemand(ReplicatorPopulationState state, float dt, float co2, float h2,
        float activity, bool oxygenInhibition, float oxygenComfort, float oxygenStress, float oxygenFloor,
        float maximumStore)
    {
        int count = state.Count;
        if (count < HydrogenDemandParallelMinimumCount || !HydrogenDemandBurstAvailable) return false;
        if (hydrogenDemandInputs.Length < count)
        {
            ReleaseHydrogenDemandStorage();
            int capacity = Mathf.NextPowerOfTwo(count);
            hydrogenDemandInputs = new NativeArray<HydrogenDemandInput>(capacity, Allocator.Persistent,
                NativeArrayOptions.UninitializedMemory);
            hydrogenDemandResults = new NativeArray<HydrogenDemandResult>(capacity, Allocator.Persistent,
                NativeArrayOptions.UninitializedMemory);
        }

        bool anyHydrogen = false;
        for (int i = 0; i < count; i++)
        {
            int cell = state.GeodesicCellIndex[i], layer = state.CurrentOceanLayerIndex[i];
            if (state.Metabolism[i] != MetabolismType.Hydrogenotrophy || !grid.IsNodeActive(cell, layer))
            {
                hydrogenDemandInputs[i] = default;
                continue;
            }

            anyHydrogen = true;
            hydrogenDemandInputs[i] = new HydrogenDemandInput
            {
                Active = true,
                Temperature = GetBiologicalTemperature(i, state),
                Min = state.OptimalTempMin[i],
                Max = state.OptimalTempMax[i],
                Margin = state.LethalTempMargin[i],
                // Keep the managed oxygen modifier's rounding before demand enters the shared reduction.
                OxygenEfficiency = oxygenInhibition
                    ? CalculateAnaerobeO2Efficiency(oxygenByNode[grid.GetNodeIndex(cell, layer)],
                        oxygenComfort, oxygenStress, oxygenFloor)
                    : 1f,
                Store = state.OrganicCStore[i]
            };
        }

        if (!anyHydrogen) return false;
        new HydrogenDemandJob
        {
            Inputs = hydrogenDemandInputs,
            Results = hydrogenDemandResults,
            Scale = dt / ReferenceTickSeconds,
            Co2 = co2,
            H2 = h2,
            Activity = Mathf.Clamp01(activity),
            MaximumStore = maximumStore,
            DormancyFloor = temperatureSettings.DormancyFloor
        }.Schedule(count, 64).Complete();
        return true;
    }

    private void ReleaseHydrogenDemandStorage()
    {
        DisposeNative(ref hydrogenDemandInputs);
        DisposeNative(ref hydrogenDemandResults);
    }
}
