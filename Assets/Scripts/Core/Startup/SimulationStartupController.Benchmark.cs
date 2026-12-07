using System;

public partial class SimulationStartupController
{
    private string captureOutputDirectory;
    private string captureOutputStem;
    private bool hasEnteredStartupMenu;
    private bool benchmarkActive, previousAutoSave, previousAgentRendering, previousSimulationHud;
    private string benchmarkEnvironment, benchmarkTimestepPolicy;
    private int benchmarkFramesPerWindow;
    private bool benchmarkVisualProfile, benchmarkIncludeWork;

    internal bool HasEnteredStartupMenu => hasEnteredStartupMenu;
    internal bool GenerationFailed => generationFailed;
    internal SimulationPerformanceAnalyzer PerformanceAnalyzer => performanceAnalyzer;
    internal SimulationStartupConfig SceneStartupDefaults => defaults.Clone();
    internal string BenchmarkStartupSavePath => SavedStartupConfigPath;

    internal SimulationStartupConfig ResolveBenchmarkConfiguration(SimulationStartupConfig configuration)
    {
        var resolved = configuration.Clone();
        ClampLoadedConfig(resolved);
        return resolved;
    }

    internal void StartBenchmark(SimulationStartupConfig profile, SimulationStartupConfig configuration, string profileName,
        SimulationStartupProfiles.ExperimentSettings experiments, string outputDirectory, string outputStem,
        string environment, string timestepPolicy, int framesPerWindow, bool visualProfile = false, bool includeBenchmarkWork = false)
    {
        if (!hasEnteredStartupMenu || startupComplete || applyingConfig || generationFailed)
            throw new InvalidOperationException("Benchmark startup requires a fresh startup menu.");

        benchmarkActive = true;
        previousAutoSave = saveStartupConfigOnStart;
        previousAgentRendering = replicatorManager.enableRendering;
        previousSimulationHud = replicatorManager.showSimulationHud;
        saveStartupConfigOnStart = false;
        benchmarkEnvironment = environment;
        benchmarkTimestepPolicy = timestepPolicy;
        benchmarkFramesPerWindow = framesPerWindow;
        benchmarkVisualProfile = visualProfile;
        benchmarkIncludeWork = includeBenchmarkWork;
        if (framesPerWindow > 0)
        {
            simulationPipeline.UseBenchmarkFixedStep = true;
            replicatorManager.enableRendering = false;
            replicatorManager.showSimulationHud = false;
        }
        SetProfileBaseline(profileName, profile);
        ApplyLoadedStartupConfig(configuration.Clone());
        detailedGeodesicProfiling = experiments.detailedGeodesicProfiling;
        lifecycleThermalSampling = experiments.ThermalMode;
        lifecycleThermalExecution = experiments.ThermalExecutionMode;
        passiveMovement = experiments.PassiveMovement;
        passiveRadialPose = experiments.PassiveRadialPose;
        activeMovement = experiments.ActiveMovement;
        visualPreparation = experiments.VisualPreparation;
        captureOutputDirectory = outputDirectory;
        captureOutputStem = outputStem;
        StartSimulation();
    }

    private void RestoreBenchmarkSettings()
    {
        if (!benchmarkActive) return;
        benchmarkActive = false;
        saveStartupConfigOnStart = previousAutoSave;
        if (replicatorManager != null)
        {
            replicatorManager.enableRendering = previousAgentRendering;
            replicatorManager.showSimulationHud = previousSimulationHud;
        }
        if (simulationPipeline != null) simulationPipeline.UseBenchmarkFixedStep = false;
        benchmarkEnvironment = benchmarkTimestepPolicy = captureOutputDirectory = captureOutputStem = null;
        benchmarkFramesPerWindow = 0;
        benchmarkVisualProfile = benchmarkIncludeWork = false;
    }
}
