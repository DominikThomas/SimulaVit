using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using NUnit.Framework;
using Unity.Burst;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

[Category("SimulaVitPerformanceBenchmarks")]
public sealed class GeodesicPerformanceBenchmarkTests
{
    private const string OptIn = "Select this exact test or use the local benchmark launcher.";
    private const int FrameworkTimeoutMs = int.MaxValue;
    private const PassiveMovementExecutionMode Reference = PassiveMovementExecutionMode.ReferenceManaged;
    private const PassiveMovementExecutionMode Parallel = PassiveMovementExecutionMode.BurstParallel;
    internal const string HudRepeatabilityOrder = "BAAB ABBA";
    internal const int HudRequestInterval = 16;
    internal const int HudRequestsPerBlock = 15;

    internal static int HudRequestOffset(int block, int request) => (request + 1) * HudRequestInterval + block % 2;

    internal const int HudWarmupStableFrames = 90;
    internal const double HudWarmupMinimumAge = 315, HudWarmupMaximumAge = 470;
    internal const int HudWarmupMinimumFlagellars = 4800, HudWarmupMaximumFlagellars = 7000;
    internal const double HudWarmupMaximumRealSeconds = 900, HudBlockMaximumRealSeconds = 180;

    internal static int AdvanceHudWarmupStreak(int streak, double age, double flagellars) =>
        age >= HudWarmupMinimumAge && age <= HudWarmupMaximumAge &&
        flagellars >= HudWarmupMinimumFlagellars && flagellars <= HudWarmupMaximumFlagellars ? streak + 1 : 0;

    [Serializable]
    internal sealed class HudAllocationProbe
    {
        public int frame, payloadBytes;
        public bool frameCounterValid;
        public long threadDelta, unityImmediateDelta, unityBaselineFrame, unityControlFrame;
        public string eventSource;
    }

    [Serializable]
    internal sealed class HudExport
    {
        public SimulationPerformanceAnalyzer.TraceFrame[] frames;
        public ReplicatorHudMeasurement.Frame[] hud;
        public ReplicatorHudMeasurement.EventTotals[] events;
        public ReplicatorHudMeasurement.Request[] requests;
        public string order, context;
        // Keep the shared trace field for existing readers. HUD execution is recorded by the event counters.
        public string frameModeMeaning = nameof(VisualPreparationExecutionMode);
        public HudAllocationProbe allocationProbe;
        public int requestsPerBlock, requestInterval;
        public int firstHudFrame, blockSize, transitionFrames, eventTypeCapacity;
        public long stopwatchFrequency, managedUsedBefore, managedUsedAfter, managedHeapBefore, managedHeapAfter;
        public double blockWallSeconds, warmupWallSeconds, warmupStartAge, measurementStartAge;
        public double warmupMinimumFlagellars, warmupMaximumFlagellars;
        public int warmupStableFrames;
    }

    [Serializable]
    private sealed class SuspendedCheckpoints
    {
        [Serializable]
        private sealed class Sample
        {
            public int window;
            public long transportTick, cacheBytes;
            public double thermalSeconds;
            public string stateHash;
            public int[] positiveNodes;
            public double[] produced, suspended, sediment, residual;
        }

        [SerializeField] private int activeNodes, horizontalLinks, verticalLinks, nodeCapacity;
        [SerializeField] private List<Sample> samples = new();

        internal SuspendedCheckpoints(PlanetGenerator planet, bool cacheNodeValues)
        {
            var resources = planet.GetComponent<GeodesicOceanResourceField>();
            Require(resources.IsInitialized && resources.CompletedTransportTicks == 0,
                "P5 must select suspended mixing before the first transport publication.");
            var grid = resources.SourceGrid;
            activeNodes = grid.ActiveNodeCount;
            horizontalLinks = grid.HorizontalLinkCount;
            verticalLinks = grid.VerticalLinkCount;
            nodeCapacity = grid.NodeCapacity;
            Require(activeNodes == 100791 && horizontalLinks == 292890 && verticalLinks == 73786 &&
                resources.TransportIntervalSeconds == 5f && planet.GetComponent<GeodesicSurfaceTemperatureField>().ActiveUpdateIntervalSeconds == 2f,
                "The saved profile did not reproduce the archived D2 environmental workload.");
            resources.CacheSuspendedNodeValues = cacheNodeValues;
        }

        internal void Record(PlanetGenerator planet, int window)
        {
            var resources = planet.GetComponent<GeodesicOceanResourceField>();
            var particles = resources.SuspendedMinerals;
            var sediment = planet.GetComponent<GeodesicOceanSedimentField>();
            var surface = planet.GetComponent<GeodesicSurfaceTemperatureField>();
            var atmosphere = planet.GetComponent<GeodesicAtmosphereField>();
            double[] inventory = Read<double>(particles, "inventories");
            double[] produced = (double[])Read<double>(particles, "produced").Clone();
            var sample = new Sample
            {
                window = window, transportTick = resources.CompletedTransportTicks,
                thermalSeconds = surface.TotalSimulationSecondsConsumedByThermalTicks, cacheBytes = resources.TransportCacheMemoryBytes,
                positiveNodes = new int[produced.Length], produced = produced,
                suspended = new double[produced.Length], sediment = new double[produced.Length], residual = new double[produced.Length]
            };
            double[][] deposited = { Read<double>(sediment, "elementalSulfurS0ByCell"),
                Read<double>(sediment, "oxidizedIronFe3ByCell"), Read<double>(sediment, "ironSulphideFeSByCell") };
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            Append(hash, inventory);
            Append(hash, resources.ConcentrationsForChemistry);
            Append(hash, Read<double>(atmosphere, "inventory"));
            Append(hash, Read<double>(atmosphere, "cumulativeNetTransferToOcean"));
            Append(hash, Read<double>(particles, "downward"));
            Append(hash, Read<double>(particles, "deposited"));
            Append(hash, produced);
            Append(hash, Read<float>(surface, "surfaceTemperatureKelvinByCell"));
            Append(hash, Read<float>(planet.GetComponent<GeodesicOceanTemperatureField>(), "subsurfaceTemperatureKelvinByNode"));
            for (int species = 0; species < produced.Length; species++)
            {
                int start = species * nodeCapacity;
                for (int node = start; node < start + nodeCapacity; node++)
                {
                    double value = inventory[node];
                    Require(double.IsFinite(value) && value >= 0d, "P5 observed invalid suspended inventory.");
                    if (value > 0d) sample.positiveNodes[species]++;
                    sample.suspended[species] += value;
                }
                Append(hash, deposited[species]);
                sample.sediment[species] = deposited[species].Sum();
                sample.residual[species] = sample.suspended[species] + sample.sediment[species] - produced[species];
                Require(Math.Abs(sample.residual[species]) <= Math.Max(1e-10d, produced[species] * 1e-11d),
                    "P5 mineral inventory plus sediment does not conserve production.");
            }
            sample.stateHash = Convert.ToBase64String(hash.GetHashAndReset());
            samples.Add(sample);
        }

        internal void VerifyMatch(SuspendedCheckpoints candidate)
        {
            int shared = Math.Min(samples.Count, candidate.samples.Count);
            Require(shared >= 3, "P5 requires at least three comparable environment checkpoints.");
            for (int i = 0; i < shared; i++)
            {
                Sample a = samples[i], b = candidate.samples[i];
                Require(a.window == b.window && a.transportTick == b.transportTick && a.thermalSeconds == b.thermalSeconds &&
                    a.stateHash == b.stateHash && a.positiveNodes.SequenceEqual(b.positiveNodes) &&
                    b.cacheBytes - a.cacheBytes == (long)nodeCapacity * sizeof(double),
                    $"P5 environmental state or work differs at checkpoint {a.window}.");
            }
        }

        private static T[] Read<T>(object target, string name) =>
            (T[])target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);

        private static void Append<T>(IncrementalHash hash, T[] values) where T : struct =>
            hash.AppendData(MemoryMarshal.AsBytes(values.AsSpan()));

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }

    private BenchmarkCampaign campaign;

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunSmokeBenchmark() => Run(nameof(RunSmokeBenchmark), new[] { GeodesicBenchmarkWorkload.A1000 }, smoke: true);

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP2_A1000() => Run(nameof(RunP2_A1000), new[] { GeodesicBenchmarkWorkload.A1000 });

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP2_A10000_Basic() => Run(nameof(RunP2_A10000_Basic), new[] { GeodesicBenchmarkWorkload.A10000Basic });

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP2_A10000_Detailed() => Run(nameof(RunP2_A10000_Detailed), new[] { GeodesicBenchmarkWorkload.A10000Detailed });

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP2_C10000() => Run(nameof(RunP2_C10000), new[] { GeodesicBenchmarkWorkload.C10000 });

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP2_D2_11000() => Run(nameof(RunP2_D2_11000), new[] { GeodesicBenchmarkWorkload.D2Mixed });

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP2_D2_33000() => Run(nameof(RunP2_D2_33000), new[] { GeodesicBenchmarkWorkload.D2Stress });

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP2_ScreeningCampaign() => Run(nameof(RunP2_ScreeningCampaign), GeodesicBenchmarkWorkload.Matrix);

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP2_FormalAcceptanceCampaign() => Run(nameof(RunP2_FormalAcceptanceCampaign), GeodesicBenchmarkWorkload.Matrix, formal: true);

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP2b_A10000_Basic() => Run(nameof(RunP2b_A10000_Basic),
        new[] { GeodesicBenchmarkWorkload.A10000Basic }, axis: GeodesicBenchmarkAxis.PassiveRadialPose);

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP2b_A10000_Detailed() => Run(nameof(RunP2b_A10000_Detailed),
        new[] { GeodesicBenchmarkWorkload.A10000Detailed }, axis: GeodesicBenchmarkAxis.PassiveRadialPose);

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP2b_ScreeningCampaign() => Run(nameof(RunP2b_ScreeningCampaign),
        GeodesicBenchmarkWorkload.Matrix, axis: GeodesicBenchmarkAxis.PassiveRadialPose);

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP2b_FormalAcceptanceCampaign() => Run(nameof(RunP2b_FormalAcceptanceCampaign),
        GeodesicBenchmarkWorkload.Matrix, formal: true, axis: GeodesicBenchmarkAxis.PassiveRadialPose);

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP3a_C10000_Basic() => Run(nameof(RunP3a_C10000_Basic),
        new[] { GeodesicBenchmarkWorkload.C10000 }, axis: GeodesicBenchmarkAxis.ActiveMovement);

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP3a_C10000_Detailed() => Run(nameof(RunP3a_C10000_Detailed),
        new[] { GeodesicBenchmarkWorkload.C10000Detailed }, axis: GeodesicBenchmarkAxis.ActiveMovement);

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP3b_Profile_A10000_Detailed() => Run(nameof(RunP3b_Profile_A10000_Detailed),
        new[] { GeodesicBenchmarkWorkload.A10000Detailed }, axis: GeodesicBenchmarkAxis.LifecycleProfile,
        requiredEnvironment: GeodesicBenchmarkEnvironment.Headless);

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP3b_Profile_D2_33000_Basic() => Run(nameof(RunP3b_Profile_D2_33000_Basic),
        new[] { GeodesicBenchmarkWorkload.D2Stress }, axis: GeodesicBenchmarkAxis.LifecycleProfile,
        requiredEnvironment: GeodesicBenchmarkEnvironment.Headless);

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP3b_Profile_D2_33000_Detailed() => Run(nameof(RunP3b_Profile_D2_33000_Detailed),
        new[] { GeodesicBenchmarkWorkload.D2StressDetailed }, axis: GeodesicBenchmarkAxis.LifecycleProfile,
        requiredEnvironment: GeodesicBenchmarkEnvironment.Headless);

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP3b_Rendered_A10000_Detailed() => Run(nameof(RunP3b_Rendered_A10000_Detailed),
        new[] { GeodesicBenchmarkWorkload.A10000Detailed }, axis: GeodesicBenchmarkAxis.LifecycleProfile,
        requiredEnvironment: GeodesicBenchmarkEnvironment.Rendered);

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP3b_Rendered_D2_33000_Basic() => Run(nameof(RunP3b_Rendered_D2_33000_Basic),
        new[] { GeodesicBenchmarkWorkload.D2Stress }, axis: GeodesicBenchmarkAxis.LifecycleProfile,
        requiredEnvironment: GeodesicBenchmarkEnvironment.Rendered);

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP3b_Rendered_D2_33000_Detailed() => Run(nameof(RunP3b_Rendered_D2_33000_Detailed),
        new[] { GeodesicBenchmarkWorkload.D2StressDetailed }, axis: GeodesicBenchmarkAxis.LifecycleProfile,
        requiredEnvironment: GeodesicBenchmarkEnvironment.Rendered);

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP6a_D2_33000() => Run(nameof(RunP6a_D2_33000),
        new[] { GeodesicBenchmarkWorkload.D2Stress }, axis: GeodesicBenchmarkAxis.VisualProfile);

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP6a_Preparation_D2_33000_Basic() => Run(nameof(RunP6a_Preparation_D2_33000_Basic),
        new[] { GeodesicBenchmarkWorkload.D2Stress }, axis: GeodesicBenchmarkAxis.VisualPreparation);

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP6a_PreparationReverse() => Run(nameof(RunP6a_PreparationReverse),
        new[] { GeodesicBenchmarkWorkload.D2Stress }, axis: GeodesicBenchmarkAxis.VisualPreparation, optimizedFirst: true);

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP6a_FrameTail() => Run(nameof(RunP6a_FrameTail),
        new[] { GeodesicBenchmarkWorkload.D2Stress }, axis: GeodesicBenchmarkAxis.VisualTailGuard);

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP6b_Visibility() => Run(nameof(RunP6b_Visibility),
        new[] { GeodesicBenchmarkWorkload.D2Stress }, axis: GeodesicBenchmarkAxis.VisibilityProfile,
        requiredEnvironment: GeodesicBenchmarkEnvironment.Rendered);

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP4a_Hud() => Run(nameof(RunP4a_Hud),
        new[] { GeodesicBenchmarkWorkload.D2Stress }, axis: GeodesicBenchmarkAxis.HudFeasibility,
        requiredEnvironment: GeodesicBenchmarkEnvironment.Rendered);

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunP5_Mix() => Run(nameof(RunP5_Mix), new[] { GeodesicBenchmarkWorkload.D2Transport },
        axis: GeodesicBenchmarkAxis.SuspendedMixing, requiredEnvironment: GeodesicBenchmarkEnvironment.Headless);

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunFinalD2() => Run(nameof(RunFinalD2), new[] { GeodesicBenchmarkWorkload.D2Stress },
        axis: GeodesicBenchmarkAxis.ProductionBaseline, requiredEnvironment: GeodesicBenchmarkEnvironment.Rendered);

    [UnityTest, Explicit(OptIn), Timeout(FrameworkTimeoutMs)]
    public IEnumerator RunFinalFast() => Run(nameof(RunFinalFast), new[] { GeodesicBenchmarkWorkload.D2Transport },
        axis: GeodesicBenchmarkAxis.ProductionBaseline, requiredEnvironment: GeodesicBenchmarkEnvironment.Headless);

    internal static PassiveMovementExecutionMode[] CaptureOrder(bool includeSequential, int repetition)
    {
        var order = includeSequential ? new[] { Reference, Parallel, PassiveMovementExecutionMode.BurstSequential } : new[] { Reference, Parallel };
        if (repetition % 2 == 0) Array.Reverse(order);
        return order;
    }

    // Pin historical preparation for axes that do not compare it, independently of the gameplay default.
    private static SimulationStartupProfiles.ExperimentSettings CaptureExperiments(bool detailed, PassiveMovementExecutionMode backend,
        PassiveRadialPoseExecutionMode radialPose, ActiveMovementExecutionMode activeMovement = ActiveMovementExecutionMode.ReferenceManaged,
        VisualPreparationExecutionMode visualPreparation = VisualPreparationExecutionMode.ReferenceManaged) =>
        new SimulationStartupProfiles.ExperimentSettings(detailed, LifecycleThermalSamplingMode.Optimized,
            LifecycleThermalExecutionMode.OptimizedManaged, new PassiveMovementOptions { Mode = backend, BatchSize = 64, MinimumNativeCount = 0 },
            radialPose, activeMovement, visualPreparation);

    internal static IEnumerable<SimulationStartupProfiles.ExperimentSettings> CaptureVariants(GeodesicBenchmarkAxis axis,
        bool detailed, bool includeSequential, int repetition, bool optimizedFirst = false)
    {
        if (axis == GeodesicBenchmarkAxis.VisualPreparation)
        {
            var order = new[] { VisualPreparationExecutionMode.ReferenceManaged, VisualPreparationExecutionMode.OptimizedManaged };
            if (optimizedFirst) Array.Reverse(order);
            foreach (var mode in order)
                yield return CaptureExperiments(false, Parallel, PassiveRadialPoseExecutionMode.OptimizedManaged, visualPreparation: mode);
        }
        else if (axis == GeodesicBenchmarkAxis.VisualTailGuard)
            yield return CaptureExperiments(false, Parallel, PassiveRadialPoseExecutionMode.OptimizedManaged);
        else if (axis == GeodesicBenchmarkAxis.VisualProfile)
        {
            yield return CaptureExperiments(false, Parallel, PassiveRadialPoseExecutionMode.OptimizedManaged);
            yield return CaptureExperiments(true, Parallel, PassiveRadialPoseExecutionMode.OptimizedManaged);
        }
        else if (axis == GeodesicBenchmarkAxis.LifecycleProfile)
        {
            yield return CaptureExperiments(detailed, Parallel, PassiveRadialPoseExecutionMode.OptimizedManaged);
        }
        else if (axis == GeodesicBenchmarkAxis.VisibilityProfile || axis == GeodesicBenchmarkAxis.HudFeasibility ||
            axis == GeodesicBenchmarkAxis.SuspendedMixing || axis == GeodesicBenchmarkAxis.ProductionBaseline)
        {
            var production = CaptureExperiments(false, Parallel, PassiveRadialPoseExecutionMode.OptimizedManaged,
                visualPreparation: VisualPreparationExecutionMode.OptimizedManaged);
            yield return production;
            if (axis == GeodesicBenchmarkAxis.SuspendedMixing) yield return production;
        }
        else if (axis == GeodesicBenchmarkAxis.ActiveMovement)
        {
            var order = new[] { ActiveMovementExecutionMode.ReferenceManaged, ActiveMovementExecutionMode.OptimizedManaged };
            if (repetition % 2 == 0) Array.Reverse(order);
            foreach (var active in order) yield return CaptureExperiments(detailed, Parallel, PassiveRadialPoseExecutionMode.OptimizedManaged, active);
        }
        else if (axis == GeodesicBenchmarkAxis.PassiveRadialPose)
        {
            var order = new[] { PassiveRadialPoseExecutionMode.ReferenceManaged, PassiveRadialPoseExecutionMode.OptimizedManaged };
            if (repetition % 2 == 0) Array.Reverse(order);
            foreach (var radialPose in order) yield return CaptureExperiments(detailed, Parallel, radialPose);
        }
        else
        {
            foreach (var backend in CaptureOrder(includeSequential, repetition))
                yield return CaptureExperiments(detailed, backend, PassiveRadialPoseExecutionMode.ReferenceManaged);
        }
    }

    private IEnumerator Run(string entry, GeodesicBenchmarkWorkload[] workloads, bool smoke = false, bool formal = false,
        GeodesicBenchmarkAxis axis = GeodesicBenchmarkAxis.PassiveHorizontal, bool optimizedFirst = false, string requiredEnvironment = null)
    {
        campaign = new BenchmarkCampaign(entry, workloads, smoke, formal, axis, requiredEnvironment);
        using var run = campaign.Execute(optimizedFirst).GetEnumerator();
        while (true)
        {
            bool more;
            try { more = run.MoveNext(); }
            catch (Exception exception)
            {
                campaign.Interrupt(exception.Message);
                throw;
            }
            if (!more) yield break;
            yield return run.Current;
        }
    }

    [UnityTearDown]
    public IEnumerator CleanUpBenchmark()
    {
        if (campaign == null) yield break;
        var owned = campaign;
        campaign = null;
        try
        {
            foreach (object frame in owned.CleanUpInterrupted()) yield return frame;
        }
        finally { owned.Unsubscribe(); }
    }

    private sealed class BenchmarkCampaign
    {
        private const string ScenePath = "Assets/PlanetScene.unity";
        private const string Tag = "[SimulaVitBenchmark]";
        private const int AlignmentWindows = 2;

        private sealed class Workload
        {
            public string profileName, originalProfile;
            public SimulationStartupConfig profile, settings;
        }

        private sealed class Result
        {
            public GeodesicBenchmarkReport.Capture capture;
            public GeodesicBenchmarkMeasurements.Row[] measuredRows;
            public string geometry, environment;
            public SuspendedCheckpoints suspended;
        }

        private readonly GeodesicBenchmarkWorkload[] definitions;
        private readonly GeodesicBenchmarkSettings settings;
        private readonly GeodesicBenchmarkReport report;
        private readonly GeodesicBenchmarkAxis axis;
        private readonly bool smoke, formal, headless, commandLine;
        private readonly string measurementEnvironment, timestepPolicy, requiredEnvironment;
        private int FramesPerWindow => headless ? (smoke ? 30 : ChecksSuspendedInventory ? 60 : 150) : 0;
        private bool ComparesRadialPose => axis == GeodesicBenchmarkAxis.PassiveRadialPose;
        private bool ComparesActive => axis == GeodesicBenchmarkAxis.ActiveMovement;
        private bool ProfilesLifecycle => axis == GeodesicBenchmarkAxis.LifecycleProfile;
        private bool ProfilesVisibility => axis == GeodesicBenchmarkAxis.VisibilityProfile;
        private bool ProfilesHud => axis == GeodesicBenchmarkAxis.HudFeasibility;
        private bool ComparesSuspendedMixing => axis == GeodesicBenchmarkAxis.SuspendedMixing;
        private bool RecordsProduction => axis == GeodesicBenchmarkAxis.ProductionBaseline;
        private bool ChecksSuspendedInventory => ComparesSuspendedMixing || (RecordsProduction && headless);
        private bool ProfilesVisualSync => axis == GeodesicBenchmarkAxis.VisualProfile;
        private bool ComparesPreparation => axis == GeodesicBenchmarkAxis.VisualPreparation;
        private bool GuardsTail => axis == GeodesicBenchmarkAxis.VisualTailGuard;
        private bool RequiresVisualWork => ProfilesVisualSync || ComparesPreparation || GuardsTail || ProfilesVisibility || ProfilesHud;
        private bool RequiresCameraEvidence => !headless && (commandLine || RequiresVisualWork || ComparesActive || ProfilesLifecycle || RecordsProduction);
        private Workload[] workloads;
        private Result lastResult;
        private GeodesicBenchmarkReport.Capture activeCapture;
        private SimulationStartupController startup;
        private ReplicatorManager manager;
        private PlanetGenerator planet;
        private SimulationPerformanceAnalyzer analyzer;
        private RandomMusicPlayer music;
        private Camera captureCamera;
        private int renderedCameraFrames, latestRenderedFrame;
        private Scene previousScene, worldScene;
        private AsyncOperation sceneOperation;
        private AsyncOperation unloadUnusedAssets;
        private bool unloading, menuCleared, globalStateOwned, ended, interrupted;
        private Random.State previousRandom;
        private float previousTimeScale;
        private (int Width, int Height, FullScreenMode Mode)? previousScreen;
        private SimulationStartupConfig menuConfig;
        private SimulationStartupProfiles.ExperimentSettings menuExperiments;
        private double captureStarted;

        public BenchmarkCampaign(string entry, GeodesicBenchmarkWorkload[] definitions, bool smoke, bool formal,
            GeodesicBenchmarkAxis axis, string requiredEnvironment)
        {
            this.definitions = definitions;
            this.smoke = smoke;
            this.formal = formal;
            this.axis = axis;
            this.requiredEnvironment = requiredEnvironment;
            measurementEnvironment = GeodesicBenchmarkEnvironment.ParseSelection(Environment.GetEnvironmentVariable(GeodesicBenchmarkEnvironment.PolicyVariable));
            headless = measurementEnvironment == GeodesicBenchmarkEnvironment.Headless;
            timestepPolicy = headless ? GeodesicBenchmarkEnvironment.Fixed : GeodesicBenchmarkEnvironment.Adaptive;
            string root = Path.Combine(Application.persistentDataPath, "BenchmarkResults");
            string output = Environment.GetEnvironmentVariable(GeodesicBenchmarkEnvironment.OutputVariable);
            commandLine = !string.IsNullOrEmpty(output);
            // Lifecycle profiles use the selected environment's default limits and the saved workload profile.
            settings = GeodesicBenchmarkSettings.Load(root, smoke, headless && !formal,
                useOverrides: !ProfilesLifecycle && !RequiresVisualWork && !ChecksSuspendedInventory && !RecordsProduction);
            if (ChecksSuspendedInventory) settings.maximumCaptureRealSeconds = 240;
            if (ComparesActive)
            {
                settings.seed = 283;
                settings.repetitions = 1;
                settings.includeBurstSequential = false;
                settings.workloads = Array.Empty<GeodesicBenchmarkSettings.WorkloadOverride>();
            }
            report = new GeodesicBenchmarkReport(commandLine ? output : root, entry, definitions, settings, smoke, formal, axis,
                measurementEnvironment, timestepPolicy, FramesPerWindow, invocationRoot: commandLine);
            Application.quitting += OnQuitting;
#if UNITY_EDITOR
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
#endif
            Debug.Log($"{Tag} {entry} started. Output {report.DirectoryPath}");
        }

        public IEnumerable<object> Execute(bool optimizedFirst)
        {
            Require(requiredEnvironment == null || measurementEnvironment == requiredEnvironment,
                headless ? "This entry requires the rendered environment."
                    : "Use the Headless launcher for this fixed-step entry or select the corresponding RunP3b_Rendered entry.");
            Require(!(RequiresVisualWork || (!headless && (ComparesActive || ProfilesLifecycle || RecordsProduction))) || GeodesicBenchmarkEnvironment.SupportsRenderedProfiling(headless,
                Application.isEditor, Application.isBatchMode, Application.platform, SystemInfo.graphicsDeviceType, SystemInfo.supportsInstancing),
                "Rendered profiling requires GPU instancing and an active graphics device in interactive Editor PlayMode or a graphical Windows test Player.");
            Require(headless == (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null), headless
                ? "A headless benchmark requires the Null graphics device. Launch with -batchmode -nographics."
                : "A rendered benchmark requires an active graphics device.");
            Require(BurstCompiler.IsEnabled, "Burst compilation is disabled. Enable Burst before running this benchmark.");
            if (!headless && (ProfilesVisibility || ProfilesHud || RecordsProduction) && !Application.isEditor)
            {
                Require(SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D11,
                    "This capture requires Direct3D 11 in the Windows test Player.");
                if (Screen.width != 1024 || Screen.height != 768 || Screen.fullScreenMode != FullScreenMode.Windowed)
                {
                    previousScreen = (Screen.width, Screen.height, Screen.fullScreenMode);
                    foreach (var frame in SetPlayerScreen(1024, 768, FullScreenMode.Windowed)) yield return frame;
                }
            }
            for (int index = 0; index < definitions.Length; index++)
            {
                var definition = definitions[index];
                int repetitions = settings.repetitions;
                if (formal && definition == GeodesicBenchmarkWorkload.A10000Basic)
                    repetitions = ComparesRadialPose ? 3 : Math.Max(3, repetitions);
                for (int repeat = 0; repeat < repetitions; repeat++)
                {
                    int repetition = repeat + 1;
                    var results = new List<Result>(3);
                    foreach (var experiments in CaptureVariants(axis, definition.Detailed, settings.includeBurstSequential, repetition, optimizedFirst))
                    {
                        foreach (object frame in RunCapture(index, repetition, experiments, ComparesSuspendedMixing && results.Count == 1))
                            yield return frame;
                        results.Add(lastResult);
                    }
                    if (ProfilesLifecycle || GuardsTail || ProfilesVisibility || ProfilesHud || RecordsProduction) continue;
                    Result reference = results.Single(result => axis switch
                    {
                        GeodesicBenchmarkAxis.ActiveMovement => result.capture.experiments.ActiveMovement == ActiveMovementExecutionMode.ReferenceManaged,
                        GeodesicBenchmarkAxis.PassiveRadialPose => result.capture.experiments.PassiveRadialPose == PassiveRadialPoseExecutionMode.ReferenceManaged,
                        GeodesicBenchmarkAxis.VisualProfile => !result.capture.experiments.detailedGeodesicProfiling,
                        GeodesicBenchmarkAxis.VisualPreparation => result.capture.experiments.VisualPreparation == VisualPreparationExecutionMode.ReferenceManaged,
                        GeodesicBenchmarkAxis.SuspendedMixing => result.capture.suspendedMixing == "ReferenceManaged",
                        _ => result.capture.experiments.PassiveMovement.Mode == Reference
                    });
                    foreach (Result candidate in results.Where(result => result != reference))
                    {
                        Require(reference.geometry == candidate.geometry && reference.environment == candidate.environment,
                            $"{definition.Id} repetition {repetition} changed geometry or runtime environment between captures.");
                        var comparison = GeodesicBenchmarkMeasurements.Compare(reference.measuredRows, candidate.measuredRows, definition, settings, smoke, headless, ComparesActive);
                        if (ProfilesVisualSync && comparison.Qualification == "matched")
                        {
                            GeodesicBenchmarkMeasurements.CheckVisualProfile(comparison.Reference, detailed: false);
                            GeodesicBenchmarkMeasurements.CheckVisualProfile(comparison.Candidate, detailed: true);
                        }
                        if (ComparesPreparation && comparison.Qualification == "matched")
                        {
                            GeodesicBenchmarkMeasurements.CheckPreparation(comparison.Reference, reference.capture.experiments.VisualPreparation);
                            GeodesicBenchmarkMeasurements.CheckPreparation(comparison.Candidate, candidate.capture.experiments.VisualPreparation);
                        }
                        report.Pair(reference.capture, candidate.capture, comparison);
                        if (ComparesSuspendedMixing)
                        {
                            Require(comparison.Qualification == "matched", $"P5 matched-work qualification failed: {comparison.Qualification}.");
                            reference.suspended.VerifyMatch(candidate.suspended);
                        }
                    }
                }
            }
            foreach (var frame in RestorePlayerScreen()) yield return frame;
            report.End("completed");
            ended = true;
            Debug.Log($"{Tag} Campaign completed. Output {report.DirectoryPath}");
        }

        private IEnumerable<object> RunCapture(int index, int repetition, SimulationStartupProfiles.ExperimentSettings experiments,
            bool cacheSuspendedNodeValues)
        {
            var definition = definitions[index];
            var overrides = settings.For(definition);
            string profileName = string.IsNullOrEmpty(overrides?.profile) ? definition.Profile : overrides.profile;
            int speed = CaptureSpeed(definition, overrides?.speedMultiplier ?? 0);
            bool detailed = experiments.detailedGeodesicProfiling;
            string level = detailed ? "Detailed" : "Basic";
            var backend = experiments.PassiveMovement.Mode;
            var radialPose = experiments.PassiveRadialPose;
            var active = experiments.ActiveMovement;
            var preparation = experiments.VisualPreparation;
            string suspendedMode = cacheSuspendedNodeValues ? "CachedNodeValues" : "ReferenceManaged";
            string variant = ComparesSuspendedMixing ? suspendedMode : ComparesPreparation ? preparation.ToString()
                : ComparesActive ? active.ToString() : ComparesRadialPose ? radialPose.ToString() : backend.ToString();
            string stem = FormattableString.Invariant($"{definition.Id}_{variant}_r{repetition:D2}_seed{settings.seed}_{level}");
            var capture = new GeodesicBenchmarkReport.Capture
            {
                workload = definition.Id, workloadIndex = index + 1, workloadCount = definitions.Length, repetition = repetition,
                profile = profileName, recordingLevel = level, backend = backend.ToString(), seed = settings.seed, speed = speed,
                radialPose = radialPose.ToString(),
                activeMovement = active.ToString(),
                visualPreparation = preparation.ToString(),
                suspendedMixing = ComparesSuspendedMixing || RecordsProduction ? suspendedMode : null,
                measurementEnvironment = measurementEnvironment, timestepPolicy = timestepPolicy,
                framesPerWindow = FramesPerWindow,
                targetPopulation = definition.TargetPopulation,
                csvFile = stem + ".csv", configFile = stem + ".config.json", status = "starting", cleanup = "pending",
                experiments = experiments
            };
            activeCapture = capture;
            captureStarted = Time.realtimeSinceStartupAsDouble;
            report.Start(capture);
            LogCapture("loading fresh PlanetScene");

            Require(!SceneManager.GetSceneByPath(ScenePath).isLoaded && Object.FindFirstObjectByType<SimulationStartupController>() == null &&
                Object.FindFirstObjectByType<RandomMusicPlayer>() == null && Camera.allCamerasCount == 0,
                "Benchmark startup requires the isolated PlayMode Test Runner scene.");
            previousScene = SceneManager.GetActiveScene();
            previousRandom = Random.state;
            previousTimeScale = Time.timeScale;
            globalStateOwned = true;
            menuCleared = false;
            Random.InitState(settings.seed);
            SceneManager.sceneLoaded += OnSceneLoaded;
            sceneOperation = SceneManager.LoadSceneAsync(ScenePath, LoadSceneMode.Additive);
            Require(sceneOperation != null, "Cannot load PlanetScene from the Player build scene list.");
            while (!sceneOperation.isDone)
            {
                CheckDeadline("loading PlanetScene");
                yield return null;
            }
            sceneOperation = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Require(worldScene.isLoaded && worldScene == SceneManager.GetActiveScene(), "PlanetScene did not become the active world.");
            FindWorldObjects();
            Require(startup != null && manager != null && planet != null, "PlanetScene is missing its startup, simulation manager or generator.");
            while (!startup.HasEnteredStartupMenu)
            {
                CheckDeadline("initializing the startup menu");
                yield return null;
            }
            analyzer = startup.PerformanceAnalyzer;
            Require(analyzer != null, "PlanetScene is missing its performance analyzer.");
            ResolveProfiles();
            Workload workload = workloads[index];
            string startupSavePath = startup.BenchmarkStartupSavePath;
            string startupSave = ReadOptionalFile(startupSavePath);
            Camera camera = SetCamera();
            menuConfig = startup.CurrentConfig;
            menuExperiments = startup.StartupExperiments;
            if (RecordsProduction) manager.ConfigureHudMeasurement(null, reuseStatistics: true);
            startup.StartBenchmark(workload.profile, workload.settings, workload.profileName, capture.experiments, report.DirectoryPath, stem,
                measurementEnvironment, timestepPolicy, FramesPerWindow, RequiresVisualWork,
                includeBenchmarkWork: (ProfilesLifecycle || ProfilesVisibility || RecordsProduction) && !headless);
            while (!startup.StartupComplete)
            {
                Require(!startup.GenerationFailed, "Planet generation failed. See the startup exception in the Console.");
                CheckDeadline("generating the world");
                yield return null;
            }
            CheckDeadline("finishing world generation");
            Require(manager.IsInitializedForSimulation && manager.enableRendering != headless && planet.HasRuntimeDescriptor && planet.GeodesicTopology != null &&
                manager.SimulationSpeedMultiplier == speed && analyzer.ActiveCsvOutputPath != null,
                "Startup completed without the initialized Geodesic workload, expected rendering policy, requested speed or active CSV.");

            if (headless) DisableRuntimePresentation();
            else Require(settings.cameraDistance > planet.MaximumSurfaceRadius, "Benchmark camera distance must clear the generated terrain.");
            var resources = planet.GetComponent<GeodesicOceanResourceField>();
            if (RecordsProduction)
            {
                resources.CacheSuspendedNodeValues = false;
                capture.hudPopulationStatistics = headless ? "Disabled for headless" : "SameFrameSnapshot";
                capture.managedUsedBeforeWarmup = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
                capture.resourceRuntimeBytes = resources.ApproximateRuntimeMemoryBytes;
                capture.transportCacheBytes = resources.TransportCacheMemoryBytes;
            }
            var suspended = ChecksSuspendedInventory ? new SuspendedCheckpoints(planet, cacheSuspendedNodeValues) : null;
            capture.environment = GeodesicBenchmarkEnvironment.Read(camera, manager, headless);
            if (RequiresVisualWork || (RecordsProduction && !headless))
            {
                var mesh = manager.replicatorMesh;
                var material = manager.replicatorMaterial;
                Require(mesh != null && mesh.subMeshCount > 0 && material != null && material.enableInstancing &&
                    SystemInfo.supportsInstancing && (camera.cullingMask & 1) != 0, "The benchmark camera or assets cannot render the instanced organism batches.");
                capture.organismMesh = mesh.name;
                capture.organismMeshVertices = mesh.vertexCount;
                capture.organismMeshIndices = (int)mesh.GetIndexCount(0);
                capture.organismShader = material.shader.name;
            }
            if (!Application.isEditor && !headless && (ComparesPreparation || GuardsTail || ProfilesVisibility || ProfilesHud || RecordsProduction))
                Require(SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D11 &&
                    capture.environment.gameViewWidth == 1024 && capture.environment.gameViewHeight == 768 &&
                    capture.environment.screenWidth == 1024 && capture.environment.screenHeight == 768,
                    "Visual preparation comparison requires the historical 1024×768 Direct3D 11 setup.");
            Require(headless || (capture.environment.gameViewWidth > 0 && capture.environment.gameViewHeight > 0), "The Game View has no render area.");
            capture.startupRealSeconds = Time.realtimeSinceStartupAsDouble - captureStarted;
            capture.csvFile = Path.GetFileName(analyzer.ActiveCsvOutputPath);
            capture.configFile = Path.GetFileName(SimulationStartupController.StartupCaptureSnapshotPath(capture.csvFile));
            Require(File.Exists(Path.Combine(report.DirectoryPath, capture.configFile)), "Startup did not write the companion configuration.");
            Require(SimulationStartupController.SerializeSavedConfig(startup.CurrentConfig) == SimulationStartupController.SerializeSavedConfig(workload.settings),
                "The startup controller applied a configuration different from the resolved workload.");
            string environment = JsonUtility.ToJson(capture.environment);
            capture.warmupSimulatedAge = smoke ? Math.Max(settings.warmupSimulatedAge, workload.settings.geodesicBiologySpawnDelaySeconds + 1) : settings.warmupSimulatedAge;
            capture.recorderIntervalSeconds = workload.settings.performanceSummaryIntervalSeconds;
            capture.status = "capturing";
            report.RefreshCapture(capture);
            LogCapture(FormattableString.Invariant($"startup complete after {capture.startupRealSeconds:F2}s. Recording {capture.csvFile}"));

            int observed = 0, extraWindows = 0;
            double real = 0, firstAge = 0;
            int measuredRenderStart = 0, measuredFrameStart = 0;
            bool minimaMet = false;
            GeodesicVisibilityCapture visibility = ProfilesVisibility ? new GeodesicVisibilityCapture(manager, planet, camera) : null;
            while (!GuardsTail && !ProfilesHud)
            {
                CheckDeadline("warming up or collecting complete measurement windows");
                var window = analyzer.LatestCompletedWindow;
                if (window.Number != observed)
                {
                    if (window.Number != observed + 1 || analyzer.CsvWriteFailed)
                        throw new InvalidOperationException($"Expected recorder window {observed + 1} but observed {window.Number}. " +
                            $"CSV write failed: {analyzer.CsvWriteFailed}.");
                    if (!capture.environment.MatchesWindow(camera, manager, speed))
                        throw new InvalidOperationException($"The scene, speed or environment changed in window {window.Number}. " +
                            $"Expected speed {speed}; observed {manager.SimulationSpeedMultiplier}. " +
                            $"Observed environment {JsonUtility.ToJson(GeodesicBenchmarkEnvironment.Read(camera, manager, headless))}");
                    Require(!RequiresCameraEvidence || renderedCameraFrames > 0,
                        "The benchmark camera did not render. Keep the Game View visible or use the graphical Windows test Player.");
                    observed = window.Number;
                    if (suspended != null && window.Number % 4 == 0) suspended.Record(planet, window.Number);
                    if (window.SimulatedStart >= capture.warmupSimulatedAge && window.RealStart >= analyzer.CaptureStartRealTime + settings.warmupRealSeconds)
                    {
                        Require(window.SimulatedEnd > window.SimulatedStart, "The simulation clock stopped during a measurement window.");
                        if (capture.firstMeasuredWindow == 0)
                        {
                            firstAge = window.SimulatedStart;
                            capture.firstMeasuredWindow = window.Number;
                            measuredRenderStart = renderedCameraFrames;
                            measuredFrameStart = Time.frameCount;
                            if (visibility != null) manager.SetVisibilityBatchObserver(visibility.Observe);
                        }
                        capture.lastMeasuredWindow = window.Number;
                        real += window.RealSeconds;
                        if (minimaMet) extraWindows++;
                        int count = capture.lastMeasuredWindow - capture.firstMeasuredWindow + 1;
                        minimaMet = count >= (smoke ? 2 : 3) && real >= settings.minimumMeasuredRealSeconds &&
                            window.SimulatedEnd >= settings.targetSimulatedAge && window.SimulatedEnd - firstAge >= settings.minimumMeasuredSimulatedSeconds;
                        if (minimaMet && extraWindows >= (smoke || ProfilesLifecycle || ProfilesVisibility ? 0 : AlignmentWindows)) break;
                    }
                }
                yield return null;
            }

            if (GuardsTail)
            {
                foreach (var frame in RunTailBlocks(camera, capture)) yield return frame;
                measuredRenderStart = latestTailRenderStart;
                measuredFrameStart = latestTailFrameStart;
            }
            if (ProfilesHud)
            {
                foreach (var frame in RunHudBlocks(camera, capture)) yield return frame;
                measuredRenderStart = latestTailRenderStart;
                measuredFrameStart = latestTailFrameStart;
            }
            // Stop the recorder before result parsing or Unity scene teardown enters the frame samples.
            if (visibility != null) manager.SetVisibilityBatchObserver(null);
            StopRecorder();
            if (RecordsProduction)
            {
                Require(!resources.CacheSuspendedNodeValues, "The production capture did not retain reference suspended mixing.");
                capture.managedUsedAfterMeasurement = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
            }
            if (suspended != null)
            {
                capture.suspendedCheckpointFile = stem + ".minerals.json";
                File.WriteAllText(Path.Combine(report.DirectoryPath, capture.suspendedCheckpointFile), JsonUtility.ToJson(suspended, true));
            }
            capture.renderedCameraFrames = renderedCameraFrames - measuredRenderStart;
            Require(!RequiresCameraEvidence || capture.renderedCameraFrames >= Math.Max(1, Time.frameCount - measuredFrameStart - 1),
                "The benchmark camera did not render throughout the measured interval.");
            Require(environment == JsonUtility.ToJson(GeodesicBenchmarkEnvironment.Read(camera, manager, headless)), "The benchmark environment changed before capture ended.");
            string geometry = SimulationStartupController.ReadGeodesicCaptureGeometry(Path.Combine(report.DirectoryPath, capture.csvFile),
                workload.settings, workload.profileName, capture.experiments, measurementEnvironment, timestepPolicy);
            var rows = ReadCapture();
            GeodesicBenchmarkMeasurements.CheckBackend(rows, backend, speed, detailed, radialPose, active);
            if (ComparesActive || ProfilesLifecycle || ProfilesVisibility || ProfilesHud || RecordsProduction)
                GeodesicBenchmarkMeasurements.CheckRecordingContext(rows, measurementEnvironment, timestepPolicy, capture.environment.context, level);
            if (ProfilesHud)
            {
                var ready = rows.Where(row => row.Start >= capture.warmupSimulatedAge).ToArray();
                Require(ready.Length >= 3, "HUD warmup did not record enough populated context windows.");
                capture.firstMeasuredWindow = ready[0].Number;
                capture.lastMeasuredWindow = ready[^1].Number;
            }
            var measured = GuardsTail ? rows.ToArray() : MeasuredRows(rows);
            if (headless) GeodesicBenchmarkMeasurements.CheckHeadlessWindows(measured, FramesPerWindow, speed);
            var stats = new GeodesicBenchmarkMeasurements.Statistics(measured);
            if (ComparesActive)
                Require(active == ActiveMovementExecutionMode.OptimizedManaged
                    ? stats.Metrics["active_optimized_slots"] is > 0
                    : stats.Metrics["active_reference_slots"] is > 0,
                    "C10000 did not exercise the selected active movement path.");
            Require(stats.Real + 0.00005 * measured.Length >= settings.minimumMeasuredRealSeconds && stats.Steps > 0 && stats.Simulated > 0 &&
                stats.Metrics["population_avg"] is > 0 && stats.Metrics["passive_horizontal_due_inputs"] is > 0 &&
                stats.Metrics["simulation_ms_per_step"] is > 0,
                "The finalized CSV has no usable simulation, population, or horizontal backend work in the measurement range.");
            Require(!headless || stats.Metrics["lifecycle_ms_per_step"] is > 0,
                "Headless capture did not record lifecycle CPU work.");
            if (ProfilesLifecycle || ProfilesVisibility || RecordsProduction)
            {
                var qualified = GeodesicBenchmarkMeasurements.QualifyLifecycleProfile(measured, definition, settings, FramesPerWindow);
                capture.firstQualifiedWindow = qualified.Rows[0].Number;
                capture.lastQualifiedWindow = qualified.Rows[^1].Number;
                capture.qualifiedMetrics = GeodesicBenchmarkReport.Measurements(qualified);
                if (visibility != null)
                {
                    GeodesicBenchmarkMeasurements.CheckPreparation(qualified, preparation);
                    visibility.Write(report.DirectoryPath, qualified.Start, qualified.End);
                    capture.visibilityFile = GeodesicVisibilityCapture.ArtifactName;
                    capture.visualPreparationActualMode = preparation.ToString();
                }
            }
            if (ProfilesVisualSync) GeodesicBenchmarkMeasurements.CheckVisualProfile(stats, detailed);
            if ((ComparesActive || ProfilesLifecycle || RecordsProduction) && !headless)
            {
                foreach (var row in measured) GeodesicBenchmarkMeasurements.ValidatePreparationCounters(row, preparation);
                if (RecordsProduction)
                    Require(stats.Metrics["ReplicatorManager.VisualSync_avg_ms"] is > 0 &&
                        stats.Metrics["ReplicatorRenderSystem.RenderAgents_avg_ms"] is > 0,
                        "The production capture did not record organism render submission CPU.");
                capture.visualPreparationActualMode = preparation.ToString();
            }
            if (ProfilesHud)
            {
                GeodesicBenchmarkMeasurements.CheckPreparation(stats, preparation);
                capture.visualPreparationActualMode = preparation.ToString();
            }
            if (ComparesPreparation)
            {
                GeodesicBenchmarkMeasurements.CheckPreparation(stats, preparation);
                capture.visualPreparationActualMode = preparation.ToString();
            }
            LogCapture($"capture complete. Flushed {rows.Count} CSV windows");
            capture.status = "captured";
            report.Finish(capture, stats);
            foreach (object frame in ReleaseWorld()) yield return frame;
            if (RecordsProduction) capture.managedUsedAfterCleanup = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
            var profiles = new SimulationStartupProfiles(Application.persistentDataPath);
            profiles.Load(workload.profileName, workload.profile, out _, out string profileAfterCapture);
            capture.startupFilesPreserved = profileAfterCapture == workload.originalProfile && ReadOptionalFile(startupSavePath) == startupSave;
            Require(capture.startupFilesPreserved, "A saved startup file changed during the benchmark.");
            capture.status = "completed";
            report.RefreshCapture(capture);
            lastResult = new Result { capture = capture, measuredRows = measured, geometry = geometry, environment = environment, suspended = suspended };
            activeCapture = null;
        }

        internal const int TailBlockSize = 258;
        private int latestTailRenderStart, latestTailFrameStart;

        [Serializable]
        private sealed class TailExport
        {
            public SimulationPerformanceAnalyzer.TraceFrame[] frames;
            public int blockSize, transitionFrames;
            public string order, context;
        }

        private IEnumerable<object> RunTailBlocks(Camera camera, GeodesicBenchmarkReport.Capture capture)
        {
            double deadline = captureStarted + 900;
            while (manager.SimulationTimeSeconds < 315 ||
                (manager.SimulationTimeSeconds < 350 && analyzer.LastFlagellarPerStep < 4800))
            {
                Require(Time.realtimeSinceStartupAsDouble < deadline && capture.environment.MatchesWindow(camera, manager, 1),
                    "Tail guard warmup exceeded its deadline or changed its environment.");
                Require(analyzer.LatestCompletedWindow.Number == 0 || renderedCameraFrames > 0,
                    "The tail guard camera did not render during warmup. Keep the Game View visible.");
                yield return null;
            }

            const string order = "ABBA BAAB";
            var modes = order.Replace(" ", "");
            var trace = new SimulationPerformanceAnalyzer.FrameTrace(TailBlockSize * modes.Length);
            latestTailRenderStart = renderedCameraFrames;
            latestTailFrameStart = Time.frameCount;
            analyzer.BenchmarkTrace = trace;
            for (int block = 0; block < modes.Length; block++)
            {
                manager.VisualPreparationMode = modes[block] == 'A'
                    ? VisualPreparationExecutionMode.ReferenceManaged : VisualPreparationExecutionMode.OptimizedManaged;
                while (trace.Count < (block + 1) * TailBlockSize)
                {
                    Require(Time.realtimeSinceStartupAsDouble < deadline && capture.environment.MatchesWindow(camera, manager, 1),
                        "Tail guard exceeded its deadline or changed its environment.");
                    yield return null;
                }
            }
            // Sampling is complete before formatting or disk writes.
            manager.VisualPreparationMode = VisualPreparationExecutionMode.ReferenceManaged;
            capture.frameTraceFile = "frame-tail.json";
            File.WriteAllText(Path.Combine(report.DirectoryPath, capture.frameTraceFile), JsonUtility.ToJson(new TailExport
            {
                frames = trace.Frames, blockSize = TailBlockSize, transitionFrames = 8, order = order, context = capture.environment.context
            }));
        }

        private IEnumerable<object> RunHudBlocks(Camera camera, GeodesicBenchmarkReport.Capture capture)
        {
            const string order = HudRepeatabilityOrder;
            const int transitionFrames = 8, blockSize = TailBlockSize;
            string modes = order.Replace(" ", "");
            manager.ConfigureHudMeasurement(null, reuseStatistics: false);
            double warmupStarted = Time.realtimeSinceStartupAsDouble;
            double warmupStartAge = manager.SimulationTimeSeconds;
            double warmupDeadline = warmupStarted + HudWarmupMaximumRealSeconds;

            using var allocationCounter = Unity.Profiling.ProfilerRecorder.StartNew(
                Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame", 1);
            // Measure the recorder on this runtime well before any retained frame.
            yield return null;
            yield return null;
            var probe = new HudAllocationProbe
            {
                frame = Time.frameCount,
                payloadBytes = 1024 * 1024,
                frameCounterValid = allocationCounter.Valid,
                unityBaselineFrame = allocationCounter.Valid ? allocationCounter.LastValue : -1
            };
            long immediateBefore = allocationCounter.Valid ? allocationCounter.CurrentValue : -1;
            long threadBefore = GC.GetAllocatedBytesForCurrentThread();
            var payload = new byte[probe.payloadBytes];
            probe.threadDelta = GC.GetAllocatedBytesForCurrentThread() - threadBefore;
            probe.unityImmediateDelta = allocationCounter.Valid ? allocationCounter.CurrentValue - immediateBefore : -1;
            yield return null;
            GC.KeepAlive(payload);
            payload = null;
            probe.unityControlFrame = allocationCounter.Valid ? allocationCounter.LastValue : -1;
            bool Detected(long delta) => delta >= probe.payloadBytes && delta <= probe.payloadBytes + 4096;
            var allocationSource = Detected(probe.threadDelta) ? ReplicatorHudMeasurement.AllocationSource.ManagedThread
                : Detected(probe.unityImmediateDelta) ? ReplicatorHudMeasurement.AllocationSource.UnityFrameCounter
                : ReplicatorHudMeasurement.AllocationSource.Unavailable;
            probe.eventSource = allocationSource.ToString();
            if (allocationCounter.Valid && allocationSource != ReplicatorHudMeasurement.AllocationSource.UnityFrameCounter)
                allocationCounter.Stop();
            int stableFrames = 0;
            double minimumFlagellars = 0, maximumFlagellars = 0;
            double age;
            while (true)
            {
                age = manager.SimulationTimeSeconds;
                double flagellars = analyzer.LastFlagellarPerStep;
                Require(capture.environment.MatchesWindow(camera, manager, 1),
                    "The HUD benchmark environment changed during warmup.");
                Require(analyzer.LatestCompletedWindow.Number == 0 || renderedCameraFrames > 0,
                    "The benchmark camera did not render during HUD warmup.");
                if (age > HudWarmupMaximumAge || Time.realtimeSinceStartupAsDouble >= warmupDeadline)
                    throw new InvalidOperationException(FormattableString.Invariant(
                        $"HUD workload did not qualify before the warmup limit. Age {age:F3}, elapsed {Time.realtimeSinceStartupAsDouble - warmupStarted:F3}s, flagellars {flagellars:F0}, consecutive qualifying frames {stableFrames}."));
                stableFrames = AdvanceHudWarmupStreak(stableFrames, age, flagellars);
                minimumFlagellars = stableFrames <= 1 ? flagellars : Math.Min(minimumFlagellars, flagellars);
                maximumFlagellars = stableFrames <= 1 ? flagellars : Math.Max(maximumFlagellars, flagellars);
                if (stableFrames == HudWarmupStableFrames) break;
                yield return null;
            }

            double warmupWallSeconds = Time.realtimeSinceStartupAsDouble - warmupStarted;
            var trace = new SimulationPerformanceAnalyzer.FrameTrace(blockSize * modes.Length);
            var hud = new ReplicatorHudMeasurement(Time.frameCount, trace.Frames.Length, blockSize, transitionFrames,
                modes.Length * HudRequestsPerBlock, allocationSource, allocationCounter);
            latestTailRenderStart = renderedCameraFrames;
            latestTailFrameStart = Time.frameCount;
            analyzer.BenchmarkTrace = trace;
            long usedBefore = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
            long heapBefore = UnityEngine.Profiling.Profiler.GetMonoHeapSizeLong();
            double started = Time.realtimeSinceStartupAsDouble;
            double deadline = started + HudBlockMaximumRealSeconds;
            int collections = GC.CollectionCount(0);
            for (int block = 0; block < modes.Length; block++)
            {
                manager.ConfigureHudMeasurement(hud, modes[block] == 'B');
                int end = (block + 1) * blockSize;
                int request = 0;
                while (trace.Count < end)
                {
                    Require(Time.realtimeSinceStartupAsDouble < deadline && capture.environment.MatchesWindow(camera, manager, 1),
                        "HUD measurement exceeded its deadline or changed its environment.");
                    if (request < HudRequestsPerBlock && trace.Count >= block * blockSize + HudRequestOffset(block, request))
                    {
                        Require(hud.TryRequest(Time.frameCount, block), "A queued HUD response did not repaint before the next request.");
                        request++;
                    }
                    yield return null;
                    int completedCollections = GC.CollectionCount(0);
                    hud.RecordCompletedCollections(Time.frameCount - 1, completedCollections - collections);
                    collections = completedCollections;
                }
            }

            double wallSeconds = Time.realtimeSinceStartupAsDouble - started;
            long usedAfter = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
            long heapAfter = UnityEngine.Profiling.Profiler.GetMonoHeapSizeLong();
            manager.ResetHudMeasurement();
            capture.hudFile = "hud-feasibility.json";
            File.WriteAllText(Path.Combine(report.DirectoryPath, capture.hudFile), JsonUtility.ToJson(new HudExport
            {
                frames = trace.Frames, hud = hud.Frames, events = hud.Events, requests = hud.Requests,
                order = order, context = capture.environment.context, firstHudFrame = hud.FirstFrame,
                blockSize = blockSize, transitionFrames = transitionFrames, eventTypeCapacity = ReplicatorHudMeasurement.EventTypeCapacity,
                requestsPerBlock = HudRequestsPerBlock, requestInterval = HudRequestInterval, allocationProbe = probe,
                stopwatchFrequency = System.Diagnostics.Stopwatch.Frequency, blockWallSeconds = wallSeconds,
                warmupStartAge = warmupStartAge, measurementStartAge = age, warmupWallSeconds = warmupWallSeconds,
                warmupStableFrames = stableFrames, warmupMinimumFlagellars = minimumFlagellars, warmupMaximumFlagellars = maximumFlagellars,
                managedUsedBefore = usedBefore, managedUsedAfter = usedAfter, managedHeapBefore = heapBefore, managedHeapAfter = heapAfter
            }));
        }

        private void ResolveProfiles()
        {
            if (workloads != null) return;
            var profiles = new SimulationStartupProfiles(Application.persistentDataPath);
            var defaults = startup.SceneStartupDefaults;
            workloads = new Workload[definitions.Length];
            for (int i = 0; i < definitions.Length; i++)
            {
                var definition = definitions[i];
                var overrides = settings.For(definition);
                string name = string.IsNullOrEmpty(overrides?.profile) ? definition.Profile : overrides.profile;
                SimulationStartupConfig source;
                string original;
                try { source = profiles.Load(name, defaults, out _, out original); }
                catch (Exception exception) when (exception is IOException || exception is InvalidDataException || exception is ArgumentException || exception is UnauthorizedAccessException)
                {
                    throw new InvalidDataException($"Cannot load startup profile '{name}' for {definition.Id}. See the benchmark profile migration in the docs.", exception);
                }
                SimulationStartupProfiles.WriteNewJson(Path.Combine(report.DirectoryPath, definition.Id + ".original.profile.json"), original);
                var resolved = source.Clone();
                resolved.planetSeed = settings.seed;
                resolved.useRandomSeed = false;
                resolved.startPaused = false;
                // The historical headless campaign and its evidence schema require the reference h.
                if (headless) resolved.geodesicBiologicalStepSeconds = ReplicatorSimulationPipeline.BenchmarkStepSeconds;
                resolved.simulationSpeedMultiplier = CaptureSpeed(definition, overrides?.speedMultiplier ?? 0);
                resolved.enablePerformanceRecording = true;
                resolved.performanceWriteCsv = true;
                resolved.performanceAppendTimestampToCsvFileName = false;
                if (smoke) resolved.performanceSummaryIntervalSeconds = 1;
                resolved = startup.ResolveBenchmarkConfiguration(resolved);
                Require(resolved.gridType == PlanetGridType.GeodesicIcosphere, $"Profile '{name}' must use Geodesic Icosphere.");
                SimulationStartupProfiles.WriteNewJson(Path.Combine(report.DirectoryPath, definition.Id + ".resolved.json"),
                    SimulationStartupController.SerializeSavedConfig(resolved, prettyPrint: true));
                workloads[i] = new Workload { profileName = name, originalProfile = original, profile = source, settings = resolved };
            }
        }

        private int CaptureSpeed(GeodesicBenchmarkWorkload definition, int speedOverride) =>
            !ComparesRadialPose && speedOverride > 0 ? speedOverride : definition.Speed;

        private static string ReadOptionalFile(string path) => File.Exists(path) ? File.ReadAllText(path) : null;

        private Camera SetCamera()
        {
            Camera camera = Camera.main;
            Require(camera != null && camera.gameObject.scene == worldScene && camera.isActiveAndEnabled && camera.targetTexture == null &&
                Camera.allCamerasCount == 1, "PlanetScene requires one enabled main camera.");
            var orbit = camera.GetComponent<CameraRotation>();
            if (orbit != null) orbit.enabled = false;
            Vector3 center = planet.transform.position;
            Vector3 offset = Quaternion.Euler(settings.cameraPitch, settings.cameraYaw, 0) * Vector3.back * settings.cameraDistance;
            camera.transform.SetPositionAndRotation(center + offset, Quaternion.LookRotation(-offset, Vector3.up));
            if (headless) camera.enabled = false;
            else if (RequiresCameraEvidence)
            {
                captureCamera = camera;
                renderedCameraFrames = 0;
                latestRenderedFrame = -1;
                RenderPipelineManager.endCameraRendering += CountSrpCameraFrame;
                Camera.onPostRender += CountCameraFrame;
            }
            return camera;
        }

        private void DisableRuntimePresentation()
        {
            foreach (GameObject root in worldScene.GetRootGameObjects())
            {
                foreach (var component in root.GetComponentsInChildren<Behaviour>(true))
                    if (component is GeodesicOceanFe2Visual or GeodesicOceanSedimentVisual or VentVisualizer or
                        UnderwaterVolumeController or SimulationSpeedController or PlanetCellInspectorController or GeodesicCellPicker)
                        component.enabled = false;
            }
        }

        private void CountSrpCameraFrame(ScriptableRenderContext context, Camera camera) => CountCameraFrame(camera);

        private void CountCameraFrame(Camera camera)
        {
            if (camera != captureCamera || latestRenderedFrame == Time.frameCount) return;
            latestRenderedFrame = Time.frameCount;
            renderedCameraFrames++;
        }

        private void StopCountingCameraFrames()
        {
            RenderPipelineManager.endCameraRendering -= CountSrpCameraFrame;
            Camera.onPostRender -= CountCameraFrame;
            captureCamera = null;
        }

        private void CheckDeadline(string phase)
        {
            if (Time.realtimeSinceStartupAsDouble - captureStarted >= settings.maximumCaptureRealSeconds)
                throw new TimeoutException($"{activeCapture.workload} {CaptureVariant} repetition {activeCapture.repetition} timed out {phase} after {settings.maximumCaptureRealSeconds}s.");
        }

        private void StopRecorder()
        {
            if (analyzer == null) return;
            activeCapture.completeWindows = analyzer.LatestCompletedWindow.Number;
            activeCapture.elapsedRealSeconds = Time.realtimeSinceStartupAsDouble - captureStarted;
            analyzer.enabled = false;
            if (!string.IsNullOrEmpty(analyzer.CsvOutputPath))
            {
                activeCapture.csvFile = Path.GetFileName(analyzer.CsvOutputPath);
                activeCapture.configFile = Path.GetFileName(SimulationStartupController.StartupCaptureSnapshotPath(activeCapture.csvFile));
            }
        }

        private List<GeodesicBenchmarkMeasurements.Row> ReadCapture()
        {
            Require(analyzer != null && !analyzer.CsvWriteFailed, "The recorder could not flush the benchmark CSV.");
            return GeodesicBenchmarkMeasurements.Read(Path.Combine(report.DirectoryPath, activeCapture.csvFile), activeCapture.completeWindows);
        }

        private GeodesicBenchmarkMeasurements.Row[] MeasuredRows(List<GeodesicBenchmarkMeasurements.Row> rows) =>
            activeCapture.firstMeasuredWindow == 0 ? Array.Empty<GeodesicBenchmarkMeasurements.Row>() :
                rows.Where(row => row.Number >= activeCapture.firstMeasuredWindow && row.Number <= activeCapture.lastMeasuredWindow).ToArray();

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != ScenePath || mode != LoadSceneMode.Additive) return;
            worldScene = scene;
            SceneManager.SetActiveScene(scene);
            if (headless)
            {
                // This presentation component uses the global Unity random stream and depends on audio playback.
                music = Object.FindFirstObjectByType<RandomMusicPlayer>();
                if (music != null) music.enabled = false;
            }
        }

        private void FindWorldObjects()
        {
            startup = Object.FindFirstObjectByType<SimulationStartupController>();
            manager = Object.FindFirstObjectByType<ReplicatorManager>();
            planet = Object.FindFirstObjectByType<PlanetGenerator>();
            music = Object.FindFirstObjectByType<RandomMusicPlayer>();
        }

        private void ReturnToMenu()
        {
            if (startup == null || menuCleared) return;
            if (ProfilesVisibility && manager != null) manager.SetVisibilityBatchObserver(null);
            if (ProfilesHud && manager != null) manager.ResetHudMeasurement();
            startup.ExitToMainMenu();
            menuCleared = true;
            if (menuConfig != null)
                Require(ReferenceEquals(startup.CurrentConfig, menuConfig) && startup.StartupExperiments.Equals(menuExperiments),
                    "The benchmark startup configuration or execution settings leaked into the ordinary menu.");
            if ((ChecksSuspendedInventory || RecordsProduction) && planet != null)
            {
                var resources = planet.GetComponent<GeodesicOceanResourceField>();
                Require(resources == null || (!resources.IsInitialized && resources.TransportCacheMemoryBytes == 0 &&
                    !resources.SuspendedMinerals.IsInitialized && !resources.CacheSuspendedNodeValues),
                    "The benchmark retained environmental state or settings after returning to the startup menu.");
            }
            Require((manager == null || (!manager.IsInitializedForSimulation && manager.GeodesicPassiveMovementCapture == null)) &&
                (planet == null || !planet.HasRuntimeDescriptor) && (analyzer == null || !analyzer.isActiveAndEnabled),
                "The startup menu did not release the simulation, generated world and recorder.");
        }

        private IEnumerable<object> ReleaseWorld()
        {
            StopCountingCameraFrames();
            double deadline = Time.realtimeSinceStartupAsDouble + 120;
            if (sceneOperation != null && !unloading)
            {
                foreach (object frame in WaitForCleanup(sceneOperation, deadline)) yield return frame;
                sceneOperation = null;
                if (worldScene.isLoaded) FindWorldObjects();
            }
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Exception menuFailure = null;
            try { ReturnToMenu(); }
            catch (Exception exception) { menuFailure = exception; }
            if (previousScene.isLoaded) SceneManager.SetActiveScene(previousScene);
            if (music != null) Object.Destroy(music.gameObject);
            if (worldScene.isLoaded && sceneOperation == null)
            {
                sceneOperation = SceneManager.UnloadSceneAsync(worldScene);
                unloading = true;
                Require(sceneOperation != null, "Unity refused to unload the benchmark scene.");
            }
            if (sceneOperation != null)
            {
                foreach (object frame in WaitForCleanup(sceneOperation, deadline)) yield return frame;
                sceneOperation = null;
            }
            while (music != null)
            {
                if (Time.realtimeSinceStartupAsDouble >= deadline) throw new TimeoutException("The benchmark audio object did not finish destruction.");
                yield return null;
            }
            Require(!worldScene.isLoaded && music == null && startup == null && planet == null && manager == null && analyzer == null,
                "An owned scene object survived benchmark teardown.");
            if (globalStateOwned)
            {
                unloadUnusedAssets ??= Resources.UnloadUnusedAssets();
                foreach (object frame in WaitForCleanup(unloadUnusedAssets, deadline)) yield return frame;
                unloadUnusedAssets = null;
            }
            RestoreGlobals();
            worldScene = default;
            unloading = false;
            if (activeCapture != null)
            {
                activeCapture.cleanup = menuFailure == null ? "completed" : "scene unloaded after menu cleanup error";
                LogCapture(activeCapture.cleanup);
            }
            if (menuFailure != null) throw new InvalidOperationException("The world scene was unloaded after menu teardown failed.", menuFailure);
        }

        private static IEnumerable<object> WaitForCleanup(AsyncOperation operation, double deadline)
        {
            while (!operation.isDone)
            {
                if (Time.realtimeSinceStartupAsDouble >= deadline) throw new TimeoutException("Unity scene or asset cleanup exceeded 120 real seconds.");
                yield return null;
            }
        }

        private static IEnumerable<object> SetPlayerScreen(int width, int height, FullScreenMode mode)
        {
            Screen.SetResolution(width, height, mode);
            double deadline = Time.realtimeSinceStartupAsDouble + 5;
            while (Screen.width != width || Screen.height != height || Screen.fullScreenMode != mode)
            {
                if (Time.realtimeSinceStartupAsDouble >= deadline)
                    throw new InvalidOperationException($"The test Player did not settle to {width}×{height} {mode}. " +
                        $"Observed {Screen.width}×{Screen.height} {Screen.fullScreenMode}.");
                yield return null;
            }
        }

        private IEnumerable<object> RestorePlayerScreen()
        {
            if (!previousScreen.HasValue) yield break;
            var original = previousScreen.Value;
            foreach (var frame in SetPlayerScreen(original.Width, original.Height, original.Mode)) yield return frame;
            previousScreen = null;
        }

        public void Interrupt(string reason)
        {
            if (ended || interrupted) return;
            interrupted = true;
            if (activeCapture != null)
            {
                activeCapture.status = "incomplete";
                activeCapture.failure = reason;
                GeodesicBenchmarkMeasurements.Statistics statistics = null;
                try
                {
                    StopRecorder();
                    if (activeCapture.metrics == null && analyzer != null && File.Exists(Path.Combine(report.DirectoryPath, activeCapture.csvFile)))
                        statistics = new GeodesicBenchmarkMeasurements.Statistics(MeasuredRows(ReadCapture()));
                }
                catch (Exception exception) { activeCapture.failure += " Partial CSV summary failed. " + exception.Message; }
                try { report.Finish(activeCapture, statistics); }
                catch (Exception exception) { Debug.LogWarning($"{Tag} Could not save partial capture summary. {exception.Message}"); }
            }
            try { report.End("incomplete", reason); }
            catch (Exception exception) { Debug.LogWarning($"{Tag} Could not checkpoint campaign failure. {exception.Message}"); }
            Debug.LogWarning($"{Tag} Campaign incomplete. {reason} Output {report.DirectoryPath}");
        }

        public IEnumerable<object> CleanUpInterrupted()
        {
            if (ended) yield break;
            Interrupt("The test ended before the campaign completed. See the Test Runner result.");
            try
            {
                foreach (object frame in ReleaseWorld()) yield return frame;
                foreach (var frame in RestorePlayerScreen()) yield return frame;
            }
            finally
            {
                RestoreGlobals();
                if (activeCapture != null)
                {
                    if (activeCapture.cleanup == "pending") activeCapture.cleanup = "unconfirmed";
                    report.RefreshCapture(activeCapture);
                }
            }
        }

        public void Unsubscribe()
        {
            StopCountingCameraFrames();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Application.quitting -= OnQuitting;
#if UNITY_EDITOR
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
#endif
        }

        private void RestoreGlobals()
        {
            if (!globalStateOwned) return;
            Random.state = previousRandom;
            Time.timeScale = previousTimeScale;
            globalStateOwned = false;
        }

        private void OnQuitting()
        {
            if (!ended)
            {
                Interrupt("Play Mode or the standalone Player stopped during the campaign.");
                try
                {
                    ReturnToMenu();
                    if (activeCapture != null && activeCapture.cleanup == "pending")
                    {
                        activeCapture.cleanup = menuCleared ? "menu cleared during exit" : "unconfirmed during exit";
                        report.RefreshCapture(activeCapture);
                    }
                }
                catch (Exception exception) { Debug.LogWarning($"{Tag} World cleanup during exit was incomplete. {exception.Message}"); }
                finally { RestoreGlobals(); }
            }
            Unsubscribe();
        }

#if UNITY_EDITOR
        private void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingPlayMode) OnQuitting();
        }
#endif

        private string CaptureVariant => ComparesSuspendedMixing ? activeCapture.suspendedMixing : ComparesActive ? activeCapture.activeMovement
            : ComparesRadialPose ? activeCapture.radialPose : activeCapture.backend;

        private void LogCapture(string message) => Debug.Log($"{Tag} {activeCapture.workloadIndex}/{activeCapture.workloadCount} {activeCapture.workload} " +
            $"{CaptureVariant} repetition {activeCapture.repetition} {message}. Output {report.DirectoryPath}");

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
