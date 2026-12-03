using System;

public partial class SimulationStartupController
{
    private string captureOutputDirectory;
    private string captureOutputStem;
    private bool hasEnteredStartupMenu;

    internal bool HasEnteredStartupMenu => hasEnteredStartupMenu;
    internal bool GenerationFailed => generationFailed;
    internal SimulationPerformanceAnalyzer PerformanceAnalyzer => performanceAnalyzer;
    internal SimulationStartupConfig SceneStartupDefaults => defaults.Clone();

    internal SimulationStartupConfig ResolveBenchmarkConfiguration(SimulationStartupConfig configuration)
    {
        var resolved = configuration.Clone();
        ClampLoadedConfig(resolved);
        return resolved;
    }

    internal void StartBenchmark(SimulationStartupConfig profile, SimulationStartupConfig configuration, string profileName,
        SimulationStartupProfiles.ExperimentSettings experiments, string outputDirectory, string outputStem)
    {
        if (!hasEnteredStartupMenu || startupComplete || applyingConfig || generationFailed)
            throw new InvalidOperationException("Benchmark startup requires a fresh startup menu.");

        saveStartupConfigOnStart = false;
        SetProfileBaseline(profileName, profile);
        ApplyLoadedStartupConfig(configuration.Clone());
        detailedGeodesicProfiling = experiments.detailedGeodesicProfiling;
        lifecycleThermalSampling = experiments.ThermalMode;
        lifecycleThermalExecution = experiments.ThermalExecutionMode;
        passiveMovement = experiments.PassiveMovement;
        passiveRadialPose = experiments.PassiveRadialPose;
        captureOutputDirectory = outputDirectory;
        captureOutputStem = outputStem;
        StartSimulation();
    }
}
