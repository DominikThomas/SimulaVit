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
    private SimulationStartupConfig previousConfig;
    private SimulationStartupProfiles.ExperimentSettings previousExperiments;
    private string previousProfileName, previousProfileBaseline;
    private bool previousProfileModified;

    internal bool HasEnteredStartupMenu => hasEnteredStartupMenu;
    internal bool GenerationFailed => generationFailed;
    internal SimulationPerformanceAnalyzer PerformanceAnalyzer => performanceAnalyzer;
    internal SimulationStartupConfig SceneStartupDefaults => defaults.Clone();
    internal string BenchmarkStartupSavePath => SavedStartupConfigPath;
    internal SimulationStartupProfiles.ExperimentSettings StartupExperiments =>
        new(detailedGeodesicProfiling, lifecycleThermalSampling, lifecycleThermalExecution, passiveMovement,
            passiveRadialPose, activeMovement, visualPreparation);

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
        previousConfig = currentConfig;
        previousExperiments = StartupExperiments;
        previousProfileName = sourceProfileName;
        previousProfileBaseline = profileBaseline;
        previousProfileModified = profileModified;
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
        ApplyBenchmarkExperiments(experiments);
        captureOutputDirectory = outputDirectory;
        captureOutputStem = outputStem;
        StartSimulation();
    }

    private void ApplyBenchmarkExperiments(SimulationStartupProfiles.ExperimentSettings experiments)
    {
        detailedGeodesicProfiling = experiments.detailedGeodesicProfiling;
        lifecycleThermalSampling = experiments.ThermalMode;
        lifecycleThermalExecution = experiments.ThermalExecutionMode;
        passiveMovement = experiments.PassiveMovement;
        passiveRadialPose = experiments.PassiveRadialPose;
        activeMovement = experiments.ActiveMovement;
        visualPreparation = experiments.VisualPreparation;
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
        currentConfig = previousConfig;
        if (currentConfig != null) ventVisualizer?.ApplyStartupVisualSettings(currentConfig);
        ApplyBenchmarkExperiments(previousExperiments);
        sourceProfileName = previousProfileName;
        profileBaseline = previousProfileBaseline;
        profileModified = previousProfileModified;
        previousConfig = null;
        previousProfileName = previousProfileBaseline = null;
        benchmarkEnvironment = benchmarkTimestepPolicy = captureOutputDirectory = captureOutputStem = null;
        benchmarkFramesPerWindow = 0;
        benchmarkVisualProfile = benchmarkIncludeWork = false;
    }
}
