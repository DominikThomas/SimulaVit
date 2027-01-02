using System;
using UnityEngine;
using Unity.Profiling;
#if UNITY_EDITOR
using UnityEditor;
#endif

[DefaultExecutionOrder(-1000)]
public partial class ReplicatorSimulationPipeline : MonoBehaviour
{
    private static readonly ProfilerMarker SimulationMarker = new ProfilerMarker("ReplicatorManager.Simulation");
    private static readonly ProfilerMarker TelemetryMarker = new ProfilerMarker("ReplicatorManager.Telemetry");
    private static readonly ProfilerMarker VisualSyncMarker = new ProfilerMarker("ReplicatorManager.VisualSync");
    [Serializable]
    public struct SpeedProfile
    {
        public int simulationStepsPerFrame;
    }

    [Header("References")]
    [SerializeField] private ReplicatorManager replicatorManager;

    [Header("Stepping")]
    [SerializeField, Min(0)] private int simulationStepsPerFrame = 1;
    [SerializeField, Min(0.001f), Tooltip("Maximum authoritative delta accepted by each configured simulation step. Under overload simulation throughput slows coherently instead of creating catch-up work.")] private float maximumSimulationStepDeltaSeconds = 1f / 30f;
    [Header("Diagnostics")]
    [SerializeField] private float simulationSpeedMultiplier = 1f;
    [SerializeField] private float frameDeltaTime;
    [SerializeField] private float simulationDeltaTime;
    [SerializeField] private float frameSimulationDeltaTime;
    [SerializeField] private double simulationTimeSeconds;
    [SerializeField] private bool movementUsesAuthoritativeSimulationDelta = true;
    [SerializeField] private bool shouldAdvanceSimulation = true;
    [SerializeField] private bool pauseDetected;
    [SerializeField] private float rawRenderedFrameDelta;
    [SerializeField] private bool simulationStepDeltaClamped;
    [SerializeField] private int simulationStepsExecutedThisFrame;
    [SerializeField] private float effectiveSimulationTimeAdvanceThisFrame;

    private bool discardNextFrameDelta;
    private int consecutiveClampedFrames;
    private bool warnedSustainedDeltaClamping;
    internal bool UseBenchmarkFixedStep { get; set; }
    private bool UsesFixedDemand => OwnsGeodesicEnvironment && replicatorManager.UsesFixedGeodesicClock;
    internal double ResidualWallDemandSeconds { get; private set; }
    internal double AbandonedWallDemandSeconds { get; private set; }
    private bool focusLost;
    private const int MaximumFixedStepsPerFrame = 100;
    // Validation may change the budget without changing the scientific step sequence.
    internal double? FixedStepBudgetOverrideMilliseconds { get; set; }
    private const double FixedStepBudgetMilliseconds = 8d;
    private GeodesicStepPublication stepPublication;
    internal bool OwnsGeodesicEnvironment => stepPublication != null;
    internal event Action<float> GeodesicStepCompleted;
    internal const float BenchmarkStepSeconds = 1f / 30f;
    internal double FixedBiologicalStepSeconds { get; private set; } = BenchmarkStepSeconds;
    private double fixedClockCompensation;
    private double presentationClockOrigin;
    private bool interpolateAgentMotion, hasAgentMotionSnapshot;
    private int framesSinceAgentSnapshot, consecutiveDenseAgentSnapshots;
    private double wallSecondsSinceAgentSnapshot;

    // Sample after RunFrame. Interpolate through the last completed interval using
    // retained demand. Discarded whole demand can never move the rendered time ahead.
    internal double SolarPresentationTimeSeconds => UsesFixedDemand && !UseBenchmarkFixedStep
        ? Math.Clamp(simulationTimeSeconds - FixedBiologicalStepSeconds + ResidualWallDemandSeconds,
            presentationClockOrigin, simulationTimeSeconds)
        : simulationTimeSeconds;

    public int SimulationStepsPerFrame => simulationStepsPerFrame;
    public float SimulationSpeedMultiplier => simulationSpeedMultiplier;
    public float FrameDeltaTime => frameDeltaTime;
    public float SimulationDeltaTime => simulationDeltaTime;
    public float FrameSimulationDeltaTime => frameSimulationDeltaTime;
    public double SimulationTimeSeconds => simulationTimeSeconds;
    public bool MovementUsesAuthoritativeSimulationDelta => movementUsesAuthoritativeSimulationDelta;
    public bool ShouldAdvanceSimulation => shouldAdvanceSimulation;
    public bool PauseDetected => pauseDetected;
    public float RawRenderedFrameDelta => rawRenderedFrameDelta;
    public float MaximumSimulationStepDeltaSeconds => maximumSimulationStepDeltaSeconds;
    public bool SimulationStepDeltaClamped => simulationStepDeltaClamped;
    public int SimulationStepsExecutedThisFrame => simulationStepsExecutedThisFrame;
    public float EffectiveSimulationTimeAdvanceThisFrame => effectiveSimulationTimeAdvanceThisFrame;

    public static double CalculateAuthoritativeFrameAdvance(float unscaledFrameDelta, float requestedMultiplier, float maximumStepDeltaSeconds)
    {
        if (unscaledFrameDelta <= 0f || requestedMultiplier <= 0f)
        {
            return 0d;
        }

        float stepDelta = Mathf.Min(unscaledFrameDelta, Mathf.Max(0.001f, maximumStepDeltaSeconds));
        return (double)stepDelta * requestedMultiplier;
    }

    private void Awake()
    {
        replicatorManager = GetComponent<ReplicatorManager>();

        if (replicatorManager == null)
        {
            replicatorManager = FindFirstObjectByType<ReplicatorManager>();
        }

        if (replicatorManager == null)
        {
            enabled = false;
            Debug.LogError("ReplicatorSimulationPipeline could not locate a valid ReplicatorManager.", this);
            return;
        }

        SetSimulationStepsPerFrame(replicatorManager.RuntimeSimulationStepsPerFrame);

#if UNITY_EDITOR
        EditorApplication.pauseStateChanged += OnEditorPauseStateChanged;
#endif
    }

    internal void OwnGeodesicEnvironment(GeodesicOceanResourceField resource, GeodesicSurfaceTemperatureField thermal,
        float fixedBiologicalStepSeconds)
    {
        ReleaseGeodesicEnvironment();
        stepPublication = new GeodesicStepPublication(resource, thermal);
        // Keep the validated float reference. The other presets are defined in decimal tenths.
        FixedBiologicalStepSeconds = fixedBiologicalStepSeconds == BenchmarkStepSeconds
            ? BenchmarkStepSeconds : Math.Round(fixedBiologicalStepSeconds * 10d) / 10d;
    }

    internal void ReleaseGeodesicEnvironment()
    {
        ResetAgentMotionPresentation();
        stepPublication?.Dispose();
        stepPublication = null;
        FixedBiologicalStepSeconds = BenchmarkStepSeconds;
        ResidualWallDemandSeconds = AbandonedWallDemandSeconds = 0d;
        fixedClockCompensation = 0d;
        presentationClockOrigin = simulationTimeSeconds;
    }

    private void OnDestroy()
    {
        ReleaseGeodesicEnvironment();
#if UNITY_EDITOR
        EditorApplication.pauseStateChanged -= OnEditorPauseStateChanged;
#endif
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        focusLost = !hasFocus;
        if (!hasFocus)
        {
            pauseDetected = true;
            discardNextFrameDelta = true;
            ResetFrameTiming();
            return;
        }

        discardNextFrameDelta = true;
    }

#if UNITY_EDITOR
    private void OnEditorPauseStateChanged(PauseState pauseState)
    {
        pauseDetected = pauseState == PauseState.Paused;
        discardNextFrameDelta = true;
        if (pauseDetected)
        {
            ResetFrameTiming();
        }
    }
#endif

    public void SetSpeedProfile(SpeedProfile profile)
    {
        SetSimulationStepsPerFrame(profile.simulationStepsPerFrame);
        replicatorManager?.SetSimulationTiming(simulationStepsPerFrame);
    }

    public void SetSimulationStepsPerFrame(int stepsPerFrame)
    {
        simulationStepsPerFrame = Mathf.Max(0, stepsPerFrame);
        simulationSpeedMultiplier = simulationStepsPerFrame;
    }

    public void ResetClockForNewSimulation()
    {
        ResetAgentMotionPresentation();
        ResidualWallDemandSeconds = AbandonedWallDemandSeconds = 0d;
        fixedClockCompensation = 0d;
        simulationTimeSeconds = presentationClockOrigin = 0d;
        stepPublication?.ResetIfClockRegressed(simulationTimeSeconds);
        discardNextFrameDelta = true;
        ResetFrameTiming();
    }


    public void ApplyClockSnapshot(SimulationClockSnapshot snapshot)
    {
        if (snapshot == null)
        {
            return;
        }
        ResetAgentMotionPresentation();

        ResidualWallDemandSeconds = AbandonedWallDemandSeconds = 0d;
        fixedClockCompensation = 0d;
        simulationTimeSeconds = presentationClockOrigin = System.Math.Max(0d, snapshot.simulationTimeSeconds);
        simulationStepsPerFrame = Mathf.Max(0, snapshot.simulationStepsPerFrame);
        simulationSpeedMultiplier = simulationStepsPerFrame;
        pauseDetected = snapshot.pauseDetected;
        discardNextFrameDelta = true;
        ResetFrameTiming();
        replicatorManager?.ApplyClockSnapshot(snapshot);
        stepPublication?.ResetIfClockRegressed(simulationTimeSeconds);
    }

    public SimulationClockSnapshot CaptureClockSnapshot()
    {
        return new SimulationClockSnapshot
        {
            simulationTimeSeconds = simulationTimeSeconds,
            simulationStepCount = replicatorManager != null ? replicatorManager.SimulationStepCount : 0,
            simulationStepsPerFrame = simulationStepsPerFrame,
            simulationSpeedMultiplier = simulationSpeedMultiplier,
            frameDeltaTime = frameDeltaTime,
            simulationDeltaTime = simulationDeltaTime,
            frameSimulationDeltaTime = frameSimulationDeltaTime,
            shouldAdvanceSimulation = shouldAdvanceSimulation,
            pauseDetected = pauseDetected
        };
    }

    public void RunFrame() => RunFrame(Time.unscaledDeltaTime);

    internal void RunFrame(float unscaledDeltaTime) => RunFrame(unscaledDeltaTime, 0, false);

    internal void RunExperimentDemand(int requestedSteps)
    {
        ValidateExperimentStepping(requestedSteps);
        replicatorManager.SetSimulationTiming(requestedSteps);
        RunFrame((float)FixedBiologicalStepSeconds, 0, true);
    }

    internal void RunExperimentFixedBatch(int requestedSteps)
    {
        ValidateExperimentStepping(requestedSteps);
        RunFrame(0f, requestedSteps, true);
    }

    private void ValidateExperimentStepping(int requestedSteps)
    {
        if (requestedSteps <= 0 || !UsesFixedDemand || UseBenchmarkFixedStep || !replicatorManager.IsInitializedForSimulation
            || replicatorManager.isActiveAndEnabled || replicatorManager.enableRendering || !Application.isBatchMode
            || SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            throw new InvalidOperationException("Experimental stepping requires exclusive ownership of an initialized Null-device FixedDemand world.");
    }

    private void RunFrame(float unscaledDeltaTime, int explicitSteps, bool experiment)
    {
        if (replicatorManager == null)
        {
            shouldAdvanceSimulation = false;
            ResetFrameTiming();
            return;
        }

        stepPublication?.BeginFrame();
        bool fixedDemand = UsesFixedDemand && !UseBenchmarkFixedStep;
        pauseDetected = !experiment && (IsApplicationPauseDetected() || (fixedDemand && (focusLost || _runtimePaused)));
        shouldAdvanceSimulation = (explicitSteps > 0 || simulationStepsPerFrame > 0) && !pauseDetected;

        if (!shouldAdvanceSimulation)
        {
            ResetFrameTiming();
            stepPublication?.FinishFrame(simulationTimeSeconds);
            if (replicatorManager.IsInitializedForSimulation
                && (!pauseDetected || hasAgentMotionSnapshot)
                && replicatorManager.enableRendering)
            {
                RenderAgentsForFrame();
            }

            return;
        }

        if (discardNextFrameDelta && !experiment)
        {
            discardNextFrameDelta = false;
            ResetFrameTiming();
            stepPublication?.FinishFrame(simulationTimeSeconds);
            if (hasAgentMotionSnapshot && replicatorManager.IsInitializedForSimulation && replicatorManager.enableRendering)
                RenderAgentsForFrame();
            return;
        }

        rawRenderedFrameDelta = unscaledDeltaTime;
        frameDeltaTime = rawRenderedFrameDelta;
        simulationSpeedMultiplier = simulationStepsPerFrame;
        double stepSeconds = UsesFixedDemand ? FixedBiologicalStepSeconds : BenchmarkStepSeconds;
        simulationDeltaTime = UseBenchmarkFixedStep ? (float)stepSeconds : Mathf.Min(rawRenderedFrameDelta, Mathf.Max(0.001f, maximumSimulationStepDeltaSeconds));
        simulationStepDeltaClamped = !UseBenchmarkFixedStep && simulationDeltaTime + 1e-7f < rawRenderedFrameDelta;
        int steps = simulationStepsPerFrame;
        if (fixedDemand)
        {
            simulationDeltaTime = (float)stepSeconds;
            simulationStepDeltaClamped = false;
            steps = explicitSteps > 0 ? explicitSteps : PlanFixedFrame(rawRenderedFrameDelta);
        }
        frameSimulationDeltaTime = (float)((fixedDemand || UseBenchmarkFixedStep ? stepSeconds : simulationDeltaTime) * steps);
        bool hasCoarseBiology = UsesFixedDemand && stepSeconds != BenchmarkStepSeconds;
        simulationStepsExecutedThisFrame = replicatorManager.IsInitializedForSimulation ? steps : 0;
        effectiveSimulationTimeAdvanceThisFrame = frameSimulationDeltaTime;
        if (simulationStepDeltaClamped)
        {
            consecutiveClampedFrames++;
            if (consecutiveClampedFrames >= 30 && !warnedSustainedDeltaClamping)
            {
                warnedSustainedDeltaClamping = true;
                Debug.LogWarning($"[SimulationTiming] Rendered-frame delta has remained above the {maximumSimulationStepDeltaSeconds:F4}s simulation-step limit. Requested speed is target throughput; authoritative simulation is slowing coherently under load.", this);
            }
        }
        else consecutiveClampedFrames = 0;

        double frameStartSimulationTime = simulationTimeSeconds;
        if (replicatorManager.IsInitializedForSimulation)
        {
            if (fixedDemand && hasCoarseBiology && replicatorManager.enableRendering)
                PrepareAgentMotionPresentation(steps, rawRenderedFrameDelta);
            else if (hasAgentMotionSnapshot || framesSinceAgentSnapshot != 0)
                ResetAgentMotionPresentation();

            using (SimulationMarker.Auto())
            {
                double milliseconds = fixedDemand && explicitSteps == 0 ? FixedStepBudgetOverrideMilliseconds ?? FixedStepBudgetMilliseconds : 0d;
                long budget = (long)(milliseconds * System.Diagnostics.Stopwatch.Frequency / 1000d);
                long started = budget > 0 ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                for (int i = 0; i < steps; i++)
                {
                    if (hasCoarseBiology) RunCoarseGeodesicStep(stepSeconds);
                    else RunSimulationStep(simulationDeltaTime);
                    if (budget <= 0 || System.Diagnostics.Stopwatch.GetTimestamp() - started < budget)
                        continue;

                    int completed = i + 1;
                    AbandonedWallDemandSeconds += (steps - completed) * stepSeconds;
                    simulationStepsExecutedThisFrame = completed;
                    frameSimulationDeltaTime = effectiveSimulationTimeAdvanceThisFrame =
                        (float)(completed * stepSeconds);
                    break;
                }
            }
        }
        else
        {
            // World time remains authoritative when the current world has no biology runtime.
            // No stability-sensitive integration is active, so advance the clock once instead
            // of performing requestedMultiplier empty iterations in current Geodesic mode.
            simulationTimeSeconds += frameSimulationDeltaTime;
        }

        stepPublication?.FinishFrame(simulationTimeSeconds);
        if (replicatorManager.IsInitializedForSimulation
            && replicatorManager.enableRendering)
        {
            // DrawMeshInstanced submissions last one frame. Skipping a submission hides
            // the whole population on that frame rather than retaining the last visual.
            RenderAgentsForFrame();
        }

        if (replicatorManager.IsInitializedForSimulation)
        {
            using (TelemetryMarker.Auto())
            {
                replicatorManager.UpdateMetabolismCounts();
                replicatorManager.LogGeodesicPopulationIfDue(frameStartSimulationTime, simulationTimeSeconds);
                replicatorManager.LogMetabolismDebugThrottled();
            }
        }
    }

    private void RenderAgentsForFrame()
    {
        using var visualSync = VisualSyncMarker.Auto();
        float fraction = hasAgentMotionSnapshot
            ? (float)((SolarPresentationTimeSeconds - (simulationTimeSeconds - FixedBiologicalStepSeconds)) / FixedBiologicalStepSeconds)
            : 1f;
        replicatorManager.RenderAgents(Mathf.Clamp01(fraction));
    }

    private void PrepareAgentMotionPresentation(int steps, float wallSeconds)
    {
        // All movement slices in a biological step become visible together. Enable
        // interpolation when successive publications leave time for intervening
        // render frames. Use separate thresholds to keep near-boundary cadence stable.
        framesSinceAgentSnapshot++;
        if (float.IsFinite(wallSeconds) && wallSeconds > 0f)
            wallSecondsSinceAgentSnapshot += wallSeconds;
        if (steps == 0) return;

        if (framesSinceAgentSnapshot >= 2 && wallSecondsSinceAgentSnapshot >= .075d)
        {
            interpolateAgentMotion = true;
            consecutiveDenseAgentSnapshots = 0;
        }
        else if (framesSinceAgentSnapshot == 1 || wallSecondsSinceAgentSnapshot <= .045d)
        {
            if (++consecutiveDenseAgentSnapshots >= 2) interpolateAgentMotion = false;
        }
        else
        {
            consecutiveDenseAgentSnapshots = 0;
        }

        framesSinceAgentSnapshot = 0;
        wallSecondsSinceAgentSnapshot = 0d;
        // If demand has batched several steps, publish the latest pose directly.
        // Capture outside the simulation budget so presentation cannot evict steps.
        hasAgentMotionSnapshot = steps == 1 && interpolateAgentMotion
            && replicatorManager.CaptureAgentMotionSnapshot((float)FixedBiologicalStepSeconds);
    }

    private void ResetAgentMotionPresentation()
    {
        interpolateAgentMotion = hasAgentMotionSnapshot = false;
        framesSinceAgentSnapshot = consecutiveDenseAgentSnapshots = 0;
        wallSecondsSinceAgentSnapshot = 0d;
    }

    private int PlanFixedFrame(float wallSeconds)
    {
        if (!float.IsFinite(wallSeconds) || wallSeconds <= 0f) return 0;
        double demand = ResidualWallDemandSeconds + (double)wallSeconds * simulationStepsPerFrame;
        double whole = System.Math.Floor(demand / FixedBiologicalStepSeconds);
        int execute = (int)System.Math.Min(whole, MaximumFixedStepsPerFrame);
        ResidualWallDemandSeconds = demand - whole * FixedBiologicalStepSeconds;
        AbandonedWallDemandSeconds += (whole - execute) * FixedBiologicalStepSeconds;
        return execute;
    }

    private void ResetFrameTiming()
    {
        simulationSpeedMultiplier = simulationStepsPerFrame;
        frameDeltaTime = 0f;
        simulationDeltaTime = 0f;
        frameSimulationDeltaTime = 0f;
        rawRenderedFrameDelta = 0f;
        simulationStepDeltaClamped = false;
        simulationStepsExecutedThisFrame = 0;
        effectiveSimulationTimeAdvanceThisFrame = 0f;
    }

    private bool _runtimePaused;

    private void OnApplicationPause(bool paused)
    {
        _runtimePaused = paused;
        if (UsesFixedDemand) discardNextFrameDelta = true;
    }

    private bool IsApplicationPauseDetected()
    {
#if UNITY_EDITOR
        return EditorApplication.isPaused;
#else
    return _runtimePaused;
#endif
    }

    private void RunCoarseGeodesicStep(double stepSeconds)
    {
        double start = simulationTimeSeconds;
        // Compensate repeated addition so decimal presets hit environmental deadlines over long runs.
        double increment = stepSeconds - fixedClockCompensation;
        double end = start + increment;
        fixedClockCompensation = (end - start) - increment;
        // Preserve independent scientific work inside the indivisible scheduler step.
        int slices = (int)Math.Round(stepSeconds * 10d);
        int resourcesServed = 0, thermalServed = 0;
        for (int slice = 1; slice <= slices; slice++)
        {
            bool complete = slice == slices;
            simulationTimeSeconds = complete ? end : start + slice / 10d;
            replicatorManager.AdvanceSimulationStep((float)stepSeconds, simulationTimeSeconds, complete);
            replicatorManager.RunGeodesicBiologyStep(GeodesicBiologyRuntime.PassiveKinematicsIntervalSeconds,
                complete ? (float)stepSeconds : 0f, slice == 1);
            stepPublication.PublishDue(simulationTimeSeconds, ref resourcesServed, ref thermalServed);
        }
        GeodesicStepCompleted?.Invoke((float)stepSeconds);
    }

    private void RunSimulationStep(float stepDeltaTime)
    {
        simulationTimeSeconds += stepDeltaTime;
        replicatorManager.AdvanceSimulationStep(stepDeltaTime, simulationTimeSeconds);

        if (replicatorManager.RunGeodesicBiologyStep(stepDeltaTime))
        {
            stepPublication?.PublishDue(simulationTimeSeconds);
            GeodesicStepCompleted?.Invoke(stepDeltaTime);
            return;
        }

        if (replicatorManager.ShouldProcessPredatorScent())
        {
            replicatorManager.UpdateScentFields(simulationTimeSeconds);
        }
        else
        {
            replicatorManager.ResetScentDebugState();
        }

        replicatorManager.UpdateLifecycle(stepDeltaTime);
        replicatorManager.TickMetabolism(stepDeltaTime);
        replicatorManager.RunPredationPass(stepDeltaTime);
        replicatorManager.HandleSpontaneousSpawning(stepDeltaTime);
        bool populationStatePrimedForLocomotion = replicatorManager.PreparePopulationStateForLocomotion();
        replicatorManager.UpdateRunAndTumbleLocomotion(populationStatePrimedForLocomotion, stepDeltaTime, simulationTimeSeconds);
        replicatorManager.RunMovementJob(populationStatePrimedForLocomotion, stepDeltaTime, simulationTimeSeconds);
        replicatorManager.ValidateSessileMovement();
    }
}
