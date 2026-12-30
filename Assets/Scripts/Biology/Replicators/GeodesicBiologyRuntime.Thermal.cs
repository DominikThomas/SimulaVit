using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Profiling;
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
    private const string LifecyclePhaseName = "GeodesicBiology.ReactionEvaluation.MaintenanceAndLifecycle.";
    private static readonly ProfilerMarker LifecycleInputStaging = new ProfilerMarker(LifecyclePhaseName + "InputStaging");
    private static readonly ProfilerMarker LifecycleSchedule = new ProfilerMarker(LifecyclePhaseName + "JobSchedule");
    private static readonly ProfilerMarker LifecycleComplete = new ProfilerMarker(LifecyclePhaseName + "JobComplete");
    private static readonly ProfilerMarker LifecycleOrderedApplication = new ProfilerMarker(LifecyclePhaseName + "OrderedApplication");

    internal readonly struct LifecycleColorSettings
    {
        internal readonly bool ByEnergy;
        internal readonly float EnergyMultiplier;
        internal readonly Color Methanogen, Methanotroph;

        internal LifecycleColorSettings(bool byEnergy, float energyMultiplier, Color methanogen, Color methanotroph)
        {
            ByEnergy = byEnergy;
            EnergyMultiplier = energyMultiplier;
            Methanogen = methanogen;
            Methanotroph = methanotroph;
        }
    }

    private LifecycleColorSettings? lifecyclePalette;
    private NativeArray<LifecycleInput> lifecycleInputs;
    private NativeArray<LifecycleEvent> lifecycleEvents;
    private NativeArray<LifecycleBlock> lifecycleBlocks;
    private Func<float, float, float, MetabolismType, Color> lifecycleColorCalculator;
    private Action<MetabolismType, DeathCause> lifecycleDeathCounter;

    // The manager's color function and death counter cannot inspect or change the remaining slots.
    // Any other callbacks require ordered thermal publication.
    internal void SetLifecyclePublicationCallbacks(Func<float, float, float, MetabolismType, Color> colorCalculator,
        Action<MetabolismType, DeathCause> deathCounter, LifecycleColorSettings? palette = null)
    {
        lifecycleColorCalculator = colorCalculator;
        lifecycleDeathCounter = deathCounter;
        lifecyclePalette = palette;
    }

    private const int LifecycleBlockSize = 128;

    private struct LifecycleInput
    {
        internal float Temperature;
        internal bool Captured;
    }

    private struct LifecycleEvent
    {
        internal int Slot;
        internal float Performance;
        internal DeathCause Cause;
        internal bool Trial, PublishColor;
    }

    private struct LifecycleBlock
    {
        internal int Events;
        internal double Maintenance;
    }

    [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Strict, FloatPrecision = FloatPrecision.High)]
    private struct LifecycleJob : IJobParallelFor
    {
        [ReadOnly] internal NativeArray<LifecycleInput> Inputs;
        [ReadOnly] internal NativeArray<float> Min, Max, Margin, Lifespan, Store, Target;
        [ReadOnly] internal NativeArray<MetabolismType> Metabolism;
        [WriteOnly] internal NativeArray<LifecycleBlock> Blocks;

        // Each iteration owns [block * 128, end) in every writable slot array.
        // Events pack into that same range, highest original slot first.
        [NativeDisableParallelForRestriction] internal NativeArray<LifecycleEvent> Events;
        [NativeDisableParallelForRestriction] internal NativeArray<float> Cold, Heat, Age, Energy;
        [NativeDisableParallelForRestriction] internal NativeArray<bool> Ready;
        [NativeDisableParallelForRestriction] internal NativeArray<ReplicatorVisualState> Visual;
        [NativeDisableParallelForRestriction] internal NativeArray<Color> Colors;
        internal GeodesicBiologyTemperaturePolicy.LifecycleSettings Settings;
        internal LifecycleColorSettings Palette;
        internal int Count;
        internal bool TrialOpen, Carbon, CalculateColor, CallbackColor;
        internal float Cost, Multiple, Basal, Stress;

        public void Execute(int block)
        {
            int start = block * LifecycleBlockSize;
            var summary = new LifecycleBlock();
            for (int i = Mathf.Min(start + LifecycleBlockSize, Count) - 1; i >= start; --i)
            {
                var input = Inputs[i];
                if (input.Captured)
                {
                    Events[start + summary.Events++] = new LifecycleEvent { Slot = i, Cause = DeathCause.Predation };
                    continue;
                }

                var visual = Visual[i];
                if (visual.IsDividing)
                {
                    ReplicatorVisualGrowth.AdvanceDivision(ref visual, Settings.DeltaTime);
                    Visual[i] = visual;
                }
                float age = Age[i] + Settings.DeltaTime;
                Age[i] = age;
                var thermal = GeodesicBiologyTemperaturePolicy.EvaluateLifecycleKernel(input.Temperature,
                    Min[i], Max[i], Margin[i], Cold[i], Heat[i], Settings, false, out _);
                Ready[i] = thermal.CanReproduce;
                if (thermal.WriteExposure)
                {
                    Cold[i] = thermal.ColdExposure;
                    Heat[i] = thermal.HeatExposure;
                }
                float paid = Basal * GeodesicBiologyTemperaturePolicy.MaintenanceMultiplier(thermal.Performance, Stress);
                float energy = Energy[i] - paid;
                Energy[i] = energy;
                summary.Maintenance += paid;

                bool publish = CallbackColor;
                if (CalculateColor)
                {
                    Color next = ReplicatorManager.CalculateAgentColor(age, Lifespan[i] - age, energy, Metabolism[i], Palette);
                    publish = !Colors[i].Equals(next);
                    if (publish) Colors[i] = next;
                }
                var cause = ClassifyLifecycleDeath(energy, age, Lifespan[i]);
                if (cause == DeathCause.Unknown) cause = thermal.ExposureCause;
                bool trial = TrialOpen && thermal.CanReproduce && energy > Cost && (!Carbon || Store[i] >= Multiple * Target[i]);
                if (publish || trial || cause != DeathCause.Unknown)
                    Events[start + summary.Events++] = new LifecycleEvent
                        { Slot = i, Performance = thermal.Performance, Cause = cause, Trial = trial, PublishColor = publish };
            }
            Blocks[block] = summary;
        }
    }

    private int EvaluateLifecycleParallel(List<Replicator> agents, ReplicatorPopulationState state,
        GeodesicExperiencedTemperatureField.LifecycleOceanVentLookup vents,
        in GeodesicBiologyTemperaturePolicy.LifecycleSettings settings, float basal, bool trialOpen,
        bool carbon, float cost, float multiple)
    {
        int count = state.Count;
        int blocks = (count + LifecycleBlockSize - 1) / LifecycleBlockSize;
        using (LifecycleInputStaging.Auto())
        {
            if (lifecycleInputs.Length < count)
            {
                ReleaseLifecycleThermalStorage();
                int capacity = Mathf.NextPowerOfTwo(count);
                lifecycleInputs = new NativeArray<LifecycleInput>(capacity, Allocator.Persistent);
                lifecycleEvents = new NativeArray<LifecycleEvent>(capacity, Allocator.Persistent);
                lifecycleBlocks = new NativeArray<LifecycleBlock>(Mathf.NextPowerOfTwo(blocks), Allocator.Persistent);
            }

            // Only the managed vent sampler, habitat cache and ID-checked prey index need staging.
            var inputs = lifecycleInputs.AsSpan();
            for (int i = count - 1; i >= 0; --i)
                inputs[i] = preyIndexReady && preyIndex.IsConsumed(i, agents[i].DiagnosticId)
                    ? new LifecycleInput { Captured = true }
                    : new LifecycleInput { Temperature = GetBiologicalTemperature(i, state, vents) };
        }

        JobHandle handle;
        using (LifecycleSchedule.Auto())
            handle = new LifecycleJob
            {
                Inputs = lifecycleInputs, Events = lifecycleEvents, Blocks = lifecycleBlocks, Count = count,
                Min = state.NativeOptimalTempMin, Max = state.NativeOptimalTempMax, Margin = state.NativeLethalTempMargin,
                Cold = state.NativeColdExposure, Heat = state.NativeHeatExposure, Ready = state.NativeCanReplicate,
                Age = state.NativeAge, Lifespan = state.NativeMaxLifespan, Visual = state.NativeVisualGrowth,
                Energy = state.NativeEnergy, Store = state.NativeOrganicCStore, Target = state.NativeBiomassTarget,
                Metabolism = state.NativeMetabolism, Colors = state.NativeColor, Palette = lifecyclePalette.GetValueOrDefault(),
                CalculateColor = metabolicColor != null && lifecyclePalette.HasValue,
                CallbackColor = metabolicColor != null && !lifecyclePalette.HasValue,
                Settings = settings, Basal = basal, Stress = Mathf.Max(0f, temperatureSettings.StressMaintenanceMultiplier),
                TrialOpen = trialOpen, Carbon = carbon, Cost = cost, Multiple = Mathf.Max(1f, multiple)
            }.Schedule(blocks, 1);
        using (LifecycleComplete.Auto()) handle.Complete();
        return blocks;
    }

    private void ReleaseLifecycleThermalStorage()
    {
        DisposeNative(ref lifecycleInputs);
        DisposeNative(ref lifecycleEvents);
        DisposeNative(ref lifecycleBlocks);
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
