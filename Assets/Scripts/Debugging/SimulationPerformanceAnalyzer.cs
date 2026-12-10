using System;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Profiling;
using UnityEngine;

/// <summary>Observes completed rendered frames; never participates in simulation stepping.</summary>
[DefaultExecutionOrder(-32000)]
public sealed class SimulationPerformanceAnalyzer : MonoBehaviour
{
    internal static string BenchmarkExecutionContext => Application.isEditor ? "Editor PlayMode"
        : Application.platform == RuntimePlatform.WindowsPlayer ? "Windows test Player" : "Standalone test Player";
    internal const float MinimumSummaryIntervalSeconds = 1f;
    internal const float DefaultSummaryIntervalSeconds = 5f;

    // Parents and children remain separate detail columns. Aggregate only disjoint roots.
    private static readonly string[] MarkerNames =
    {
        "ReplicatorManager.Simulation", "ReplicatorManager.VisualSync", "ReplicatorManager.Telemetry",
        "GeodesicOceanResource.Update", "GeodesicTemperature.Update",
        "GeodesicBiology.ReactionEvaluation", "GeodesicBiology.CompetitionResolution",
        "GeodesicBiology.LifecycleReproduction", "GeodesicBiology.Movement", "GeodesicBiology.ActiveMovement",
        "GeodesicBiology.ActiveMovement.Sensing", "GeodesicOceanResource.Chemistry.Total",
        "GeodesicOceanResource.Transport", "GeodesicOceanResource.HorizontalMixing", "GeodesicOceanResource.VerticalMixing",
        "GeodesicOceanResource.Chemistry.CandidateRefresh", "GeodesicOceanResource.Chemistry.Scan",
        "GeodesicOceanResource.Chemistry.VisualMemoryDecay", "GeodesicOceanResource.RecurringDiagnostics",
        "GeodesicTemperature.Diagnostics", "GeodesicBiology.Telemetry", "ReplicatorManager.GeodesicDiagnostics",
        "GeodesicChemistryTelemetry.Update", "ReplicatorManager.Hud", "SimulationPerformanceAnalyzer.Sample",
        "GeodesicOceanFe2Visual.Update", "GeodesicOceanSedimentVisual.Update", "GeodesicBiology.FounderLifecycle",
        "GeodesicBiology.ReactionEvaluation.HabitatSampling", "GeodesicBiology.ReactionEvaluation.RequestBuild",
        "GeodesicBiology.ReactionEvaluation.DemandAggregation", "GeodesicBiology.ReactionEvaluation.AvailabilityResolution",
        "GeodesicBiology.ReactionEvaluation.ReactionCommit", "GeodesicBiology.ReactionEvaluation.AgentEnergyAndStores",
        "GeodesicBiology.PassiveMovement.WanderRefresh", "GeodesicBiology.PassiveMovement.KinematicsAndBoundary",
        "GeodesicBiology.PassiveMovement.VerticalEvents", "GeodesicBiology.PassiveMovement.VisualTarget",
        "ReplicatorSteeringSystem.HotLoop", "ReplicatorMetabolismSystem.HotLoop",
        "ReplicatorManager.PopulationStatePrepareForLocomotion", "ReplicatorMovementSystem.SyncFromPopulationState",
        "ReplicatorMovementSystem.CopyToCompanionObjects", "JobHandle.Complete",
        "GeodesicOceanResource.AbioticChemistry", "ReplicatorRenderSystem.RenderAgents",
        "GeodesicOceanTemperature.DiagnosticSnapshot", "VentVisualizer.LateUpdate",
        "ReplicatorManager.GeodesicControlSync",
        "GeodesicOceanResource.StagingClear", "GeodesicOceanResource.TransportCoefficients",
        "GeodesicOceanResource.Suspended.Total", "GeodesicOceanResource.Suspended.Mixing",
        "GeodesicOceanResource.Suspended.Clear", "GeodesicOceanResource.Suspended.CollectOutgoing",
        "GeodesicOceanResource.Suspended.StageIncoming", "GeodesicOceanResource.Suspended.Commit",
        "GeodesicOceanResource.Suspended.Settling", "GeodesicTemperature.TargetAndSurfaceResponse",
        "GeodesicTemperature.HorizontalDiffusion", "GeodesicTemperature.CommittedEvent",
        "GeodesicOceanTemperature.RelaxApproximateProfiles", "GeodesicOceanTemperature.SolveImplicitColumns",
        "GeodesicTemperature.ResponseCoefficients", "GeodesicBiology.ActiveMovement.Vertical"
    };
    private static readonly string[] AggregateNames =
    {
        "simulation_total", "biology_reactions_including_competition", "biology_lifecycle_and_founders",
        "passive_movement_including_visual_targets", "active_movement_including_sensing", "abiotic_chemistry",
        "ocean_transport_and_environment", "rendering_visual_sync", "telemetry_debugging", "measured_total"
    };
    private static readonly string[] MetabolismAverageColumns =
    {
        "hydrogenotrophy_avg", "sulfur_chemosynthesis_avg", "fermentation_avg", "photosynthesis_avg",
        "saprotrophy_avg", "methanogenesis_avg", "methanotrophy_avg", "predation_avg"
    };
    private static readonly ProfilerMarker SampleMarker = new ProfilerMarker("SimulationPerformanceAnalyzer.Sample");

    [Header("Sampling (real time)")]
    [SerializeField, Min(MinimumSummaryIntervalSeconds)] private float summaryIntervalSeconds = DefaultSummaryIntervalSeconds;
    [SerializeField, Min(128)] private int maximumFramesPerWindow = 32768;
    [SerializeField] private ReplicatorManager replicatorManager;
    [SerializeField] private GeodesicOceanResourceField resources;
    [SerializeField] private GeodesicAbioticChemistry chemistry;
    [Header("Output")]
    [SerializeField] private bool logSummaryToConsole;
    [SerializeField] private bool writeCsv;
    [SerializeField, Min(1)] private int flushCsvEveryNSamples = 1;
    [SerializeField] private string csvFileNamePrefix = "simulation_performance";
    [SerializeField] private bool appendTimestampToCsvFileName = true;
    [Header("Latest completed window")]
    [SerializeField, TextArea(3, 12)] private string latestSummary;
    [SerializeField] private string csvOutputPath;

    private MarkerRecorder[] markers;
    private ProfilerRecorder cpuFrameRecorder, gcRecorder;
    private double[] renderedFrames, cpuFrames, markerTotals, frameMarkers;
    private long[] detailedMarkerSamples;
    private long[] attributionPrevious, attributionPending, attributionWindow;
    private readonly double[] aggregates = new double[10];
    private StringBuilder csvBuffer;
    private readonly StringBuilder summary = new StringBuilder(2048);
    private FrameContext pending;
    private bool hasPending, hasClock;
    private int previousSteps, frames, cpuSamples, gcSamples, csvSamplesPending;
    private double previousSimulationTime, previousBoundary, windowSeconds, simulatedSeconds;
    private double nextReferenceRefresh;
    private long previousCandidates, previousProcessed, previousChemistryTicks;
    private ReplicatorManager.MetabolismPopulationCounts populationSum;
    private double speedSum, gcBytes, endSimulatedSeconds;
    private long steps, candidates, processed, chemistryTicks, activeNodesSum;
    private GeodesicBiologyRuntime.MovementWork previousMovement, movement;
    private GeodesicBiologyRuntime.PerformanceWork previousBiologyWork, biologyWork;
    private int endFrame;
    private bool csvFailed;
    private bool useNewCsvFile;
    private bool detailedGeodesicProfiling;
    private string captureOutputDirectory, captureOutputStem;
    private string benchmarkEnvironment, benchmarkTimestepPolicy;
    private int benchmarkFramesPerWindow;
    private bool benchmarkVisualProfile, benchmarkIncludeWork;
    private bool BenchmarkWorkCounters => benchmarkFramesPerWindow > 0 || benchmarkVisualProfile || benchmarkIncludeWork;
    private RenderProfile renderProfile;
    internal sealed class FrameTrace
    {
        internal readonly TraceFrame[] Frames;
        internal int Count { get; private set; }
        internal FrameTrace(int capacity) => Frames = new TraceFrame[capacity];

        internal void Add(int currentFrame, in TraceFrame completed)
        {
            if (completed.frame == currentFrame - 1 && Count < Frames.Length)
                Frames[Count++] = completed;
        }
    }

    [Serializable]
    internal struct TraceFrame
    {
        public int frame, steps, mode;
        public bool mainAvailable, gcAvailable;
        public double wallMs, mainMs, visualMs, rendererMs, simulationMs, activeMs, lifecycleMs, reactionMs, environmentMs, hudMs;
        public double age, simulatedSeconds, thermalSeconds;
        public long gcBytes, passive, amoeboid, flagellar, anchored, integrations, births, deaths, searches, captures;
        public long chemistry, transport, optimized, considered, records, batches, horizontalDue, horizontalProcessed, burstBatches, horizontalFallbacks;
        public long population, hydrogenotrophy, photosynthesis, methanotrophy;
    }

    internal FrameTrace BenchmarkTrace { get; set; }
    internal double LastFlagellarPerStep => pending.Steps > 0 ? (double)pending.Movement.FlagellarSteps / pending.Steps : 0d;
    private ReplicatorRenderSystem.RenderWork preparationWork;
    private GeodesicSurfaceTemperatureField benchmarkTemperature;
    private long endTransportTicks;
    private double endThermalSeconds;
    private double windowStartBoundary;

    internal readonly struct CompletedWindow
    {
        public readonly int Number;
        public readonly double RealStart, RealSeconds, SimulatedStart, SimulatedEnd;

        public CompletedWindow(int number, double realStart, double realSeconds, double simulatedStart, double simulatedEnd)
        {
            Number = number;
            RealStart = realStart;
            RealSeconds = realSeconds;
            SimulatedStart = simulatedStart;
            SimulatedEnd = simulatedEnd;
        }
    }

    public string CsvOutputPath => csvOutputPath;
    public string LatestSummary => latestSummary;
    internal string ActiveCsvOutputPath => isActiveAndEnabled && !csvFailed ? csvOutputPath : null;
    internal bool DetailedGeodesicProfilingActive => detailedGeodesicProfiling && isActiveAndEnabled;
    internal bool BenchmarkWorkCountersActive => BenchmarkWorkCounters && isActiveAndEnabled;
    internal bool RenderBatchProfilingActive => renderProfile != null && isActiveAndEnabled;
    internal bool CsvWriteFailed => csvFailed;
    internal CompletedWindow LatestCompletedWindow { get; private set; }
    internal double CaptureStartRealTime { get; private set; }

    internal static float NormalizeSummaryInterval(float seconds) =>
        float.IsFinite(seconds) ? Mathf.Max(MinimumSummaryIntervalSeconds, seconds) : DefaultSummaryIntervalSeconds;

    internal static bool IsValidGpuFrameTime(double milliseconds, double applicationUptimeSeconds) =>
        milliseconds > 0d && milliseconds <= applicationUptimeSeconds * 1000d;

    internal void BeginCapture(bool writeCsv, bool logSummaryToConsole, float intervalSeconds, bool appendTimestamp,
        bool detailedGeodesicProfiling = false, string outputDirectory = null, string outputStem = null,
        int framesPerWindow = 0, string environment = null, string timestepPolicy = null, bool visualProfile = false,
        bool includeBenchmarkWork = false)
    {
        enabled = false;
        this.writeCsv = writeCsv;
        this.logSummaryToConsole = logSummaryToConsole;
        summaryIntervalSeconds = NormalizeSummaryInterval(intervalSeconds);
        appendTimestampToCsvFileName = appendTimestamp;
        this.detailedGeodesicProfiling = detailedGeodesicProfiling;
        captureOutputDirectory = outputDirectory;
        captureOutputStem = outputStem;
        benchmarkFramesPerWindow = framesPerWindow;
        benchmarkEnvironment = environment;
        benchmarkTimestepPolicy = timestepPolicy;
        benchmarkVisualProfile = visualProfile;
        benchmarkIncludeWork = includeBenchmarkWork;
        useNewCsvFile = true;
        enabled = true;
    }

    private void OnEnable()
    {
        latestSummary = null;
        csvOutputPath = null;
        LatestCompletedWindow = default;
        CaptureStartRealTime = Time.realtimeSinceStartupAsDouble;
#if !ENABLE_PROFILER
        Debug.LogWarning("[SimulationPerformanceAnalyzer] CPU markers require the Unity Editor or a Development Build. Analyzer disabled.", this);
        enabled = false;
#else
        ResolveReferences();
        benchmarkTemperature = BenchmarkWorkCounters && resources != null ? resources.GetComponent<GeodesicSurfaceTemperatureField>() : null;
        if (benchmarkVisualProfile && detailedGeodesicProfiling) renderProfile = new RenderProfile();
        int capacity = benchmarkFramesPerWindow > 0 ? benchmarkFramesPerWindow : Mathf.Max(128, maximumFramesPerWindow);
        renderedFrames = new double[capacity]; cpuFrames = new double[capacity];
        int detailCount = detailedGeodesicProfiling ? GeodesicPerformanceMarkers.RecordedStages.Length : 0;
        markers = new MarkerRecorder[MarkerNames.Length + detailCount];
        markerTotals = new double[markers.Length]; frameMarkers = new double[MarkerNames.Length];
        detailedMarkerSamples = detailedGeodesicProfiling ? new long[detailCount] : null;
        int attributionCount = LifecycleAttributionCounters.Columns.Length;
        attributionPrevious = detailedGeodesicProfiling ? new long[attributionCount] : null;
        attributionPending = detailedGeodesicProfiling ? new long[attributionCount] : null;
        attributionWindow = detailedGeodesicProfiling ? new long[attributionCount] : null;
        for (int i = 0; i < MarkerNames.Length; i++)
        {
            // Register custom markers even before their owning runtime initializes.
            if (MarkerNames[i] != "JobHandle.Complete") _ = new ProfilerMarker(MarkerNames[i]);
            markers[i] = new MarkerRecorder(MarkerNames[i]);
        }
        for (int i = 0; i < detailCount; i++)
            markers[MarkerNames.Length + i] = new MarkerRecorder(GeodesicPerformanceMarkers.RecordedStages[i].Name);
        cpuFrameRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1,
            ProfilerRecorderOptions.Default | ProfilerRecorderOptions.CollectOnlyOnCurrentThread);
        gcRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
        previousBoundary = Time.realtimeSinceStartupAsDouble;
        hasPending = hasClock = csvFailed = false;
        ClearWindow();
        if (writeCsv) InitializeCsv();
#endif
    }

    private void Update()
    {
        using (SampleMarker.Auto())
        {
            double now = Time.realtimeSinceStartupAsDouble;
            // Frame-end recorder values belong to the previous LateUpdate's state.
            if (hasPending && pending.Frame == Time.frameCount - 1)
            {
                if (frames == 0) windowStartBoundary = previousBoundary;
                double elapsed = Math.Max(0d, now - previousBoundary);
                renderedFrames[frames] = elapsed * 1000d;
                windowSeconds += elapsed;
                endFrame = pending.Frame;
                endSimulatedSeconds = pending.AbsoluteSimulatedSeconds;
                endTransportTicks = pending.TransportTicks;
                endThermalSeconds = pending.ThermalSeconds;
                populationSum.Add(pending.Population);
                speedSum += pending.Speed;
                steps += pending.Steps; simulatedSeconds += pending.SimulatedSeconds;
                activeNodesSum += pending.ActiveNodes;
                candidates += pending.Candidates; processed += pending.Processed; chemistryTicks += pending.ChemistryTicks;
                movement.AddSince(pending.Movement, default);
                biologyWork.AddSince(pending.BiologyWork, default);
                if (attributionWindow != null)
                    for (int i = 0; i < attributionWindow.Length; i++)
                        attributionWindow[i] += attributionPending[i];
                if (cpuFrameRecorder.Valid && cpuFrameRecorder.Count > 0)
                    cpuFrames[cpuSamples++] = cpuFrameRecorder.LastValue * 1e-6d;
                if (gcRecorder.Valid && gcRecorder.Count > 0) { gcBytes += gcRecorder.LastValue; gcSamples++; }
                for (int i = 0; i < MarkerNames.Length; i++)
                {
                    frameMarkers[i] = markers[i].ReadMilliseconds();
                    markerTotals[i] += frameMarkers[i];
                }
                for (int i = MarkerNames.Length; i < markers.Length; i++)
                {
                    markerTotals[i] += markers[i].ReadMilliseconds(out long samples);
                    detailedMarkerSamples[i - MarkerNames.Length] += samples;
                }
                AccumulateAggregates(frameMarkers, aggregates);
                if (BenchmarkTrace != null) RecordTraceFrame(elapsed);
                preparationWork.Add(pending.RenderWork);
                renderProfile?.Sample();
                frames++;
                if (frames == renderedFrames.Length || (benchmarkFramesPerWindow == 0 && windowSeconds >= NormalizeSummaryInterval(summaryIntervalSeconds)))
                {
                    if (BenchmarkTrace == null)
                    {
                        PublishWindow(benchmarkFramesPerWindow == 0 && frames == renderedFrames.Length);
                        LatestCompletedWindow = new CompletedWindow(LatestCompletedWindow.Number + 1, windowStartBoundary,
                            windowSeconds, endSimulatedSeconds - simulatedSeconds, endSimulatedSeconds);
                    }
                    ClearWindow();
                }
            }
            // Clear completed samples before simulation Update so intermittent markers
            // cannot repeat their last active frame's value on an idle frame.
            for (int i = 0; i < markers.Length; i++) markers[i].Reset();
            renderProfile?.AdvanceFrame();
            previousBoundary = now;
            hasPending = false;
        }
    }

    private void RecordTraceFrame(double elapsed)
    {
        var m = pending.Movement;
        var b = pending.BiologyWork;
        var r = pending.RenderWork;
        bool main = cpuFrameRecorder.Valid && cpuFrameRecorder.Count > 0;
        bool gc = gcRecorder.Valid && gcRecorder.Count > 0;
        BenchmarkTrace.Add(Time.frameCount, new TraceFrame
        {
            frame = pending.Frame, mode = pending.PreparationMode, steps = pending.Steps, population = pending.Population.Total,
            hydrogenotrophy = pending.Population.Hydrogenotrophy, photosynthesis = pending.Population.Photosynthesis,
            methanotrophy = pending.Population.Methanotrophy,
            wallMs = elapsed * 1000d, mainAvailable = main, mainMs = main ? cpuFrameRecorder.LastValue * 1e-6d : 0d,
            gcAvailable = gc, gcBytes = gc ? gcRecorder.LastValue : 0L,
            visualMs = frameMarkers[1], rendererMs = frameMarkers[45], activeMs = frameMarkers[9],
            simulationMs = frameMarkers[0] + frameMarkers[3] + frameMarkers[4],
            lifecycleMs = frameMarkers[7], reactionMs = frameMarkers[5], environmentMs = frameMarkers[3] + frameMarkers[4], hudMs = frameMarkers[23],
            age = pending.AbsoluteSimulatedSeconds, simulatedSeconds = pending.SimulatedSeconds,
            thermalSeconds = pending.ThermalSeconds, chemistry = pending.ChemistryTicks, transport = pending.TransportTicks,
            passive = m.PassiveSteps, amoeboid = m.AmoeboidSteps, flagellar = m.FlagellarSteps, anchored = m.AnchoredSteps,
            integrations = m.IntegrationSteps, births = b.Births, deaths = b.Deaths, searches = b.PreySearches, captures = b.PreyCaptures,
            optimized = r.OptimizedPassives, considered = r.Organisms, records = r.Records, batches = r.Batches,
            horizontalDue = m.PassiveHorizontal.DueInputs, horizontalProcessed = m.PassiveHorizontal.ProcessedInputs,
            burstBatches = m.PassiveHorizontal.BurstParallelBatches,
            horizontalFallbacks = m.PassiveHorizontal.ReferenceFallbackBatches + m.PassiveHorizontal.StagedFallbackBatches
        });
    }

    private void LateUpdate()
    {
        using (SampleMarker.Auto())
        {
            if ((replicatorManager == null || resources == null || chemistry == null)
                && Time.realtimeSinceStartupAsDouble >= nextReferenceRefresh)
                ResolveReferences();
            int currentSteps = replicatorManager != null ? replicatorManager.SimulationStepCount : 0;
            double currentTime = replicatorManager != null ? replicatorManager.SimulationTimeSeconds : 0d;
            long currentCandidates = chemistry != null ? chemistry.TotalPerformanceCandidates : 0;
            long currentProcessed = chemistry != null ? chemistry.TotalPerformanceNodesProcessed : 0;
            long currentTicks = chemistry != null ? chemistry.ChemistryTicks : 0;
            var currentMovement = replicatorManager != null ? replicatorManager.GeodesicMovementPerformance : default;
            var currentBiologyWork = replicatorManager != null ? replicatorManager.GeodesicPerformanceWork : default;
            var movementDelta = default(GeodesicBiologyRuntime.MovementWork);
            var biologyDelta = default(GeodesicBiologyRuntime.PerformanceWork);
            if (hasClock && currentSteps >= previousSteps)
            {
                movementDelta.AddSince(currentMovement, previousMovement);
                biologyDelta.AddSince(currentBiologyWork, previousBiologyWork);
            }
            if (attributionPending != null)
            {
                var totals = replicatorManager != null ? replicatorManager.GeodesicLifecycleAttributionTotals : null;
                bool collect = hasClock && currentSteps >= previousSteps;
                for (int i = 0; i < attributionPending.Length; i++)
                {
                    long current = totals?[i] ?? 0;
                    attributionPending[i] = collect ? Math.Max(0L, current - attributionPrevious[i]) : 0L;
                    attributionPrevious[i] = current;
                }
            }
            pending = new FrameContext
            {
                Frame = Time.frameCount,
                Population = replicatorManager != null ? replicatorManager.MetabolismCounts : default,
                Speed = replicatorManager != null ? replicatorManager.SimulationSpeedMultiplier : 0f,
                Steps = hasClock ? Math.Max(0, currentSteps - previousSteps) : 0,
                SimulatedSeconds = hasClock ? Math.Max(0d, currentTime - previousSimulationTime) : 0d,
                AbsoluteSimulatedSeconds = currentTime,
                TransportTicks = BenchmarkWorkCounters && resources != null ? resources.CompletedTransportTicks : 0,
                ThermalSeconds = benchmarkTemperature != null ? benchmarkTemperature.TotalSimulationSecondsConsumedByThermalTicks : 0,
                ActiveNodes = resources != null && resources.IsInitialized ? resources.ActiveNodeCount : 0,
                Candidates = hasClock ? Math.Max(0L, currentCandidates - previousCandidates) : 0L,
                Processed = hasClock ? Math.Max(0L, currentProcessed - previousProcessed) : 0L,
                ChemistryTicks = hasClock ? Math.Max(0L, currentTicks - previousChemistryTicks) : 0L,
                Movement = movementDelta,
                BiologyWork = biologyDelta,
                RenderWork = replicatorManager != null ? replicatorManager.TakeRenderWork() : default,
                PreparationMode = BenchmarkTrace != null && replicatorManager != null ? (int)replicatorManager.VisualPreparationMode : 0
            };
            previousSteps = currentSteps; previousSimulationTime = currentTime;
            previousCandidates = currentCandidates; previousProcessed = currentProcessed; previousChemistryTicks = currentTicks;
            previousMovement = currentMovement;
            previousBiologyWork = currentBiologyWork;
            hasPending = hasClock; // Discard the first partial frame after enabling.
            hasClock = true;
        }
    }

    private void ResolveReferences()
    {
        ReplicatorManager oldManager = replicatorManager;
        GeodesicAbioticChemistry oldChemistry = chemistry;
        if (replicatorManager == null) replicatorManager = FindFirstObjectByType<ReplicatorManager>();
        if (resources == null) resources = FindFirstObjectByType<GeodesicOceanResourceField>();
        if (chemistry == null) chemistry = FindFirstObjectByType<GeodesicAbioticChemistry>();
        if (!ReferenceEquals(oldManager, replicatorManager) || !ReferenceEquals(oldChemistry, chemistry)) hasClock = false;
        nextReferenceRefresh = Time.realtimeSinceStartupAsDouble + NormalizeSummaryInterval(summaryIntervalSeconds);
    }

    /// <summary>Input order is MarkerNames. Inclusive details never get blindly summed.</summary>
    public static void AccumulateAggregates(double[] m, double[] totals)
    {
        double internalTelemetry = m[18] + m[19] + m[20] + m[21] + m[46];
        double outsideTelemetry = m[2] + m[22] + m[23] + m[24];
        double simulation = m[0] + m[3] + m[4];
        double rendering = m[1] + m[25] + m[26] + m[47];
        totals[0] += simulation;
        totals[1] += m[5]; // Includes competition and commits.
        totals[2] += m[7] + m[27];
        totals[3] += Math.Max(0d, m[8] - m[9]);
        totals[4] += m[9]; // Includes sensing.
        totals[5] += m[11];
        totals[6] += Math.Max(0d, m[3] + m[4] - m[11] - m[18] - m[19] - m[46]);
        totals[7] += rendering;
        totals[8] += internalTelemetry + outsideTelemetry;
        totals[9] += simulation + rendering + outsideTelemetry;
    }

    private void PublishWindow(bool capacityReached)
    {
        double averageFrame = windowSeconds * 1000d / frames;
        double averagePopulation = (double)populationSum.Total / frames;
        double p95 = Percentile95(renderedFrames, frames);
        double cpuTotal = 0d;
        for (int i = 0; i < cpuSamples; i++) cpuTotal += cpuFrames[i];
        double cpuP95 = Percentile95(cpuFrames, cpuSamples);
        var thermalMode = replicatorManager != null ? replicatorManager.GeodesicLifecycleThermalMode : null;
        string thermalModeName = thermalMode?.ToString() ?? "n/a";
        double thermalSetupMilliseconds = thermalMode.HasValue
            ? replicatorManager.GeodesicLifecycleThermalLookupSetupMilliseconds : 0d;
        string thermalExecutionName = (replicatorManager != null ? replicatorManager.GeodesicLifecycleThermalExecutionMode : null) switch
        {
            LifecycleThermalExecutionMode.ReferenceManaged => nameof(LifecycleThermalExecutionMode.ReferenceManaged),
            LifecycleThermalExecutionMode.OptimizedManaged => nameof(LifecycleThermalExecutionMode.OptimizedManaged),
            _ => "n/a"
        };
        var thermalWork = biologyWork.LifecycleThermal;
        var passiveCapture = replicatorManager != null ? replicatorManager.GeodesicPassiveMovementCapture : null;
        var passiveWork = movement.PassiveHorizontal;
        string passiveModeName = passiveCapture?.Options.Mode switch
        {
            PassiveMovementExecutionMode.ReferenceManaged => nameof(PassiveMovementExecutionMode.ReferenceManaged),
            PassiveMovementExecutionMode.StagedManaged => nameof(PassiveMovementExecutionMode.StagedManaged),
            PassiveMovementExecutionMode.BurstSequential => nameof(PassiveMovementExecutionMode.BurstSequential),
            PassiveMovementExecutionMode.BurstParallel => nameof(PassiveMovementExecutionMode.BurstParallel),
            _ => "n/a"
        };
        summary.Clear().Append("[SimulationPerformanceAnalyzer] frames=").Append(frames);
        summary.Append(" real_s="); AppendNumber(summary, windowSeconds);
        summary.Append(" FPS="); AppendNumber(summary, frames / windowSeconds);
        summary.Append(" frame_avg/p95_ms="); AppendNumber(summary, averageFrame); summary.Append('/'); AppendNumber(summary, p95);
        summary.Append(" CPU_MainThread_avg/p95_ms="); AppendOptional(summary, cpuTotal, cpuSamples); summary.Append('/'); AppendOptional(summary, cpuP95, cpuSamples > 0 ? 1 : 0);
        summary.Append(" end_simulated_seconds="); AppendNumber(summary, endSimulatedSeconds, "R");
        summary.Append(" population_avg="); AppendNumber(summary, averagePopulation, "R");
        AppendMetabolismAverages(summary, includeNames: true);
        summary.Append(" requested_speed_avg="); AppendNumber(summary, speedSum / frames);
        summary.Append(" steps=").Append(steps).Append(" simulated_s_per_real_s="); AppendNumber(summary, simulatedSeconds / windowSeconds);
        summary.Append(" GC_B_per_frame="); AppendOptional(summary, gcBytes, gcSamples);
        summary.Append(" active_nodes_avg="); AppendNumber(summary, (double)activeNodesSum / frames);
        summary.Append(" chemistry_candidates/processed/ticks=").Append(candidates).Append('/').Append(processed).Append('/').Append(chemistryTicks);
        summary.Append(" locomotion_P/A/F/X_avg=");
        AppendOptional(summary, movement.PassiveSteps, steps); summary.Append('/');
        AppendOptional(summary, movement.AmoeboidSteps, steps); summary.Append('/');
        AppendOptional(summary, movement.FlagellarSteps, steps); summary.Append('/');
        AppendOptional(summary, movement.AnchoredSteps, steps);
        summary.Append(" active_us_per_organism_step="); AppendOptional(summary, aggregates[4] * 1000d, movement.ActiveSteps);
        summary.Append(" active_integrations/senses/crossings=").Append(movement.IntegrationSteps)
            .Append('/').Append(movement.Senses).Append('/').Append(movement.CellCrossings);
        for (int i = 0; i < aggregates.Length; i++) { summary.Append(' ').Append(AggregateNames[i]).Append("_ms="); AppendNumber(summary, aggregates[i] / frames); }
        summary.Append(" simulation_cpu_ms_per_step="); AppendOptional(summary, aggregates[0], steps);
        summary.Append(" lifecycle_births/deaths=").Append(biologyWork.Births).Append('/').Append(biologyWork.Deaths);
        summary.Append(" lifecycle_thermal_sampling_mode=").Append(thermalModeName);
        summary.Append(" lifecycle_thermal_execution_mode=").Append(thermalExecutionName);
        summary.Append(" passive_movement_execution_mode=").Append(passiveModeName);
        if (passiveCapture.HasValue)
            summary.Append(" passive_batches_reference/staged/burst_sequential/burst_parallel=")
                .Append(passiveWork.ReferenceBatches).Append('/').Append(passiveWork.StagedBatches).Append('/')
                .Append(passiveWork.BurstSequentialBatches).Append('/').Append(passiveWork.BurstParallelBatches)
                .Append(" passive_fallback_reference/staged=").Append(passiveWork.ReferenceFallbackBatches).Append('/')
                .Append(passiveWork.StagedFallbackBatches);
        if (thermalMode.HasValue)
        {
            summary.Append(" lifecycle_thermal_lookup_setup_ms=");
            AppendNumber(summary, thermalSetupMilliseconds);
        }
        if (detailedGeodesicProfiling)
        {
            summary.Append(" detailed_slot_stride=").Append(GeodesicPerformanceMarkers.SlotSampleStride);
            summary.Append(" prey_searches/candidates/attempts/captures=").Append(biologyWork.PreySearches)
                .Append('/').Append(biologyWork.PreyCandidates).Append('/').Append(biologyWork.CaptureAttempts)
                .Append('/').Append(biologyWork.PreyCaptures);
            summary.Append(" thermal_sampled_hits/misses/key_invalidations/candidates/evaluations=")
                .Append(thermalWork.CacheHits).Append('/').Append(thermalWork.CacheMisses).Append('/')
                .Append(thermalWork.CacheKeyInvalidations).Append('/').Append(thermalWork.Candidates)
                .Append('/').Append(thermalWork.InfluenceEvaluations);
            if (thermalMode.HasValue)
                summary.Append(" thermal_lifecycle_evaluated/captured_prey_bypassed=")
                    .Append(thermalWork.Evaluated).Append('/').Append(thermalWork.CapturedPreyBypassed);
            AppendDetailedTimings(summary, csv: false);
        }
        if (capacityReached) summary.Append(" window_capacity_reached=true");
        latestSummary = summary.ToString();
        if (logSummaryToConsole) Debug.Log(latestSummary, this);
        if (writeCsv && !csvFailed)
        {
            if (string.IsNullOrEmpty(csvOutputPath)) InitializeCsv();
            if (csvFailed) return;
            csvBuffer.Append(endFrame).Append(',').Append(frames).Append(',');
            AppendCsvNumber(windowSeconds); AppendCsvNumber(frames / windowSeconds);
            AppendCsvNumber(averageFrame); AppendCsvNumber(p95);
            AppendCsvOptional(cpuTotal, cpuSamples); AppendCsvOptional(cpuP95, cpuSamples > 0 ? 1 : 0);
            csvBuffer.Append(cpuSamples).Append(','); AppendCsvOptional(gcBytes, gcSamples); csvBuffer.Append(gcSamples).Append(',');
            AppendCsvNumber(averagePopulation, "R");
            AppendCsvNumber(speedSum / frames);
            csvBuffer.Append(steps).Append(','); AppendCsvNumber((double)steps / frames);
            AppendCsvNumber(simulatedSeconds); AppendCsvNumber(simulatedSeconds / windowSeconds);
            AppendCsvNumber((double)activeNodesSum / frames);
            csvBuffer.Append(candidates).Append(',').Append(processed).Append(',').Append(chemistryTicks).Append(',').Append(capacityReached ? 1 : 0);
            for (int i = 0; i < aggregates.Length; i++) { csvBuffer.Append(','); AppendNumber(csvBuffer, aggregates[i] / frames); }
            for (int i = 0; i < MarkerNames.Length; i++)
            {
                csvBuffer.Append(',');
                if (markers[i].Valid) AppendNumber(csvBuffer, markerTotals[i] / frames); else csvBuffer.Append("n/a");
            }
            csvBuffer.Append(',');
            AppendCsvOptional(movement.PassiveSteps, steps);
            AppendCsvOptional(movement.AmoeboidSteps, steps);
            AppendCsvOptional(movement.FlagellarSteps, steps);
            AppendCsvOptional(movement.AnchoredSteps, steps);
            AppendCsvOptional(aggregates[4] * 1000d, movement.ActiveSteps);
            csvBuffer.Append(movement.ActiveSteps).Append(',').Append(movement.IntegrationSteps).Append(',')
                .Append(movement.Senses).Append(',').Append(movement.HabitatObservations).Append(',')
                .Append(movement.BoundarySearches).Append(',').Append(movement.NeighborEvaluations).Append(',')
                .Append(movement.CellCrossings).Append(',').Append(movement.VerticalTrials);
            csvBuffer.Append(',');
            AppendNumber(csvBuffer, endSimulatedSeconds, "R");
            AppendMetabolismAverages(csvBuffer, includeNames: false);
            csvBuffer.Append(','); AppendCsvOptional(aggregates[0], steps);
            csvBuffer.Append(biologyWork.Births).Append(',').Append(biologyWork.Deaths).Append(',');
            csvBuffer.Append(detailedGeodesicProfiling ? GeodesicPerformanceMarkers.SlotSampleStride : 0);
            if (detailedGeodesicProfiling)
                csvBuffer.Append(',').Append(biologyWork.PreySearches).Append(',').Append(biologyWork.PreyCandidates)
                    .Append(',').Append(biologyWork.CaptureAttempts).Append(',').Append(biologyWork.PreyCaptures);
            else
                csvBuffer.Append(",n/a,n/a,n/a,n/a");
            int activeStageEnd = GeodesicPerformanceMarkers.RecordedStages.Length - GeodesicPerformanceMarkers.LifecycleAttributionStageCount;
            int passiveStageEnd = activeStageEnd - GeodesicPerformanceMarkers.ActiveMovementExperimentStageCount;
            int legacyStageCount = passiveStageEnd - GeodesicPerformanceMarkers.PassiveMovementExperimentStageCount;
            AppendDetailedTimings(csvBuffer, csv: true, endStage: legacyStageCount);
            csvBuffer.Append(',').Append(thermalModeName).Append(',');
            if (thermalMode.HasValue) AppendNumber(csvBuffer, thermalSetupMilliseconds); else csvBuffer.Append("n/a");
            if (detailedGeodesicProfiling)
                csvBuffer.Append(',').Append(thermalWork.CacheHits).Append(',').Append(thermalWork.CacheMisses)
                    .Append(',').Append(thermalWork.CacheKeyInvalidations).Append(',').Append(thermalWork.Candidates)
                    .Append(',').Append(thermalWork.InfluenceEvaluations);
            else
                csvBuffer.Append(",n/a,n/a,n/a,n/a,n/a");
            csvBuffer.Append(',').Append(thermalExecutionName);
            if (detailedGeodesicProfiling && thermalMode.HasValue)
                csvBuffer.Append(',').Append(thermalWork.Evaluated).Append(',').Append(thermalWork.CapturedPreyBypassed);
            else
                csvBuffer.Append(",n/a,n/a");
            AppendPassiveMovementCsv(passiveModeName, passiveCapture, passiveWork);
            AppendDetailedTimings(csvBuffer, csv: true, firstStage: legacyStageCount, endStage: passiveStageEnd);
            var radialPose = replicatorManager != null ? replicatorManager.GeodesicPassiveRadialPoseMode : null;
            string radialPoseName = radialPose switch
            {
                PassiveRadialPoseExecutionMode.ReferenceManaged => nameof(PassiveRadialPoseExecutionMode.ReferenceManaged),
                PassiveRadialPoseExecutionMode.OptimizedManaged => nameof(PassiveRadialPoseExecutionMode.OptimizedManaged),
                _ => "n/a"
            };
            csvBuffer.Append(',').Append(radialPoseName);
            if (radialPose.HasValue && detailedGeodesicProfiling)
                csvBuffer.Append(',').Append(movement.PassiveRadialFastPaths + movement.PassiveRadialFullPaths)
                    .Append(',').Append(movement.PassiveRadialFastPaths).Append(',').Append(movement.PassiveRadialFullPaths)
                    .Append(',').Append(movement.PassiveRadialRepairs);
            else
                csvBuffer.Append(",n/a,n/a,n/a,n/a");
            if (benchmarkEnvironment != null)
                csvBuffer.Append(',').Append(benchmarkEnvironment).Append(',').Append(benchmarkTimestepPolicy);
            if (BenchmarkWorkCounters)
            {
                csvBuffer.Append(',').Append(endTransportTicks).Append(',');
                AppendNumber(csvBuffer, endThermalSeconds, "R");
            }
            var activeMode = replicatorManager != null ? replicatorManager.GeodesicActiveMovementMode : null;
            string activeActual = movement.ActiveOptimizedSlots > 0
                ? movement.ActiveReferenceSlots > 0 ? "MixedManaged" : nameof(ActiveMovementExecutionMode.OptimizedManaged)
                : movement.ActiveReferenceSlots > 0 ? nameof(ActiveMovementExecutionMode.ReferenceManaged) : "n/a";
            csvBuffer.Append(',').Append(activeMode?.ToString() ?? "n/a").Append(',').Append(activeActual)
                .Append(',').Append(movement.ActiveReferenceSlots).Append(',').Append(movement.ActiveOptimizedSlots)
                .Append(',').Append(movement.ActiveCallbackFallbacks).Append(',').Append(movement.ActiveExceptionalFallbacks)
                .Append(',').Append(movement.ActiveVerticalArrivals).Append(',').Append(movement.ActiveDepthRejections);
            if (detailedGeodesicProfiling)
                csvBuffer.Append(',').Append(movement.ActiveEntryRepairs).Append(',').Append(movement.ActiveZeroSubstepSlots)
                    .Append(',').Append(movement.ActiveSingleSubstepSlots).Append(',').Append(movement.ActiveMultiSubstepSlots);
            else
                csvBuffer.Append(",n/a,n/a,n/a,n/a");
            AppendDetailedTimings(csvBuffer, csv: true, firstStage: passiveStageEnd);
            for (int i = 0; i < LifecycleAttributionCounters.Columns.Length; i++)
            {
                csvBuffer.Append(',');
                if (attributionWindow != null && thermalMode.HasValue) csvBuffer.Append(attributionWindow[i]);
                else csvBuffer.Append("n/a");
            }
            if (BenchmarkWorkCounters)
                csvBuffer.Append(',').Append(thermalWork.Evaluated).Append(',').Append(thermalWork.CapturedPreyBypassed)
                    .Append(',').Append(biologyWork.PreySearches).Append(',').Append(biologyWork.PreyCandidates)
                    .Append(',').Append(biologyWork.CaptureAttempts).Append(',').Append(biologyWork.PreyCaptures);
            if (benchmarkVisualProfile)
            {
                if (renderProfile != null) renderProfile.AppendCsv(csvBuffer, frames, preparationWork);
                else foreach (string column in RenderProfile.Columns) csvBuffer.Append(",n/a");
            }
            csvBuffer.Append(',').Append(replicatorManager != null ? replicatorManager.VisualPreparationMode.ToString() : "n/a");
            string preparationActual = preparationWork.OptimizedPassives > 0
                ? nameof(VisualPreparationExecutionMode.OptimizedManaged)
                : preparationWork.Organisms > 0 ? nameof(VisualPreparationExecutionMode.ReferenceManaged) : "n/a";
            csvBuffer.Append(',').Append(preparationActual).Append(',').Append(preparationWork.Organisms)
                .Append(',').Append(preparationWork.OptimizedPassives).Append(',').Append(preparationWork.Organisms - preparationWork.OptimizedPassives)
                .Append(',').Append(preparationWork.PassiveFallbacks).Append(',').Append(preparationWork.Records)
                .Append(',').Append(preparationWork.Batches).Append(',').Append(preparationWork.GrowthUpdates)
                .Append(',').Append(preparationWork.Dividing).Append(',').Append(preparationWork.Corrections);
            if (benchmarkEnvironment != null)
                csvBuffer.Append(',').Append(BenchmarkExecutionContext).Append(',').Append(detailedGeodesicProfiling ? "Detailed" : "Basic");
            csvBuffer.AppendLine();
            if (++csvSamplesPending >= (captureOutputDirectory == null ? Math.Max(1, flushCsvEveryNSamples) : 1)) FlushCsvBuffer();
        }
    }

    private static string DetailTimingSuffix(GeodesicPerformanceMarkers.Stage stage) =>
        stage.Sampled ? "_estimated_avg_ms" : "_avg_ms";

    private void AppendPassiveMovementCsv(string mode, GeodesicBiologyRuntime.PassiveMovementCapture? capture,
        in GeodesicBiologyRuntime.PassiveHorizontalWork work)
    {
        csvBuffer.Append(',').Append(mode);
        if (capture.HasValue)
        {
            var data = capture.Value;
            csvBuffer.Append(',').Append(data.Options.BatchSize).Append(',').Append(data.Options.MinimumNativeCount)
                .Append(',').Append(work.ReferenceBatches).Append(',').Append(work.StagedBatches)
                .Append(',').Append(work.BurstSequentialBatches).Append(',').Append(work.BurstParallelBatches)
                .Append(',').Append(work.ReferenceFallbackBatches).Append(',').Append(work.StagedFallbackBatches)
                .Append(',').Append(work.DueInputs).Append(',').Append(work.ProcessedInputs)
                .Append(',').Append(data.Capacity).Append(',').Append(data.NativeStagingBytes)
                .Append(',').Append(data.SlotMapBytes).Append(',').Append(data.WorldMirrorBytes).Append(',');
            if (data.WorldMirrorBytes > 0) AppendNumber(csvBuffer, data.WorldSetupMs); else csvBuffer.Append("n/a");
            csvBuffer.Append(',');
            if (data.FirstNativeDispatchMs.HasValue) AppendNumber(csvBuffer, data.FirstNativeDispatchMs.Value);
            else csvBuffer.Append("n/a");
        }
        else
            csvBuffer.Append(",n/a,n/a,n/a,n/a,n/a,n/a,n/a,n/a,n/a,n/a,n/a,n/a,n/a,n/a,n/a,n/a");

        if (capture.HasValue && detailedGeodesicProfiling)
            csvBuffer.Append(',').Append(work.Searches).Append(',').Append(work.NeighborVisits)
                .Append(',').Append(work.Crossings).Append(',').Append(work.CoastRejections).Append(',').Append(work.LayerRemaps);
        else
            csvBuffer.Append(",n/a,n/a,n/a,n/a,n/a");
    }

    private void AppendDetailedTimings(StringBuilder output, bool csv, int firstStage = 0, int? endStage = null)
    {
        var stages = GeodesicPerformanceMarkers.RecordedStages;
        for (int i = firstStage; i < (endStage ?? stages.Length); i++)
        {
            var stage = stages[i];
            int recorderIndex = MarkerNames.Length + i;
            bool available = detailedGeodesicProfiling && markers[recorderIndex].Valid;
            long samples = available ? detailedMarkerSamples[i] : 0;
            if (csv)
                output.Append(',');
            else
                output.Append(' ').Append(stage.Name).Append(DetailTimingSuffix(stage)).Append('=');

            if (available && (!stage.Sampled || samples > 0))
            {
                int scale = stage.Sampled ? GeodesicPerformanceMarkers.SlotSampleStride : 1;
                AppendNumber(output, markerTotals[recorderIndex] * scale / frames);
            }
            else output.Append("n/a");
            output.Append(csv ? ',' : '/');
            if (available) output.Append(samples); else output.Append("n/a");
        }
    }

    private void AppendMetabolismAverages(StringBuilder builder, bool includeNames)
    {
        ReadOnlySpan<long> counts = stackalloc long[]
        {
            populationSum.Hydrogenotrophy, populationSum.SulfurChemosynthesis, populationSum.Fermentation,
            populationSum.Photosynthesis, populationSum.Saprotrophy, populationSum.Methanogenesis,
            populationSum.Methanotrophy, populationSum.Predation
        };
        for (int i = 0; i < counts.Length; i++)
        {
            if (includeNames)
                builder.Append(' ').Append(MetabolismAverageColumns[i]).Append('=');
            else
                builder.Append(',');
            AppendNumber(builder, (double)counts[i] / frames, "R");
        }
    }

    public static double Percentile95(double[] values, int count)
    {
        if (count == 0) return 0d;
        Array.Sort(values, 0, count);
        return values[Math.Max(0, (int)Math.Ceiling(count * 0.95d) - 1)];
    }

    private void ClearWindow()
    {
        frames = cpuSamples = gcSamples = 0;
        windowSeconds = simulatedSeconds = speedSum = gcBytes = 0d;
        populationSum = default;
        steps = candidates = processed = chemistryTicks = activeNodesSum = 0;
        movement = default;
        biologyWork = default;
        preparationWork = default;
        Array.Clear(markerTotals, 0, markerTotals.Length); Array.Clear(aggregates, 0, aggregates.Length);
        if (detailedMarkerSamples != null) Array.Clear(detailedMarkerSamples, 0, detailedMarkerSamples.Length);
        if (attributionWindow != null) Array.Clear(attributionWindow, 0, attributionWindow.Length);
        renderProfile?.ClearWindow();
    }

    private void InitializeCsv()
    {
        try
        {
            string requestedPrefix = captureOutputStem ?? csvFileNamePrefix;
            string prefix = string.IsNullOrWhiteSpace(requestedPrefix) ? "simulation_performance" : Path.GetFileName(requestedPrefix.Trim());
            string directory = captureOutputDirectory ?? Application.persistentDataPath;
            foreach (char invalid in Path.GetInvalidFileNameChars()) prefix = prefix.Replace(invalid, '_');
            string suffix = appendTimestampToCsvFileName ? "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture) : string.Empty;
            string fileStem = prefix + suffix;
            csvBuffer ??= new StringBuilder(4096);
            csvBuffer.Clear(); csvSamplesPending = 0;
            csvBuffer.Append("end_frame,frames,real_seconds,rendered_fps,frame_avg_ms,frame_p95_ms,cpu_main_thread_avg_ms,cpu_main_thread_p95_ms,cpu_samples,gc_bytes_per_frame,gc_samples,population_avg,requested_speed_avg,steps_executed,steps_per_frame,simulated_seconds,simulated_seconds_per_real_second,active_chemistry_nodes_avg,chemistry_candidates_processed,chemistry_nodes_processed,chemistry_ticks,window_capacity_reached");
            foreach (string name in AggregateNames) csvBuffer.Append(',').Append(name).Append("_avg_ms");
            foreach (string name in MarkerNames) csvBuffer.Append(',').Append(name).Append("_avg_ms");
            csvBuffer.Append(",passive_avg,amoeboid_avg,flagellar_avg,anchored_avg,active_us_per_organism_step,active_organism_steps,active_integration_steps,active_senses,active_habitat_observations,active_boundary_searches,active_neighbor_evaluations,active_cell_crossings,active_vertical_trials");
            csvBuffer.Append(",end_simulated_seconds");
            foreach (string name in MetabolismAverageColumns) csvBuffer.Append(',').Append(name);
            csvBuffer.Append(",simulation_cpu_ms_per_step,lifecycle_births,lifecycle_deaths,detailed_slot_stride,predation_searches,predation_candidates_examined,predation_capture_attempts,predation_captures");
            int stageCount = GeodesicPerformanceMarkers.RecordedStages.Length;
            int activeStageEnd = stageCount - GeodesicPerformanceMarkers.LifecycleAttributionStageCount;
            int passiveStageEnd = activeStageEnd - GeodesicPerformanceMarkers.ActiveMovementExperimentStageCount;
            int legacyStageCount = passiveStageEnd - GeodesicPerformanceMarkers.PassiveMovementExperimentStageCount;
            AppendDetailedCsvHeaders(0, legacyStageCount);
            csvBuffer.Append(",lifecycle_thermal_sampling_mode,lifecycle_thermal_lookup_setup_ms")
                .Append(",lifecycle_thermal_cache_hits_sampled,lifecycle_thermal_cache_misses_sampled,lifecycle_thermal_cache_key_invalidations_sampled")
                .Append(",lifecycle_thermal_candidates_sampled,lifecycle_thermal_influence_evaluations_sampled")
                .Append(",lifecycle_thermal_execution_mode,lifecycle_thermal_evaluated,lifecycle_thermal_captured_prey_bypassed");
            csvBuffer.Append(",passive_movement_execution_mode,passive_movement_parallel_batch_size,passive_movement_minimum_native_count")
                .Append(",passive_horizontal_reference_batches,passive_horizontal_staged_batches,passive_horizontal_burst_sequential_batches,passive_horizontal_burst_parallel_batches")
                .Append(",passive_horizontal_reference_fallback_batches,passive_horizontal_staged_fallback_batches,passive_horizontal_due_inputs,passive_horizontal_processed_inputs")
                .Append(",passive_horizontal_staging_capacity,passive_horizontal_native_staging_bytes,passive_horizontal_slot_map_bytes,passive_horizontal_world_mirror_bytes")
                .Append(",passive_horizontal_world_setup_ms,passive_horizontal_first_native_dispatch_ms")
                .Append(",passive_horizontal_searches,passive_horizontal_neighbor_visits,passive_horizontal_crossings,passive_horizontal_coast_rejections,passive_horizontal_layer_remaps");
            AppendDetailedCsvHeaders(legacyStageCount, passiveStageEnd);
            csvBuffer.Append(",passive_radial_pose_execution_mode,passive_radial_pose_updates,passive_radial_pose_fast_paths")
                .Append(",passive_radial_pose_full_paths,passive_radial_pose_repairs");
            if (benchmarkEnvironment != null) csvBuffer.Append(",benchmark_environment,benchmark_timestep_policy");
            if (BenchmarkWorkCounters) csvBuffer.Append(",end_transport_ticks,end_thermal_integrated_seconds");
            csvBuffer.Append(",active_movement_execution_mode,active_movement_actual_mode,active_reference_slots,active_optimized_slots")
                .Append(",active_callback_fallbacks,active_exceptional_fallbacks,active_vertical_arrivals,active_depth_rejections")
                .Append(",active_entry_repairs,active_zero_substep_slots,active_single_substep_slots,active_multi_substep_slots");
            AppendDetailedCsvHeaders(passiveStageEnd, stageCount);
            foreach (string column in LifecycleAttributionCounters.Columns) csvBuffer.Append(',').Append(column);
            if (BenchmarkWorkCounters)
                csvBuffer.Append(",lifecycle_benchmark_evaluated,lifecycle_benchmark_captured_prey_bypassed")
                    .Append(",lifecycle_benchmark_predation_searches,lifecycle_benchmark_predation_candidates")
                    .Append(",lifecycle_benchmark_predation_attempts,lifecycle_benchmark_predation_captures");
            if (benchmarkVisualProfile)
                foreach (string column in RenderProfile.Columns) csvBuffer.Append(',').Append(column);
            csvBuffer.Append(",visual_preparation_execution_mode,visual_preparation_actual_mode,visual_preparation_organisms")
                .Append(",visual_preparation_optimized_passives,visual_preparation_reference_organisms,visual_preparation_passive_fallbacks")
                .Append(",visual_preparation_records,visual_preparation_draw_calls,visual_preparation_growth_updates,visual_preparation_dividing")
                .Append(",visual_preparation_corrections");
            if (benchmarkEnvironment != null) csvBuffer.Append(",benchmark_context,benchmark_recording_level");
            if (useNewCsvFile)
            {
                csvBuffer.AppendLine();
                csvOutputPath = WriteNewCsvFile(directory, fileStem, csvBuffer.ToString());
                csvBuffer.Clear();
            }
            else
            {
                csvOutputPath = Path.Combine(directory, fileStem + ".csv");
                bool existing = File.Exists(csvOutputPath) && new FileInfo(csvOutputPath).Length > 0;
                if (existing)
                {
                    bool matchingHeader;
                    using (var reader = new StreamReader(csvOutputPath)) matchingHeader = reader.ReadLine() == csvBuffer.ToString();
                    if (!matchingHeader)
                        csvOutputPath = WriteNewCsvFile(directory, fileStem, csvBuffer.AppendLine().ToString());
                    csvBuffer.Clear();
                }
                else { csvBuffer.AppendLine(); FlushCsvBuffer(); }
            }
            if (!csvFailed) Debug.Log($"[SimulationPerformanceAnalyzer] CSV: {csvOutputPath}", this);
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
        { FailCsv(ex); }
    }

    private void AppendDetailedCsvHeaders(int firstStage, int endStage)
    {
        var stages = GeodesicPerformanceMarkers.RecordedStages;
        for (int i = firstStage; i < endStage; i++)
        {
            var stage = stages[i];
            csvBuffer.Append(',').Append(stage.Name).Append(DetailTimingSuffix(stage)).Append(',').Append(stage.Name).Append("_samples");
        }
    }

    private static string WriteNewCsvFile(string directory, string fileStem, string header)
    {
        for (int captureNumber = 1; ; captureNumber++)
        {
            string stem = captureNumber == 1 ? fileStem : fileStem + "_" + captureNumber.ToString(CultureInfo.InvariantCulture);
            string path = Path.Combine(directory, stem + ".csv");
            if (File.Exists(SimulationStartupController.StartupCaptureSnapshotPath(path))) continue;
            FileStream file;
            try { file = new FileStream(path, FileMode.CreateNew, FileAccess.Write); }
            catch (IOException) when (File.Exists(path)) { continue; }
            using (file)
            using (var writer = new StreamWriter(file))
                writer.Write(header);
            return path;
        }
    }

    private void FlushCsvBuffer()
    {
        if (csvFailed || string.IsNullOrEmpty(csvOutputPath) || csvBuffer == null || csvBuffer.Length == 0) return;
        try { File.AppendAllText(csvOutputPath, csvBuffer.ToString()); csvBuffer.Clear(); csvSamplesPending = 0; }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { FailCsv(ex); }
    }
    private void FailCsv(Exception ex)
    {
        csvFailed = true; csvBuffer?.Clear();
        Debug.LogWarning($"[SimulationPerformanceAnalyzer] CSV export stopped: {ex.Message}", this);
    }
    private void OnDisable()
    {
        // The current frame is incomplete. Finalize only frames already collected.
        if (frames > 0 && BenchmarkTrace == null) PublishWindow(false);
        FlushCsvBuffer();
        if (markers != null) foreach (MarkerRecorder marker in markers) marker.Dispose();
        renderProfile?.Dispose();
        renderProfile = null;
        cpuFrameRecorder.Dispose(); gcRecorder.Dispose();
        hasPending = false;
    }
    private static void AppendNumber(StringBuilder builder, double value, string format = "F4")
    {
        Span<char> characters = stackalloc char[64];
        if (value.TryFormat(characters, out int written, format, CultureInfo.InvariantCulture))
            builder.Append(characters.Slice(0, written));
        else
            builder.Append(value.ToString(format, CultureInfo.InvariantCulture));
    }
    private static void AppendOptional(StringBuilder builder, double total, long count)
    { if (count > 0) AppendNumber(builder, total / count); else builder.Append("n/a"); }
    private void AppendCsvNumber(double value, string format = "F4") { AppendNumber(csvBuffer, value, format); csvBuffer.Append(','); }
    private void AppendCsvOptional(double total, long count) { AppendOptional(csvBuffer, total, count); csvBuffer.Append(','); }

    private struct FrameContext
    {
        public int PreparationMode;
        public int Frame, Steps, ActiveNodes;
        public ReplicatorManager.MetabolismPopulationCounts Population;
        public float Speed;
        public double SimulatedSeconds, AbsoluteSimulatedSeconds, ThermalSeconds;
        public long TransportTicks;
        public long Candidates, Processed, ChemistryTicks;
        public GeodesicBiologyRuntime.MovementWork Movement;
        public GeodesicBiologyRuntime.PerformanceWork BiologyWork;
        public ReplicatorRenderSystem.RenderWork RenderWork;
    }

    private sealed class RenderProfile : IDisposable
    {
        internal static readonly string[] Columns =
        {
            "replicator_flush_avg_ms", "replicator_set_color_arrays_avg_ms", "replicator_draw_api_avg_ms",
            "replicator_flush_samples", "replicator_set_color_arrays_samples", "replicator_draw_api_samples",
            "replicator_organisms", "replicator_records", "replicator_draw_calls", "replicator_growth_updates",
            "replicator_dividing", "replicator_visual_corrections", "replicator_property_blocks_created",
            "replicator_color_array_calls", "replicator_color_array_bytes", "replicator_active_matrix_bytes",
            "frame_timing_render_thread_avg_ms", "frame_timing_render_thread_samples",
            "frame_timing_present_wait_avg_ms", "frame_timing_present_wait_samples",
            "frame_timing_gpu_avg_ms", "frame_timing_gpu_samples", "frame_timing_gpu_rejected_samples",
            "scene_draw_calls_avg", "scene_draw_calls_samples", "scene_gfx_used_bytes_avg", "scene_gfx_used_bytes_samples"
        };

        private readonly MarkerRecorder flush = new(ReplicatorRenderSystem.FlushMarkerName, register: true);
        private readonly MarkerRecorder properties = new(ReplicatorRenderSystem.PropertyMarkerName, register: true);
        private readonly MarkerRecorder draw = new(ReplicatorRenderSystem.DrawMarkerName, register: true);
        private readonly ProfilerRecorder sceneDrawCalls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 1);
        private readonly ProfilerRecorder graphicsMemory = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Gfx Used Memory", 1);
        private readonly FrameTiming[] timing = FrameTimingManager.IsFeatureEnabled() ? new FrameTiming[1] : null;
        private ulong lastFrameTimestamp;
        private double flushMs, propertiesMs, drawMs, renderThreadMs, presentWaitMs, gpuMs, sceneDraws, graphicsBytes;
        private long flushSamples, propertySamples, drawSamples, renderThreadSamples, presentWaitSamples, gpuSamples, gpuRejectedSamples,
            sceneDrawSamples, graphicsSamples;

        public void Sample()
        {
            flushMs += flush.ReadMilliseconds(out long flushCount);
            propertiesMs += properties.ReadMilliseconds(out long propertyCount);
            drawMs += draw.ReadMilliseconds(out long drawCount);
            flushSamples += flushCount;
            propertySamples += propertyCount;
            drawSamples += drawCount;
            if (sceneDrawCalls.Valid && sceneDrawCalls.Count > 0)
            {
                sceneDraws += sceneDrawCalls.LastValue;
                sceneDrawSamples++;
            }
            if (graphicsMemory.Valid && graphicsMemory.Count > 0)
            {
                graphicsBytes += graphicsMemory.LastValue;
                graphicsSamples++;
            }

            // Timing results arrive asynchronously. Sample each returned timestamp at most once.
            if (timing == null || FrameTimingManager.GetLatestTimings(1, timing) == 0) return;
            FrameTiming value = timing[0];
            if (value.frameStartTimestamp <= lastFrameTimestamp) return;
            lastFrameTimestamp = value.frameStartTimestamp;
            if (value.cpuRenderThreadFrameTime > 0)
            {
                renderThreadMs += value.cpuRenderThreadFrameTime;
                renderThreadSamples++;
            }
            if (value.cpuMainThreadFrameTime > 0)
            {
                presentWaitMs += value.cpuMainThreadPresentWaitTime;
                presentWaitSamples++;
            }
            // Some driver timestamps produce a duration longer than the whole Player session.
            if (IsValidGpuFrameTime(value.gpuFrameTime, Time.realtimeSinceStartupAsDouble))
            {
                gpuMs += value.gpuFrameTime;
                gpuSamples++;
            }
            else if (value.gpuFrameTime != 0d) gpuRejectedSamples++;
        }

        public void AdvanceFrame()
        {
            flush.Reset();
            properties.Reset();
            draw.Reset();
            if (timing != null) FrameTimingManager.CaptureFrameTimings();
        }

        public void ClearWindow()
        {
            flushMs = propertiesMs = drawMs = renderThreadMs = presentWaitMs = gpuMs = sceneDraws = graphicsBytes = 0;
            flushSamples = propertySamples = drawSamples = renderThreadSamples = presentWaitSamples = gpuSamples = gpuRejectedSamples =
                sceneDrawSamples = graphicsSamples = 0;
        }

        public void AppendCsv(StringBuilder output, int frames, in ReplicatorRenderSystem.RenderWork work)
        {
            output.Append(',');
            AppendOptional(output, flushMs, flush.Valid ? frames : 0);
            output.Append(',');
            AppendOptional(output, propertiesMs, properties.Valid ? frames : 0);
            output.Append(',');
            AppendOptional(output, drawMs, draw.Valid ? frames : 0);
            output.Append(',').Append(flushSamples).Append(',').Append(propertySamples).Append(',').Append(drawSamples)
                .Append(',').Append(work.Organisms).Append(',').Append(work.Records).Append(',').Append(work.Batches)
                .Append(',').Append(work.GrowthUpdates).Append(',').Append(work.Dividing).Append(',').Append(work.Corrections)
                .Append(',').Append(work.PropertyBlocksCreated).Append(',').Append(work.ColorArrayCalls)
                .Append(',').Append(work.ColorArrayBytes).Append(',').Append(work.ActiveMatrixBytes);
            AppendSampledAverage(output, renderThreadMs, renderThreadSamples);
            AppendSampledAverage(output, presentWaitMs, presentWaitSamples);
            AppendSampledAverage(output, gpuMs, gpuSamples);
            output.Append(',').Append(gpuRejectedSamples);
            AppendSampledAverage(output, sceneDraws, sceneDrawSamples);
            AppendSampledAverage(output, graphicsBytes, graphicsSamples);
        }

        private static void AppendSampledAverage(StringBuilder output, double total, long samples)
        {
            output.Append(',');
            AppendOptional(output, total, samples);
            output.Append(',').Append(samples);
        }

        public void Dispose()
        {
            flush.Dispose();
            properties.Dispose();
            draw.Dispose();
            sceneDrawCalls.Dispose();
            graphicsMemory.Dispose();
        }
    }

    private readonly struct MarkerRecorder : IDisposable
    {
        private readonly ProfilerRecorder recorder;
        public bool Valid => recorder.Valid;
        public MarkerRecorder(string name, bool register = false)
        {
            if (register) _ = new ProfilerMarker(name);
            recorder = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, name, 1,
                ProfilerRecorderOptions.SumAllSamplesInFrame | ProfilerRecorderOptions.WrapAroundWhenCapacityReached |
                ProfilerRecorderOptions.CollectOnlyOnCurrentThread);
        }
        public double ReadMilliseconds() => Valid && recorder.Count > 0 ? recorder.LastValue * 1e-6d : 0d;
        public double ReadMilliseconds(out long count)
        {
            count = 0;
            if (!Valid || recorder.Count == 0) return 0d;
            ProfilerRecorderSample sample = recorder.GetSample(0);
            count = sample.Count;
            return sample.Value * 1e-6d;
        }
        public void Reset()
        {
            if (!Valid) return;
            recorder.Reset(); // Unity Reset also stops collection.
            recorder.Start();
        }
        public void Dispose() => recorder.Dispose();
    }
}
