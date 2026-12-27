using System;
using System.Collections.Generic;
using Unity.Profiling;

internal static class GeodesicPerformanceMarkers
{
    internal const int SlotSampleStride = 64;
    internal const int PassiveMovementExperimentStageCount = 6;
    internal const int ActiveMovementExperimentStageCount = 2;
    private const string Prefix = "GeodesicBiology.";

    internal static readonly Stage LifecycleTemperature = new Stage("Lifecycle.TemperatureAndVents", true);
    // Both managed execution modes measure the evaluation and authoritative writes here.
    internal static readonly Stage LifecycleExposure = new Stage("Lifecycle.ThermalExposureAndEligibility", true);
    internal static readonly Stage LifecycleMaintenance = new Stage("Lifecycle.Maintenance", true);
    internal static readonly Stage LifecycleGrowthGate = new Stage("Lifecycle.GrowthAndReproductionEligibility", true);
    internal static readonly Stage LifecycleReproduction = new Stage("Lifecycle.ReproductionAndMutation", true);
    internal static readonly Stage DaughterPlacement = new Stage("Lifecycle.DaughterPlacement", true);
    internal static readonly Stage LifecycleDeath = new Stage("Lifecycle.DeathRecyclingAndCompaction", true);
    internal static readonly Stage ExperimentalFounders = new Stage("FounderLifecycle.Experimental");

    internal static readonly Stage PassiveIntegration = new Stage("PassiveMovement.Integration", true);
    internal static readonly Stage PassiveMapping = new Stage("PassiveMovement.SpatialMapping", true);
    internal static readonly Stage PassivePrepare = new Stage("PassiveMovement.Horizontal.Prepare");
    internal static readonly Stage PassiveDispatch = new Stage("PassiveMovement.Horizontal.Dispatch");
    internal static readonly Stage PassiveWait = new Stage("PassiveMovement.Horizontal.Wait");
    internal static readonly Stage PassiveApply = new Stage("PassiveMovement.Horizontal.Apply");
    internal static readonly Stage PassiveRadialValidation = new Stage("PassiveMovement.RadialPose.Validation", true);
    internal static readonly Stage PassiveRadialWritePose = new Stage("PassiveMovement.RadialPose.RadiusAndPosition", true);
    internal static readonly Stage ActiveIntegration = new Stage("ActiveMovement.Integration", true);
    internal static readonly Stage ActiveMapping = new Stage("ActiveMovement.SpatialMapping", true);
    internal static readonly Stage ActiveEntry = new Stage("ActiveMovement.EntryValidation", true);
    internal static readonly Stage ActivePose = new Stage("ActiveMovement.PosePublication", true);

    internal static readonly Stage DissolvedTransaction = new Stage("ReactionEvaluation.MeasuredTransaction", true);
    // Indexed by MetabolismType. Predation runs outside the dissolved-resource commit loop.
    internal static readonly Stage[] DissolvedCommits =
    {
        new Stage("ReactionEvaluation.Commit.SulfurChemosynthesis", true),
        new Stage("ReactionEvaluation.Commit.Hydrogenotrophy", true),
        new Stage("ReactionEvaluation.Commit.Photosynthesis", true),
        new Stage("ReactionEvaluation.Commit.Saprotrophy", true),
        default,
        new Stage("ReactionEvaluation.Commit.Fermentation", true),
        new Stage("ReactionEvaluation.Commit.Methanogenesis", true),
        new Stage("ReactionEvaluation.Commit.Methanotrophy", true)
    };

    internal static readonly Stage PredationPass = new Stage("Predation.Capture");
    internal static readonly Stage PredationIndexBuild = new Stage("Predation.IndexBuild");
    internal static readonly Stage PredationSearch = new Stage("Predation.CandidateSearch", true);
    internal static readonly Stage PredationResolution = new Stage("Predation.CaptureResolution", true);

    internal static readonly Stage TemperatureInputs = new Stage("Lifecycle.Attribution.TemperatureInputs", true);
    internal static readonly Stage TemperatureBackground = new Stage("Lifecycle.Attribution.TemperatureBackground", true);
    internal static readonly Stage TemperatureSlotProbe = new Stage("Lifecycle.Attribution.TemperatureSlotProbe", true);
    internal static readonly Stage TemperatureSlotMiss = new Stage("Lifecycle.Attribution.TemperatureSlotMiss", true);
    internal static readonly Stage TemperatureCoarseRead = new Stage("Lifecycle.Attribution.TemperatureCoarseRead", true);
    internal static readonly Stage VentTransform = new Stage("Lifecycle.Attribution.VentTransform", true);
    internal static readonly Stage VentInfluence = new Stage("Lifecycle.Attribution.VentInfluence", true);
    internal static readonly Stage ThermalEvaluate = new Stage("Lifecycle.Attribution.ThermalEvaluate", true);
    internal static readonly Stage ThermalPublish = new Stage("Lifecycle.Attribution.ThermalPublish", true);
    internal static readonly Stage MaintenanceArithmetic = new Stage("Lifecycle.Attribution.MaintenanceArithmetic", true);
    internal static readonly Stage AgeAndDivision = new Stage("Lifecycle.Attribution.AgeAndDivision", true);
    internal static readonly Stage LifecycleObservers = new Stage("Lifecycle.Attribution.Observers", true);
    internal static readonly Stage ColorPublication = new Stage("Lifecycle.Attribution.ColorPublication", true);
    internal static readonly Stage BeforeDivisionTrial = new Stage("Lifecycle.Attribution.BeforeDivisionTrial", true);
    internal static readonly Stage EmptyBoundary = new Stage("Lifecycle.Attribution.EmptyBoundary", true);

    private static readonly Stage[] LifecycleAttributionStages =
    {
        TemperatureInputs, TemperatureBackground, TemperatureSlotProbe, TemperatureSlotMiss, TemperatureCoarseRead,
        VentTransform, VentInfluence, ThermalEvaluate, ThermalPublish, MaintenanceArithmetic,
        AgeAndDivision, LifecycleObservers, ColorPublication, BeforeDivisionTrial, EmptyBoundary
    };
    internal static int LifecycleAttributionStageCount => LifecycleAttributionStages.Length;

    internal static readonly Stage[] RecordedStages = CreateRecordedStages();

    private static Stage[] CreateRecordedStages()
    {
        var stages = new List<Stage>
        {
            LifecycleTemperature, LifecycleExposure, LifecycleMaintenance, LifecycleGrowthGate,
            LifecycleReproduction, DaughterPlacement, LifecycleDeath, ExperimentalFounders,
            PassiveIntegration, PassiveMapping, ActiveIntegration, ActiveMapping, DissolvedTransaction,
            PredationPass, PredationIndexBuild, PredationSearch, PredationResolution
        };
        foreach (Stage commit in DissolvedCommits)
            if (commit.Name != null) stages.Add(commit);
        stages.Add(PassivePrepare);
        stages.Add(PassiveDispatch);
        stages.Add(PassiveWait);
        stages.Add(PassiveApply);
        stages.Add(PassiveRadialValidation);
        stages.Add(PassiveRadialWritePose);
        stages.Add(ActiveEntry);
        stages.Add(ActivePose);
        stages.AddRange(LifecycleAttributionStages);
        return stages.ToArray();
    }

    internal readonly struct Stage
    {
        internal readonly string Name;
        internal readonly bool Sampled;
        private readonly ProfilerMarker marker;

        internal Stage(string name, bool sampled = false)
        {
            Name = Prefix + name;
            Sampled = sampled;
            marker = new ProfilerMarker(Name);
        }

        internal ProfilerMarker.AutoScope Auto() => marker.Auto();
        internal Scope Measure(bool collect) => new Scope(marker, collect);
        internal void Begin() => marker.Begin();
        internal void End() => marker.End();
    }

    internal readonly struct Scope : IDisposable
    {
        private readonly ProfilerMarker marker;
        private readonly bool collect;

        internal Scope(ProfilerMarker marker, bool collect)
        {
            this.marker = marker;
            this.collect = collect;
            if (collect) marker.Begin();
        }

        public void Dispose()
        {
            if (collect) marker.End();
        }
    }
}

internal sealed class LifecycleAttributionCounters
{
    internal enum Counter
    {
        InvalidHabitat, InvalidWorldPosition, NonfiniteTemperature, GenericLookup, GenericVentSample, CoarseCacheHits,
        Optimal, BelowOptimum, AboveOptimum, InvalidThermalInputs, DamageDisabled, InvalidDuration,
        ColdTimerDisabled, HeatTimerDisabled, ColdStress, HeatStress, Recovery, InvalidTimers,
        PolicyRefresh, UnchangedPackedColor, DivisionTrials
    }

    internal static readonly string[] Columns = Array.ConvertAll(Enum.GetNames(typeof(Counter)),
        name => "lifecycle_attribution_" + name + "_sampled");

    internal readonly long[] Counts = new long[Columns.Length];
    internal void Record(Counter counter) => Counts[(int)counter]++;
}
