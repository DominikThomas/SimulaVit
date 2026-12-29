using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Profiling;
using UnityEngine;

public sealed partial class GeodesicBiologyRuntime
{
    private static readonly ProfilerMarker RequestBuildInputStaging =
        new ProfilerMarker("GeodesicBiology.ReactionEvaluation.RequestBuild.InputStaging");
    private static readonly ProfilerMarker RequestBuildJobSchedule =
        new ProfilerMarker("GeodesicBiology.ReactionEvaluation.RequestBuild.JobSchedule");
    private static readonly ProfilerMarker RequestBuildJobComplete =
        new ProfilerMarker("GeodesicBiology.ReactionEvaluation.RequestBuild.JobComplete");

    internal static bool ReactionDemandBurstAvailable => BurstCompiler.IsEnabled;
    internal int ReactionDemandParallelMinimumCount { get; set; } = 1024;
    private NativeArray<ReactionDemandInput> reactionDemandInputs;
    private NativeArray<ReactionDemandResult> reactionDemandResults;

    private struct ReactionDemandInput
    {
        internal bool Active;
        internal MetabolismType Metabolism;
        internal float Temperature, Min, Max, Margin, OxygenEfficiency, Store, Energy;
        internal double PhotosyntheticCo2Need;
    }

    private struct ReactionDemandResult
    {
        internal bool Prepared;
        internal float Temperature, Performance;
        internal double Desired, PhotosyntheticCo2Need;
    }

    [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Strict, FloatPrecision = FloatPrecision.High)]
    private struct ReactionDemandJob : IJobParallelFor
    {
        [ReadOnly] internal NativeArray<ReactionDemandInput> Inputs;
        [WriteOnly] internal NativeArray<ReactionDemandResult> Results;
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
            Results[index] = new ReactionDemandResult
            {
                Prepared = true,
                Temperature = input.Temperature,
                Performance = performance,
                PhotosyntheticCo2Need = input.PhotosyntheticCo2Need,
                Desired = input.Metabolism == MetabolismType.Photosynthesis
                    ? LimitPhotosyntheticExtent(desired, input.PhotosyntheticCo2Need, input.Store, MaximumStore, input.Energy)
                    : GeodesicHydrogenotrophyBalance.LimitExtent(desired * Activity, Co2, H2, input.Store, MaximumStore)
            };
        }
    }

    private bool PrepareReactionDemand(ReplicatorPopulationState state, float dt, float co2, float h2,
        float activity, bool oxygenInhibition, float oxygenComfort, float oxygenStress, float oxygenFloor,
        float photoCo2, float photoEnergy, float maximumStore)
    {
        int count = state.Count;
        if (count < ReactionDemandParallelMinimumCount || !ReactionDemandBurstAvailable) return false;
        bool anySupported = false;
        using (RequestBuildInputStaging.Auto())
        {
            if (reactionDemandInputs.Length < count)
            {
                ReleaseReactionDemandStorage();
                int capacity = Mathf.NextPowerOfTwo(count);
                reactionDemandInputs = new NativeArray<ReactionDemandInput>(capacity, Allocator.Persistent,
                    NativeArrayOptions.UninitializedMemory);
                reactionDemandResults = new NativeArray<ReactionDemandResult>(capacity, Allocator.Persistent,
                    NativeArrayOptions.UninitializedMemory);
            }

            for (int i = 0; i < count; i++)
            {
                int cell = state.GeodesicCellIndex[i], layer = state.CurrentOceanLayerIndex[i];
                var metabolism = state.Metabolism[i];
                bool photosynthesis = metabolism == MetabolismType.Photosynthesis;
                if ((!photosynthesis && metabolism != MetabolismType.Hydrogenotrophy) || !grid.IsNodeActive(cell, layer))
                {
                    reactionDemandInputs[i] = default;
                    continue;
                }

                anySupported = true;
                int node = grid.GetNodeIndex(cell, layer);
                // Sun sampling and the slot's light-scaled CO2 recipe use the existing managed cache.
                double photoNeed = photosynthesis
                    ? CalculatePhotosyntheticCo2Need(photoCo2, photoEnergy, GetCachedPhotosyntheticLight(node, cell, layer))
                    : 0d;
                reactionDemandInputs[i] = new ReactionDemandInput
                {
                    Active = true,
                    Metabolism = metabolism,
                    Temperature = GetBiologicalTemperature(i, state),
                    Min = state.OptimalTempMin[i],
                    Max = state.OptimalTempMax[i],
                    Margin = state.LethalTempMargin[i],
                    // Keep the managed oxygen modifier's rounding before demand enters the shared reduction.
                    OxygenEfficiency = !photosynthesis && oxygenInhibition
                        ? CalculateAnaerobeO2Efficiency(oxygenByNode[node],
                            oxygenComfort, oxygenStress, oxygenFloor)
                        : 1f,
                    Store = state.OrganicCStore[i],
                    Energy = photosynthesis ? state.Energy[i] : 0f,
                    PhotosyntheticCo2Need = photoNeed
                };
            }
        }

        if (!anySupported) return false;
        JobHandle handle;
        using (RequestBuildJobSchedule.Auto())
            handle = new ReactionDemandJob
            {
                Inputs = reactionDemandInputs,
                Results = reactionDemandResults,
                Scale = dt / ReferenceTickSeconds,
                Co2 = co2,
                H2 = h2,
                Activity = Mathf.Clamp01(activity),
                MaximumStore = maximumStore,
                DormancyFloor = temperatureSettings.DormancyFloor
            }.Schedule(count, 64);
        using (RequestBuildJobComplete.Auto())
            handle.Complete();
        return true;
    }

    private void ReleaseReactionDemandStorage()
    {
        DisposeNative(ref reactionDemandInputs);
        DisposeNative(ref reactionDemandResults);
    }
}
