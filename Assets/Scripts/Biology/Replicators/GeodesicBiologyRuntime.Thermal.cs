using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using static GeodesicPerformanceMarkers;
using static LifecycleAttributionCounters.Counter;

internal enum LifecycleThermalSamplingMode
{
    Reference,
    Optimized
}

internal enum LifecycleThermalExecutionMode
{
    ReferenceManaged,
    OptimizedManaged
}

public sealed partial class GeodesicBiologyRuntime
{
    internal const LifecycleThermalSamplingMode DefaultLifecycleThermalSampling = LifecycleThermalSamplingMode.Optimized;
    internal const LifecycleThermalExecutionMode DefaultLifecycleThermalExecution = LifecycleThermalExecutionMode.OptimizedManaged;

    internal int LifecycleParallelMinimumCount { get; set; } = int.MaxValue;
    internal static bool LifecycleThermalBurstAvailable => BurstCompiler.IsEnabled;
    private NativeArray<LifecycleThermalInput> lifecycleThermalInputs;
    private NativeArray<LifecycleThermalOutput> lifecycleThermalResults;
    private Func<float, float, float, MetabolismType, Color> lifecycleColorCalculator;
    private Action<MetabolismType, DeathCause> lifecycleDeathCounter;

    // The manager's color function and death counter cannot inspect or change the remaining slots.
    // Any other callbacks require ordered thermal publication.
    internal void SetLifecyclePublicationCallbacks(Func<float, float, float, MetabolismType, Color> colorCalculator,
        Action<MetabolismType, DeathCause> deathCounter)
    {
        lifecycleColorCalculator = colorCalculator;
        lifecycleDeathCounter = deathCounter;
    }

    private struct LifecycleThermalInput
    {
        internal float Temperature, Min, Max, Margin;
        internal bool Captured;
    }

    private struct LifecycleThermalOutput
    {
        internal float Performance, MaintenanceCost;
        internal DeathCause ExposureCause;
    }

    [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Strict, FloatPrecision = FloatPrecision.High)]
    private struct LifecycleThermalJob : IJobParallelFor
    {
        [ReadOnly] internal NativeArray<LifecycleThermalInput> Inputs;
        [WriteOnly] internal NativeArray<LifecycleThermalOutput> Results;
        internal NativeArray<float> ColdExposure, HeatExposure;
        [WriteOnly] internal NativeArray<bool> CanReplicate;
        internal GeodesicBiologyTemperaturePolicy.LifecycleSettings Settings;
        internal float BasalMaintenanceCost, StressMultiplier;

        public void Execute(int index)
        {
            var input = Inputs[index];
            if (input.Captured) return;

            var thermal = GeodesicBiologyTemperaturePolicy.EvaluateLifecycleKernel(input.Temperature,
                input.Min, input.Max, input.Margin, ColdExposure[index], HeatExposure[index], Settings, false, out _);
            CanReplicate[index] = thermal.CanReproduce;
            if (thermal.WriteExposure)
            {
                ColdExposure[index] = thermal.ColdExposure;
                HeatExposure[index] = thermal.HeatExposure;
            }
            Results[index] = new LifecycleThermalOutput
            {
                Performance = thermal.Performance,
                ExposureCause = thermal.ExposureCause,
                MaintenanceCost = BasalMaintenanceCost *
                    GeodesicBiologyTemperaturePolicy.MaintenanceMultiplier(thermal.Performance, StressMultiplier)
            };
        }
    }

    private void EvaluateLifecycleThermalParallel(List<Replicator> agents,
        ReplicatorPopulationState state, GeodesicExperiencedTemperatureField.LifecycleOceanVentLookup vents,
        in GeodesicBiologyTemperaturePolicy.LifecycleSettings settings, float basalMaintenanceCost)
    {
        int count = state.Count;
        if (lifecycleThermalInputs.Length < count)
        {
            ReleaseLifecycleThermalStorage();
            int capacity = Mathf.NextPowerOfTwo(count);
            lifecycleThermalInputs = new NativeArray<LifecycleThermalInput>(capacity, Allocator.Persistent,
                NativeArrayOptions.UninitializedMemory);
            lifecycleThermalResults = new NativeArray<LifecycleThermalOutput>(capacity,
                Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
        }

        for (int i = count - 1; i >= 0; i--)
        {
            lifecycleThermalInputs[i] = preyIndexReady && preyIndex.IsConsumed(i, agents[i].DiagnosticId)
                ? new LifecycleThermalInput { Captured = true }
                : new LifecycleThermalInput
                {
                    Temperature = GetBiologicalTemperature(i, state, vents),
                    Min = state.OptimalTempMin[i],
                    Max = state.OptimalTempMax[i],
                    Margin = state.LethalTempMargin[i]
                };
        }

        new LifecycleThermalJob
        {
            Inputs = lifecycleThermalInputs,
            Results = lifecycleThermalResults,
            ColdExposure = state.NativeColdExposure,
            HeatExposure = state.NativeHeatExposure,
            CanReplicate = state.NativeCanReplicate,
            Settings = settings,
            BasalMaintenanceCost = basalMaintenanceCost,
            StressMultiplier = Mathf.Max(0f, temperatureSettings.StressMaintenanceMultiplier)
        }.Schedule(count, 64).Complete();
    }

    private void ReleaseLifecycleThermalStorage()
    {
        DisposeNative(ref lifecycleThermalInputs);
        DisposeNative(ref lifecycleThermalResults);
    }

    private struct BiologicalThermalCache
    {
        public int step, coarseEpoch, node;
        public Vector3 position;
        public float kelvin;
    }
    private BiologicalThermalCache[] biologicalThermalCache=Array.Empty<BiologicalThermalCache>();
    private int biologicalThermalStep=1;
    private LifecycleThermalWork lifecycleThermalWork;
    private LifecycleAttributionCounters lifecycleAttribution;
    internal long[] LifecycleAttributionTotals => lifecycleAttribution?.Counts;

    internal LifecycleThermalSamplingMode ThermalSamplingMode { get; private set; }
    internal LifecycleThermalExecutionMode ThermalExecutionMode { get; private set; } = DefaultLifecycleThermalExecution;
    internal double LifecycleThermalLookupSetupMilliseconds =>
        ThermalSamplingMode == LifecycleThermalSamplingMode.Optimized && experiencedTemperature != null
            ? experiencedTemperature.LifecycleOceanLookupSetupMilliseconds : 0d;

    internal void SetLifecycleThermalSamplingMode(LifecycleThermalSamplingMode mode)
    {
        if (mode == LifecycleThermalSamplingMode.Optimized && experiencedTemperature != null)
            experiencedTemperature.PrepareLifecycleOceanVentLookup();
        ThermalSamplingMode = mode;
    }

    internal void SetLifecycleThermalExecutionMode(LifecycleThermalExecutionMode mode) =>
        ThermalExecutionMode = mode == LifecycleThermalExecutionMode.OptimizedManaged ? mode : LifecycleThermalExecutionMode.ReferenceManaged;

    internal struct LifecycleThermalWork
    {
        internal long CacheHits, CacheMisses, CacheKeyInvalidations, Candidates, InfluenceEvaluations;
        internal long Evaluated, CapturedPreyBypassed;

        internal void AddSince(in LifecycleThermalWork current, in LifecycleThermalWork previous)
        {
            CacheHits += Math.Max(0L, current.CacheHits - previous.CacheHits);
            CacheMisses += Math.Max(0L, current.CacheMisses - previous.CacheMisses);
            CacheKeyInvalidations += Math.Max(0L, current.CacheKeyInvalidations - previous.CacheKeyInvalidations);
            Candidates += Math.Max(0L, current.Candidates - previous.Candidates);
            InfluenceEvaluations += Math.Max(0L, current.InfluenceEvaluations - previous.InfluenceEvaluations);
            Evaluated += Math.Max(0L, current.Evaluated - previous.Evaluated);
            CapturedPreyBypassed += Math.Max(0L, current.CapturedPreyBypassed - previous.CapturedPreyBypassed);
        }
    }

    private void BeginBiologicalThermalStep()
    {
        if(++biologicalThermalStep!=int.MaxValue) return;
        Array.Clear(biologicalThermalCache,0,biologicalThermalCache.Length); biologicalThermalStep=1;
    }

    private GeodesicVentTemperatureSample SampleBiologicalTemperature(int cell, int layer, Vector3 position, bool useCoarseCache = true)
    {
        float coarse = useCoarseCache ? GetHabitatTemperature(cell, layer) : oceanTemperature.GetLayerTemperatureKelvin(cell, layer); // This cache is deliberately coarse-only.
        if(!GeodesicBiologyDiagnostics.FinitePosition(position)) return GeodesicVentTemperatureSample.Background(float.NaN);
        if(experiencedTemperature!=null && experiencedTemperature.IsInitialized
            && experiencedTemperature.TrySampleTemperature(cell,layer,position,coarse,out var sample)) return sample;
        return GeodesicVentTemperatureSample.Background(coarse);
    }

    // Inspection and periodic reports request the full outlet and distance readout.
    private GeodesicVentTemperatureSample GetAgentTemperatureSample(int index, ReplicatorPopulationState state)
    {
        return SampleBiologicalTemperature(state.GeodesicCellIndex[index], state.CurrentOceanLayerIndex[index],
            state.Position[index]);
    }

    private float GetBiologicalTemperature(int index, ReplicatorPopulationState state,
        GeodesicExperiencedTemperatureField.LifecycleOceanVentLookup preparedVents = null, bool countWork = false)
    {
        var attribution = countWork ? lifecycleAttribution : null;
        int cell, layer, node;
        Vector3 position;
        int start = 0, end = 0;
        if (countWork) TemperatureInputs.Begin();
        cell = state.GeodesicCellIndex[index];
        layer = state.CurrentOceanLayerIndex[index];
        if (!grid.IsNodeActive(cell, layer))
        {
            attribution?.Record(InvalidHabitat);
            if (countWork) TemperatureInputs.End();
            return float.NaN;
        }
        node = grid.GetNodeIndex(cell, layer);
        position = state.Position[index];
        if (preparedVents == null) attribution?.Record(GenericLookup);
        bool hasCandidates = preparedVents != null ? preparedVents.TryGetCandidateRange(cell, out start, out end)
            : experiencedTemperature != null && experiencedTemperature.HasLocalInfluenceCandidates(cell, layer);
        if (countWork) TemperatureInputs.End();
        if (!hasCandidates)
        {
            if (countWork) TemperatureBackground.Begin();
            float background = GetHabitatTemperatureAtNode(node, cell, layer, attribution);
            bool finitePosition = GeodesicBiologyDiagnostics.FinitePosition(position);
            if (!finitePosition) attribution?.Record(InvalidWorldPosition);
            if (countWork) TemperatureBackground.End();
            return finitePosition ? background : float.NaN;
        }

        if (biologicalThermalCache.Length <= index)
            Array.Resize(ref biologicalThermalCache, Mathf.NextPowerOfTwo(Mathf.Max(1, state.Count)));
        ref var cached = ref biologicalThermalCache[index];
        if (countWork) TemperatureSlotProbe.Begin();
        bool miss = cached.step != biologicalThermalStep || cached.coarseEpoch != temperatureGeneration
            || cached.node != node || !cached.position.Equals(position);
        if (countWork) TemperatureSlotProbe.End();
        if (miss)
        {
            if (countWork) TemperatureSlotMiss.Begin();
            float background = GetHabitatTemperatureAtNode(node, cell, layer, attribution);
            int candidates = 0, evaluations = 0;
            if (!GeodesicBiologyDiagnostics.FinitePosition(position))
            {
                attribution?.Record(InvalidWorldPosition);
                cached.kelvin = float.NaN;
            }
            else if (preparedVents != null)
            {
                cached.kelvin = preparedVents.SampleTemperature(start, end, position, background, countWork, out evaluations);
                candidates = evaluations;
            }
            else
            {
                attribution?.Record(GenericVentSample);
                cached.kelvin = experiencedTemperature.SampleKnownOceanTemperature(cell, layer, position, background,
                    countWork, out candidates, out evaluations);
            }

            if (countWork)
            {
                lifecycleThermalWork.CacheMisses++;
                if (cached.step == biologicalThermalStep) lifecycleThermalWork.CacheKeyInvalidations++;
                lifecycleThermalWork.Candidates += candidates;
                lifecycleThermalWork.InfluenceEvaluations += evaluations;
            }
            cached.step = biologicalThermalStep;
            cached.coarseEpoch = temperatureGeneration;
            cached.node = node;
            cached.position = position;
            if (countWork) TemperatureSlotMiss.End();
        }
        else if (countWork)
            lifecycleThermalWork.CacheHits++;
        return cached.kelvin;
    }

    private void ClearBiologicalThermalCache()
    {
        biologicalThermalCache = Array.Empty<BiologicalThermalCache>();
        biologicalThermalStep = 1;
        ThermalSamplingMode = LifecycleThermalSamplingMode.Reference;
        ThermalExecutionMode = DefaultLifecycleThermalExecution;
        lifecycleThermalWork = default;
        lifecycleAttribution = null;
    }
}
