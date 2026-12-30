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
    private NativeArray<ReactionDemandHabitat> reactionDemandHabitats;

    private struct ReactionDemandHabitat
    {
        internal int Generation;
        internal bool HasVentCandidates, HasPhotosyntheticRecipe;
        internal float BackgroundTemperature;
        internal double PhotosyntheticCo2Need;
    }

    private struct ReactionDemandInput
    {
        internal bool Active, UseBackgroundTemperature;
        internal int Node;
        internal MetabolismType Metabolism;
        internal float Temperature, Min, Max, Margin, OxygenEfficiency, Store, Energy;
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
        [ReadOnly] internal NativeArray<ReactionDemandHabitat> Habitats;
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

            var habitat = Habitats[input.Node];
            float temperature = input.UseBackgroundTemperature ? habitat.BackgroundTemperature : input.Temperature;
            float performance = CalculateTemperaturePerformance(temperature, input.Min, input.Max,
                input.Margin, DormancyFloor);
            double desired = Math.Max(0, Scale * performance * input.OxygenEfficiency);
            Results[index] = new ReactionDemandResult
            {
                Prepared = true,
                Temperature = temperature,
                Performance = performance,
                PhotosyntheticCo2Need = habitat.PhotosyntheticCo2Need,
                Desired = input.Metabolism == MetabolismType.Photosynthesis
                    ? LimitPhotosyntheticExtent(desired, habitat.PhotosyntheticCo2Need, input.Store, MaximumStore, input.Energy)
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
                DisposeNative(ref reactionDemandInputs);
                DisposeNative(ref reactionDemandResults);
                int capacity = Mathf.NextPowerOfTwo(count);
                reactionDemandInputs = new NativeArray<ReactionDemandInput>(capacity, Allocator.Persistent,
                    NativeArrayOptions.UninitializedMemory);
                reactionDemandResults = new NativeArray<ReactionDemandResult>(capacity, Allocator.Persistent,
                    NativeArrayOptions.UninitializedMemory);
            }

            if (reactionDemandHabitats.Length != grid.NodeCapacity)
            {
                DisposeNative(ref reactionDemandHabitats);
                reactionDemandHabitats = new NativeArray<ReactionDemandHabitat>(grid.NodeCapacity, Allocator.Persistent);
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
                var habitat = reactionDemandHabitats[node];
                if (habitat.Generation != generation)
                {
                    // The preceding occupied-habitat pass has already populated the background.
                    habitat = new ReactionDemandHabitat
                    {
                        Generation = generation,
                        BackgroundTemperature = temperatureByNode[node],
                        HasVentCandidates = experiencedTemperature != null
                            && experiencedTemperature.HasLocalInfluenceCandidates(cell, layer)
                    };
                    reactionDemandHabitats[node] = habitat;
                }
                if (photosynthesis && !habitat.HasPhotosyntheticRecipe)
                {
                    habitat.PhotosyntheticCo2Need = CalculatePhotosyntheticCo2Need(photoCo2, photoEnergy,
                        GetCachedPhotosyntheticLight(node, cell, layer));
                    habitat.HasPhotosyntheticRecipe = true;
                    reactionDemandHabitats[node] = habitat;
                }
                reactionDemandInputs[i] = new ReactionDemandInput
                {
                    Active = true,
                    Node = node,
                    Metabolism = metabolism,
                    UseBackgroundTemperature = !habitat.HasVentCandidates && GeodesicBiologyDiagnostics.FinitePosition(state.Position[i]),
                    Temperature = habitat.HasVentCandidates ? GetBiologicalTemperature(i, state) : float.NaN,
                    Min = state.OptimalTempMin[i],
                    Max = state.OptimalTempMax[i],
                    Margin = state.LethalTempMargin[i],
                    // Keep the managed oxygen modifier's rounding before demand enters the shared reduction.
                    OxygenEfficiency = !photosynthesis && oxygenInhibition
                        ? CalculateAnaerobeO2Efficiency(oxygenByNode[node],
                            oxygenComfort, oxygenStress, oxygenFloor)
                        : 1f,
                    Store = state.OrganicCStore[i],
                    Energy = photosynthesis ? state.Energy[i] : 0f
                };
            }
        }

        if (!anySupported) return false;
        JobHandle handle;
        using (RequestBuildJobSchedule.Auto())
            handle = new ReactionDemandJob
            {
                Inputs = reactionDemandInputs,
                Habitats = reactionDemandHabitats,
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
        DisposeNative(ref reactionDemandHabitats);
    }
}
