using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

internal enum GeodesicBenchmarkAxis
{
    PassiveHorizontal,
    PassiveRadialPose,
    ActiveMovement,
    LifecycleProfile,
    VisualProfile,
    VisualPreparation,
    VisualTailGuard,
    VisibilityProfile,
    HudFeasibility,
    SuspendedMixing,
    ProductionBaseline
}

internal sealed class GeodesicBenchmarkReport
{
    [Serializable]
    internal sealed class Capture
    {
        public string workload, recordingLevel, profile, backend, radialPose, csvFile, configFile, status, failure, cleanup;
        public string activeMovement;
        public string visualPreparation, visualPreparationActualMode;
        public string frameTraceFile, visibilityFile, hudFile;
        public string suspendedMixing, suspendedCheckpointFile;
        public string hudPopulationStatistics;
        public long managedUsedBeforeWarmup, managedUsedAfterMeasurement, managedUsedAfterCleanup;
        public long resourceRuntimeBytes, transportCacheBytes;
        public string measurementEnvironment, timestepPolicy;
        public int framesPerWindow, renderedCameraFrames;
        public int organismMeshVertices, organismMeshIndices;
        public string organismMesh, organismShader;
        public bool startupFilesPreserved;
        public int workloadIndex, workloadCount, repetition, seed, speed, targetPopulation;
        public int completeWindows, firstMeasuredWindow, lastMeasuredWindow;
        public int firstQualifiedWindow, lastQualifiedWindow;
        public double startupRealSeconds, elapsedRealSeconds, simulatedStart, simulatedEnd, realSeconds, warmupSimulatedAge;
        public float recorderIntervalSeconds;
        public SimulationStartupProfiles.ExperimentSettings experiments;
        public GeodesicBenchmarkEnvironment environment;
        public Metric[] metrics;
        public Metric[] qualifiedMetrics;
    }

    [Serializable]
    internal sealed class Metric
    {
        public string name;
        public double value;
    }

    [Serializable]
    private sealed class Manifest
    {
        public int version = 3;
        public string id, entry, status, failure, startedUtc, updatedUtc, optimizationAxis;
        public string measurementEnvironment, timestepPolicy;
        public string context;
        public int framesPerWindow, expectedCaptures, expectedPairs;
        public string[] workloads;
        public GeodesicBenchmarkSettings settings;
        public List<Capture> captures = new();
    }

    private readonly Manifest manifest;
    private readonly bool smoke, formal;
    private readonly GeodesicBenchmarkAxis axis;
    private bool ComparesRadialPose => axis == GeodesicBenchmarkAxis.PassiveRadialPose;
    private bool ComparesActive => axis == GeodesicBenchmarkAxis.ActiveMovement;
    private bool ProfilesLifecycle => axis is GeodesicBenchmarkAxis.LifecycleProfile or GeodesicBenchmarkAxis.ProductionBaseline;
    private bool GuardsTail => axis == GeodesicBenchmarkAxis.VisualTailGuard;
    private bool ProfilesVisibility => axis == GeodesicBenchmarkAxis.VisibilityProfile;
    private bool ProfilesVisualSync => axis == GeodesicBenchmarkAxis.VisualProfile;
    private bool ComparesPreparation => axis == GeodesicBenchmarkAxis.VisualPreparation;
    private bool ComparesSuspendedMixing => axis == GeodesicBenchmarkAxis.SuspendedMixing;
    private readonly List<(Capture Reference, Capture Candidate, GeodesicBenchmarkMeasurements.Comparison Comparison)> comparisons = new();
    private const string PairFile = "paired-comparisons.csv";

    public readonly string DirectoryPath;

    public GeodesicBenchmarkReport(string root, string entry, GeodesicBenchmarkWorkload[] workloads,
        GeodesicBenchmarkSettings settings, bool smoke, bool formal, GeodesicBenchmarkAxis axis,
        string measurementEnvironment = GeodesicBenchmarkEnvironment.Rendered, string timestepPolicy = GeodesicBenchmarkEnvironment.Adaptive,
        int framesPerWindow = 0, bool invocationRoot = false)
    {
        this.smoke = smoke;
        this.formal = formal;
        this.axis = axis;
        string id = invocationRoot ? measurementEnvironment + "_" + Guid.NewGuid().ToString("N").Substring(0, 8)
            : DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + "_" + entry + "_" + Guid.NewGuid().ToString("N");
        DirectoryPath = Path.Combine(root, id);
        Directory.CreateDirectory(DirectoryPath);
        manifest = new Manifest
        {
            id = id, entry = entry, startedUtc = DateTime.UtcNow.ToString("O"), status = "running", settings = settings,
            workloads = workloads.Select(workload => workload.Id).ToArray(), optimizationAxis = axis.ToString(),
            measurementEnvironment = measurementEnvironment, timestepPolicy = timestepPolicy, framesPerWindow = framesPerWindow,
            context = SimulationPerformanceAnalyzer.BenchmarkExecutionContext
        };
        int repetitions = workloads.Sum(workload => formal && workload == GeodesicBenchmarkWorkload.A10000Basic
            ? ComparesRadialPose ? 3 : Math.Max(3, settings.repetitions) : settings.repetitions);
        bool singleCapture = ProfilesLifecycle || GuardsTail || ProfilesVisibility || axis == GeodesicBenchmarkAxis.HudFeasibility;
        int variants = singleCapture ? 1 : axis == GeodesicBenchmarkAxis.PassiveHorizontal && settings.includeBurstSequential ? 3 : 2;
        manifest.expectedCaptures = repetitions * variants;
        manifest.expectedPairs = repetitions * (variants - 1);
        if (!singleCapture) File.WriteAllText(Path.Combine(DirectoryPath, PairFile), "workload,repetition,candidate_backend,qualification,reference_csv,candidate_csv," +
            "reference_first_window,reference_last_window,candidate_first_window,candidate_last_window,reference_sim_start,reference_sim_end," +
            "candidate_sim_start,candidate_sim_end,metric,reference,candidate,candidate_change_percent," +
            "optimization_axis,reference_radial_pose,candidate_radial_pose,radial_pose_improvement_percent,benchmark_environment,benchmark_timestep_policy," +
            "reference_active_movement,candidate_active_movement,reference_visual_preparation,candidate_visual_preparation,benchmark_context," +
            "reference_recording_level,candidate_recording_level\n");
        Save();
    }

    public void Start(Capture capture)
    {
        manifest.captures.Add(capture);
        Save();
    }

    public void Finish(Capture capture, GeodesicBenchmarkMeasurements.Statistics statistics)
    {
        if (statistics != null && statistics.Rows.Length > 0)
        {
            capture.simulatedStart = statistics.Start;
            capture.simulatedEnd = statistics.End;
            capture.realSeconds = statistics.Real;
            capture.metrics = Measurements(statistics);
        }
        RefreshCapture(capture);
    }

    internal static Metric[] Measurements(GeodesicBenchmarkMeasurements.Statistics statistics) =>
        statistics.Metrics.Where(metric => metric.Value.HasValue)
            .Select(metric => new Metric { name = metric.Key, value = metric.Value.Value }).ToArray();

    public void RefreshCapture(Capture capture)
    {
        Replace(Path.GetFileNameWithoutExtension(capture.csvFile) + ".summary.json", JsonUtility.ToJson(capture, true));
        Save();
    }

    public void Pair(Capture reference, Capture candidate, GeodesicBenchmarkMeasurements.Comparison comparison)
    {
        comparisons.Add((reference, candidate, comparison));
        var a = comparison.Reference;
        var b = comparison.Candidate;
        var metrics = a.Metrics.Keys.Union(b.Metrics.Keys).ToArray();
        string prefix = string.Join(",", reference.workload, reference.repetition.ToString(CultureInfo.InvariantCulture), candidate.backend,
            Csv(comparison.Qualification), reference.csvFile, candidate.csvFile, First(a), Last(a), First(b), Last(b),
            StartAge(a), EndAge(a), StartAge(b), EndAge(b)) + ",";
        string suffix = $",{manifest.optimizationAxis},{reference.radialPose},{candidate.radialPose},";
        var text = new StringBuilder();
        string environment = $",{manifest.measurementEnvironment},{manifest.timestepPolicy},{reference.activeMovement},{candidate.activeMovement}" +
            $",{reference.visualPreparation},{candidate.visualPreparation},{Csv(manifest.context)},{reference.recordingLevel},{candidate.recordingLevel}";
        if (metrics.Length == 0) text.Append(prefix).Append(",,,").Append(suffix).AppendLine(environment);
        foreach (string metric in metrics)
        {
            a.Metrics.TryGetValue(metric, out double? x);
            b.Metrics.TryGetValue(metric, out double? y);
            double? change = x is > 0 && y.HasValue ? (y.Value - x.Value) / x.Value * 100 : null;
            text.Append(prefix).Append(metric).Append(',').Append(Number(x)).Append(',').Append(Number(y)).Append(',')
                .Append(Number(change)).Append(suffix).Append(metric == "radial_pose_ms_per_step" ? Number(-change) : "").AppendLine(environment);
        }
        File.AppendAllText(Path.Combine(DirectoryPath, PairFile), text.ToString());
        Save();
    }

    public void End(string status, string failure = null)
    {
        manifest.status = status;
        manifest.failure = failure;
        Save();
    }

    private void Save()
    {
        manifest.updatedUtc = DateTime.UtcNow.ToString("O");
        Replace("campaign-manifest.json", JsonUtility.ToJson(manifest, true));
        var summary = new StringBuilder("# SimulaVit benchmark results\n\n");
        summary.AppendLine($"**{manifest.entry}** · Infrastructure status **{manifest.status}** · Seed **{manifest.settings.seed}**");
        summary.AppendLine().AppendLine($"Environment **{manifest.measurementEnvironment}** · Context **{manifest.context}** · Timestep **{manifest.timestepPolicy}**");
        if (!string.IsNullOrEmpty(manifest.failure)) summary.AppendLine().AppendLine(manifest.failure);
        summary.AppendLine().AppendLine(PerformanceStatus());
        summary.AppendLine().AppendLine($"Optimization axis **{manifest.optimizationAxis}**");
        summary.AppendLine().AppendLine("| Workload | Repetition | Recording | Horizontal | Radial/pose | Active | Capture | Cleanup | Measured age (sim s) | Measured real s |")
            .AppendLine("| --- | ---: | --- | --- | --- | --- | --- | --- | --- | ---: |");
        foreach (Capture capture in manifest.captures)
        {
            string ages = capture.firstMeasuredWindow > 0
                ? $"{Number(capture.simulatedStart)}–{Number(capture.simulatedEnd)}" : "—";
            summary.AppendLine($"| {capture.workload} | {capture.repetition} | {capture.recordingLevel} | {capture.backend} | {capture.radialPose} | {capture.activeMovement} | {capture.status} | {capture.cleanup} | {ages} | {Number(capture.realSeconds)} |");
        }
        if (ComparesActive || ProfilesLifecycle || ProfilesVisibility)
        {
            summary.AppendLine().AppendLine("| CSV | Thermal sampling | Thermal execution | Visual preparation pin | Actual visual preparation | Camera frames | Reference active slots | Optimized active slots |")
                .AppendLine("| --- | --- | --- | --- | --- | ---: | ---: | ---: |");
            foreach (Capture capture in manifest.captures)
            {
                var metrics = capture.qualifiedMetrics ?? capture.metrics;
                double? Slots(string name) => metrics?.FirstOrDefault(metric => metric.name == name)?.value;
                summary.AppendLine($"| {capture.csvFile} | {capture.experiments.ThermalMode} | {capture.experiments.ThermalExecutionMode} | " +
                    $"{capture.visualPreparation} | {capture.visualPreparationActualMode ?? "—"} | {capture.renderedCameraFrames} | " +
                    $"{Number(Slots("active_reference_slots"))} | {Number(Slots("active_optimized_slots"))} |");
            }
        }
        if (ProfilesLifecycle || ProfilesVisibility)
        {
            foreach (Capture capture in manifest.captures.Where(capture => capture.firstQualifiedWindow > 0))
            {
                double? lifecycle = capture.qualifiedMetrics?.FirstOrDefault(metric => metric.name == "lifecycle_loop_ms_per_step")?.value;
                summary.AppendLine().AppendLine($"Qualified CSV windows **{capture.firstQualifiedWindow}–{capture.lastQualifiedWindow}** record " +
                    $"**{Number(lifecycle)} ms/step** in the lifecycle loop. The manifest contains metrics for both the qualified and full measured ranges.");
                if (!string.IsNullOrEmpty(capture.visibilityFile))
                    summary.AppendLine().AppendLine($"[Fixed-camera visibility samples]({capture.visibilityFile})");
            }
            Replace("campaign-summary.md", summary.ToString());
            return;
        }
        if (axis == GeodesicBenchmarkAxis.HudFeasibility)
        {
            foreach (Capture capture in manifest.captures.Where(capture => !string.IsNullOrEmpty(capture.hudFile)))
                summary.AppendLine().AppendLine($"[P4a HUD frame and response data]({capture.hudFile})");
            Replace("campaign-summary.md", summary.ToString());
            return;
        }
        if (ProfilesVisualSync || ComparesPreparation)
        {
            string levels = ComparesPreparation ? "Reference / Optimized" : "Basic / Detailed";
            summary.AppendLine().AppendLine($"| Qualification | {levels} age (sim s) | {levels} FPS | {levels} VisualSync (ms/frame) |")
                .AppendLine("| --- | --- | --- | --- |");
            foreach (var pair in comparisons)
            {
                var a = pair.Comparison.Reference;
                var b = pair.Comparison.Candidate;
                summary.AppendLine($"| {pair.Comparison.Qualification} | {StartAge(a)}–{EndAge(a)} / {StartAge(b)}–{EndAge(b)} | " +
                    $"{Number(a.Metrics.GetValueOrDefault("fps"))} / {Number(b.Metrics.GetValueOrDefault("fps"))} | " +
                    $"{Number(a.Metrics.GetValueOrDefault("ReplicatorManager.VisualSync_avg_ms"))} / " +
                    $"{Number(b.Metrics.GetValueOrDefault("ReplicatorManager.VisualSync_avg_ms"))} |");
            }
            summary.AppendLine().AppendLine("The paired CSV contains timing differences and work totals for the age-matched windows.");
            Replace("campaign-summary.md", summary.ToString());
            return;
        }
        string primaryLabel = ComparesSuspendedMixing ? "Suspended mixing" : ComparesActive ? "Active" : "Radial/pose";
        string primaryMetric = ComparesSuspendedMixing ? "suspended_mixing_ms_per_tick"
            : ComparesActive ? "active_ms_per_step" : "radial_pose_ms_per_step";
        summary.AppendLine().AppendLine($"| Workload | Repetition | Candidate | Qualification | Reference / candidate age (sim s) | Passive saving | {primaryLabel} saving | Whole-step saving |")
            .AppendLine("| --- | ---: | --- | --- | --- | ---: | ---: | ---: |");
        foreach (var pair in comparisons)
        {
            var comparison = pair.Comparison;
            string referenceAge = $"{StartAge(comparison.Reference)}–{EndAge(comparison.Reference)}";
            string candidateAge = $"{StartAge(comparison.Candidate)}–{EndAge(comparison.Candidate)}";
            string variant = ComparesSuspendedMixing ? pair.Candidate.suspendedMixing
                : ComparesActive ? pair.Candidate.activeMovement : ComparesRadialPose ? pair.Candidate.radialPose : pair.Candidate.backend;
            summary.AppendLine($"| {pair.Reference.workload} | {pair.Reference.repetition} | {variant} | {comparison.Qualification} | {referenceAge} / {candidateAge} | {Percent(Saving(comparison, "passive_ms_per_step"))} | {Percent(Saving(comparison, primaryMetric))} | {Percent(Saving(comparison, "simulation_ms_per_step"))} |");
        }
        summary.AppendLine().AppendLine("Positive savings mean lower candidate cost. The paired CSV gives candidate percentage change and the raw window numbers.");
        Replace("campaign-summary.md", summary.ToString());
    }

    private string PerformanceStatus()
    {
        if (ProfilesVisibility) return manifest.status == "completed"
            ? "Profiling capture completed and workload qualified. One rendered shadow capture preserved all submissions."
            : "Profiling capture has no completed visibility qualification.";
        if (axis == GeodesicBenchmarkAxis.HudFeasibility)
            return "Timing screen. One rendered world executes counterbalanced HUD statistics blocks. Qualification uses the raw HUD and frame trace.";
        if (GuardsTail) return "Timing guard. One rendered world executes counterbalanced visual preparation blocks. Qualification uses the raw frame trace.";
        if (ProfilesLifecycle) return manifest.status == "completed"
            ? "Profiling capture completed and workload qualified. This campaign recorded a single baseline."
            : "Profiling capture has no completed workload qualification.";
        if (ProfilesVisualSync) return "Timing profile. One rendered early D2 33000 pair compares Basic and Detailed recording on the production stack.";
        if (ComparesPreparation) return "Timing screen. One rendered early D2 33000 Basic pair compares managed visual preparation modes.";
        if (ComparesSuspendedMixing) return "Timing screen. One headless D2 1100 pair compares suspended mixing at the D2 33000 ocean workload.";
        if (smoke) return "Smoke results verify infrastructure only.";
        if (ComparesActive) return "Timing screen. One C10000 pair provides screening evidence. Formal P3 acceptance remains separate.";
        if (!formal) return "Timing screen. Formal review requires three matched A10000 Basic pairs and the workload guards.";
        if (manifest.status != "completed") return "Timing decision pending campaign completion.";

        var candidates = comparisons.Where(pair => ComparesRadialPose
            ? pair.Candidate.radialPose == nameof(PassiveRadialPoseExecutionMode.OptimizedManaged)
            : pair.Candidate.backend == nameof(PassiveMovementExecutionMode.BurstParallel)).ToArray();
        var basic = candidates.Where(pair => pair.Reference.workload == "A10000_Basic" && pair.Comparison.Qualification == "matched")
            .Select(pair => pair.Comparison).ToArray();
        if (basic.Length < 3) return "Timing inconclusive. Fewer than three A10000 Basic pairs qualified.";
        var runs = basic.SelectMany(pair => new[] { pair.Reference, pair.Candidate }).ToArray();
        if (runs.Min(run => run.End) - runs.Max(run => run.Start) < 0.90 * runs.Max(run => run.End - run.Start))
            return "Timing inconclusive. The A10000 Basic repetitions cover different simulated ages.";

        double[] referenceCosts = basic.Select(pair => pair.Reference.Metrics["simulation_ms_per_step"].GetValueOrDefault()).ToArray();
        double spread = (referenceCosts.Max() - referenceCosts.Min()) / referenceCosts.Average() * 100;
        string movementMetric = ComparesRadialPose ? "radial_pose_ms_per_step" : "passive_ms_per_step";
        string movementLabel = ComparesRadialPose ? "radial/pose" : "passive";
        int target = ComparesRadialPose ? 20 : 15;
        bool movementGate = basic.All(pair => Saving(pair, movementMetric) >= target);
        bool whole = basic.All(pair => Saving(pair, "simulation_ms_per_step") is double saving && saving > spread);
        bool guardCoverage = candidates.Where(pair => IsGuard(pair.Reference.workload)).All(pair => pair.Comparison.Qualification == "matched");
        bool guardCosts = candidates.Where(pair => IsGuard(pair.Reference.workload) && pair.Comparison.Qualification == "matched")
            .All(pair => Saving(pair.Comparison, "simulation_ms_per_step") is double step && step >= -manifest.settings.guardRegressionPercent &&
                Saving(pair.Comparison, movementMetric) is double movement && movement >= -manifest.settings.guardRegressionPercent);
        string outcome = !movementGate || !whole || !guardCosts ? "Timing gates missed" : guardCoverage ? "Timing gates met" : "Timing inconclusive";
        return $"**{outcome}.** A10000 {movementLabel} {target}% gate {(movementGate ? "met" : "missed")}. Whole-step gain above reference spread of {Percent(spread)} " +
            $"{(whole ? "met" : "missed")}. Workload guard coverage {(guardCoverage ? "complete" : "incomplete")} with a regression limit of " +
            $"{Percent(manifest.settings.guardRegressionPercent)} on assessed pairs. Guard cost gate {(guardCosts ? "met on assessed pairs" : "missed")}. " +
            "Review frame tails and allocations, repeat any uncertain guards, and complete numerical and ecological acceptance independently.";
    }

    private static bool IsGuard(string workload) => workload is "A1000_Basic" or "D2_11000" or "D2_33000" or "C10000_Active";

    private static double? Saving(GeodesicBenchmarkMeasurements.Comparison comparison, string metric)
    {
        comparison.Reference.Metrics.TryGetValue(metric, out double? reference);
        comparison.Candidate.Metrics.TryGetValue(metric, out double? candidate);
        return reference is > 0 && candidate.HasValue ? (1 - candidate.Value / reference.Value) * 100 : null;
    }

    private static string First(GeodesicBenchmarkMeasurements.Statistics data) => data.Rows.Length == 0 ? "" : data.Rows[0].Number.ToString(CultureInfo.InvariantCulture);
    private static string Last(GeodesicBenchmarkMeasurements.Statistics data) => data.Rows.Length == 0 ? "" : data.Rows[data.Rows.Length - 1].Number.ToString(CultureInfo.InvariantCulture);
    private static string StartAge(GeodesicBenchmarkMeasurements.Statistics data) => data.Rows.Length == 0 ? "" : Number(data.Start);
    private static string EndAge(GeodesicBenchmarkMeasurements.Statistics data) => data.Rows.Length == 0 ? "" : Number(data.End);
    private static string Number(double? value) => value?.ToString("0.######", CultureInfo.InvariantCulture) ?? "";
    private static string Percent(double? value) => value.HasValue ? Number(value) + "%" : "—";
    private static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";

    private void Replace(string name, string content)
    {
        string path = Path.Combine(DirectoryPath, name);
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, content);
        if (File.Exists(path)) File.Replace(temporary, path, null);
        else File.Move(temporary, path);
    }
}
