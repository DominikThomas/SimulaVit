using System;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;
using static GeodesicArchive;

[Serializable]
internal sealed class GeodesicWorldSnapshot
{
    public SimulationStartupConfig settings;
    public SimulationStartupProfiles.ExperimentSettings execution;
    public PlanetGeneratorSnapshot generator;
    public PlanetTerrainSettings terrain;
    public bool terrainDisplacement;
    public SunSkySnapshot sun;
    public int renderSubdivision, layers, steps;
    public double time, compensation;
    public GeodesicThermalModel thermalModel;
    public GeodesicSchedulingMode scheduling;
    public bool simulationTimeSun;
    public float thermalInterval;
    public string terrainDigest;

    internal void Validate(int level)
    {
        Require(settings != null && settings.biology != null && !settings.useRandomSeed
            && settings.biology.maxPopulation >= 0 && float.IsFinite(settings.biology.reproductionRate)
            && float.IsFinite(settings.biology.hydrogenToFermentationMutationChance)
            && float.IsFinite(settings.baseTempKelvin) && float.IsFinite(settings.insolationTempGain)
            && settings.dayLengthSeconds > 0 && float.IsFinite(settings.dayLengthSeconds)
            && float.IsFinite(settings.geodesicSeaLevelOffset) && float.IsFinite(settings.geodesicTargetOceanCoveragePercent)
            && settings.gridType == PlanetGridType.GeodesicIcosphere && settings.geodesicSubdivisionLevel == level
            && renderSubdivision >= level && renderSubdivision <= GeodesicGridTopology.MaxSupportedSubdivision
            && generator != null && generator.available && generator.generationVersion == PlanetGenerator.GenerationVersion
            && terrain.octaves >= 1 && terrain.octaves <= 8 && float.IsFinite(terrain.heightContrast)
            && generator.masterSeed == settings.planetSeed && generator.radius > 0 && float.IsFinite(generator.radius)
            && terrainDigest?.Length == 64, "Invalid planet identity or incompatible generation version.");
        Require(scheduling == GeodesicSchedulingMode.FixedDemand || scheduling == GeodesicSchedulingMode.AuthoritativeStep,
            "Unsupported geodesic scheduler.");
        Require(layers > 0 && layers <= GeodesicOceanLayerGrid.AbsoluteMaximumLayerCount
            && double.IsFinite(time) && time >= 0 && steps >= 0 && double.IsFinite(compensation)
            && settings.geodesicBiologicalStepSeconds == SimulationStartupController.NormalizeBiologicalStep(settings.geodesicBiologicalStepSeconds)
            && thermalInterval > 0 && float.IsFinite(thermalInterval)
            && Enum.IsDefined(typeof(GeodesicThermalModel), thermalModel)
            && settings.geodesicResourceTransportIntervalSeconds > 0 && float.IsFinite(settings.geodesicResourceTransportIntervalSeconds)
            && sun != null && sun.available && (!simulationTimeSun || scheduling != GeodesicSchedulingMode.FixedDemand || sun.preciseOrbitOffsetAvailable)
            && double.IsFinite(sun.preciseOrbitOffsetDegrees)
            && float.IsFinite(sun.orbitDegreesPerSecond), "Invalid clock, sun or environmental cadence.");
    }

    // Final generated relief, water classification, layer geometry and vent order
    // must match before any saved cell, node or founder index can be used.
    internal static string TerrainDigest(PlanetGenerator planet)
    {
        var ocean = planet.GetComponent<GeodesicOceanResourceField>();
        var grid = ocean.SourceGrid;
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        writer.Write(planet.GeodesicSeaLevelRadius);
        writer.Write(grid.PhysicalOceanSurfaceRadiusKm);
        writer.Write(grid.PhysicalOceanDepthScale);
        for (int i = 0; i < grid.CellCount; i++)
        {
            writer.Write(planet.GetGeodesicCellRawTerrainRadius(i));
            writer.Write(planet.GetGeodesicCellSeafloorRadius(i));
            writer.Write(planet.GetGeodesicCellWaterDepth(i));
            writer.Write(planet.IsGeodesicCellLake(i));
            writer.Write(grid.ActiveLayerCountByCell[i]);
        }
        foreach (double volume in grid.PhysicalLayerVolumeKm3) writer.Write(volume);
        for (int i = 0; i < ocean.CompactOutletCount; i++)
        {
            Require(ocean.TryGetVentOutlet(i, out var outlet), "Missing vent outlet.");
            writer.Write(outlet.CellIndex);
            writer.Write(outlet.SourceNode);
            writer.Write(outlet.SystemIndex);
            writer.Write(outlet.SystemBudgetWeight);
            writer.Write(outlet.WithinSystemWeight);
        }
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(buffer.GetBuffer(), 0, (int)buffer.Length)).Replace("-", "");
    }
}

public partial class ReplicatorSimulationPipeline
{
    internal double ClockCompensation => fixedClockCompensation;
    internal void RestoreWorldClock(SimulationClockSnapshot clock, double compensation)
    {
        ApplyClockSnapshot(clock);
        fixedClockCompensation = compensation;
    }
}

public sealed partial class GeodesicSurfaceTemperatureField
{
    internal void ConfigureSnapshotModel(GeodesicThermalModel model) => thermalModel = model;
    internal void CaptureClimateSettings(SimulationStartupConfig settings)
    {
        settings.baseTempKelvin = baseTemperatureKelvin;
        settings.insolationTempGain = insolationTemperatureGainKelvin;
        if (activeThermalModel == GeodesicThermalModel.ApproximateEcologicalProfiles)
            settings.approximateThermalIntervalSeconds = activeUpdateIntervalSeconds;
    }
}

public partial class SimulationStartupController
{
    // Use the ordinary generation stages, without writing the startup profile,
    // creating founders or publishing a frame of the initial state.
    internal void RegenerateForSnapshot(GeodesicWorldSnapshot world)
    {
        ResolveReferences();
        replicatorManager.DeinitializeForStartupMenu();
        replicatorManager.SelectGeodesicScheduling(world.scheduling);
        sunSkyRotator.scaleRotationWithSimulationSpeed = world.simulationTimeSun;
        var g = world.generator;
        planetGenerator.radius = g.radius;
        planetGenerator.enableGeodesicTerrainDisplacement = world.terrainDisplacement;
        planetGenerator.ApplyGeodesicTerrainSettings(world.terrain);
        planetGenerator.usePlanetSeedForTerrain = g.usePlanetSeedForTerrain;
        planetGenerator.customTerrainSeed = g.customTerrainSeed;
        planetGenerator.usePlanetSeedForVisuals = g.usePlanetSeedForVisuals;
        planetGenerator.customVisualSeed = g.customVisualSeed;
        planetGenerator.geodesicRenderSubdivisionLevel = world.renderSubdivision;
        planetGenerator.GetComponent<GeodesicSurfaceTemperatureField>().ConfigureSnapshotModel(world.thermalModel);
        currentConfig = world.settings;
        ApplyBenchmarkExperiments(world.execution);
        try
        {
            foreach (var _ in ApplyConfigStages(currentConfig)) { }
        }
        finally { planetGenerator.DiscardGeodesicSnapshot(); }
        Require(planetGenerator.GetComponent<GeodesicSurfaceTemperatureField>().ActiveUpdateIntervalSeconds == world.thermalInterval
            && GeodesicWorldSnapshot.TerrainDigest(planetGenerator) == world.terrainDigest,
            "Planet geometry, vents or cadence changed. Load with the original build.");
        replicatorManager.VisualPreparationMode = visualPreparation;
        Require(replicatorManager.InitializeForSimulation(false, lifecycleThermalSampling, lifecycleThermalExecution,
            passiveMovement, passiveRadialPose, activeMovement, currentConfig.geodesicBiologicalStepSeconds),
            "Could not initialize geodesic biology.");
    }

    internal void CancelSnapshotRestore(SimulationStartupConfig previous, SimulationStartupProfiles.ExperimentSettings execution)
    {
        ClearRuntimePlanetState("snapshot restore failed");
        currentConfig = previous;
        ApplyBenchmarkExperiments(execution);
    }
}

public partial class SimulationSaveLoadService
{
    private SimulationStartupController Startup => FindFirstObjectByType<SimulationStartupController>();

    internal MemoryStream CaptureGeodesic()
    {
        var startup = Startup;
        Require(startup != null && startup.StartupComplete && planetGenerator.IsPlanetInitialized
            && simulationPipeline != null && simulationPipeline.OwnsGeodesicEnvironment && replicatorManager != null && sunSkyRotator != null,
            "Wait for a fixed-step geodesic world to finish startup.");
        var ocean = planetGenerator.GetComponent<GeodesicOceanResourceField>();
        var thermal = planetGenerator.GetComponent<GeodesicSurfaceTemperatureField>();
        var settings = startup.CurrentConfig.Clone();
        settings.planetSeed = planetGenerator.randomSeed;
        settings.useRandomSeed = false;
        settings.geodesicSubdivisionLevel = planetGenerator.geodesicSimulationSubdivisionLevel;
        settings.geodesicBiologicalStepSeconds = (float)simulationPipeline.FixedBiologicalStepSeconds;
        settings.geodesicResourceTransportIntervalSeconds = ocean.TransportIntervalSeconds;
        settings.biology.Capture(replicatorManager);
        thermal.CaptureClimateSettings(settings);
        var world = new GeodesicWorldSnapshot
        {
            scheduling = replicatorManager.GeodesicScheduling, simulationTimeSun = sunSkyRotator.scaleRotationWithSimulationSpeed,
            settings = settings, execution = startup.StartupExperiments, generator = CapturePlanetGeneratorSnapshot(),
            terrain = planetGenerator.GetGeodesicTerrainSettings(), terrainDisplacement = planetGenerator.enableGeodesicTerrainDisplacement,
            renderSubdivision = planetGenerator.geodesicRenderSubdivisionLevel, layers = ocean.SourceGrid.MaximumLayerCount,
            time = simulationPipeline.SimulationTimeSeconds, steps = replicatorManager.SimulationStepCount,
            compensation = simulationPipeline.ClockCompensation, sun = sunSkyRotator.CaptureSnapshot(),
            thermalModel = thermal.ActiveThermalModel, thermalInterval = thermal.ActiveUpdateIntervalSeconds,
            terrainDigest = GeodesicWorldSnapshot.TerrainDigest(planetGenerator)
        };
        world.generator.seaLevel = planetGenerator.GeodesicSeaLevelRadius;
        world.Validate(settings.geodesicSubdivisionLevel);
        var body = new MemoryStream();
        var archive = new GeodesicArchive(body, false);
        archive.Metadata(world);
        TransferWorld(archive, world);
        return body;
    }

    private void TransferWorld(GeodesicArchive archive, GeodesicWorldSnapshot world)
    {
        int cells = GeodesicGridTopology.ExpectedCellCount(world.settings.geodesicSubdivisionLevel);
        var planet = archive.Checking ? null : planetGenerator;
        var grid = planet?.GetComponent<GeodesicOceanResourceField>().SourceGrid;
        int nodes = cells * world.layers;
        Require(archive.Checking || (grid.CellCount == cells && grid.NodeCapacity == nodes), "Ocean dimensions changed.");
        // Layer counts are a validation witness, never overwritten on the new grid.
        byte[] counts = archive.Reading ? new byte[cells] : grid.ActiveLayerCountByCell;
        archive.Block(counts.AsSpan(), cells);
        foreach (byte count in counts) Require(count <= world.layers, "Invalid ocean layer count.");
        Require(!archive.Applying || counts.AsSpan().SequenceEqual(grid.ActiveLayerCountByCell), "Ocean layers changed.");
        GeodesicEnvironmentSnapshot.Transfer(archive, planet, cells, nodes, world.time);
        ReplicatorManager.TransferPopulation(archive, replicatorManager, counts);
        Require(archive.Remaining == 0, "Unexpected trailing snapshot data.");
    }

    private string SaveGeodesic()
    {
        using var body = CaptureGeodesic();
        Directory.CreateDirectory(SavesDirectory);
        string name = useTimestampedFileNames ? $"simv-{DateTime.Now:yyyyMMdd-HHmmss-fff}" : "quicksave";
        string path = Path.Combine(SavesDirectory, name + GeodesicArchive.Extension);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            GeodesicArchive.Write(temp, body, planetGenerator.geodesicSimulationSubdivisionLevel);
            ReplaceFile(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        Debug.Log($"Saved geodesic world at {simulationPipeline.SimulationTimeSeconds:R}s to {path}", this);
        return path;
    }

    private void ApplyGeodesic(MemoryStream body, int subdivision, bool checking)
    {
        body.Position = 0;
        var archive = new GeodesicArchive(body, true, checking);
        var world = archive.Metadata<GeodesicWorldSnapshot>(null);
        Require(world != null, "Missing geodesic settings.");
        world.Validate(subdivision);
        if (!checking) Startup.RegenerateForSnapshot(world);
        TransferWorld(archive, world);
        if (checking) return;
        var clock = new SimulationClockSnapshot { simulationTimeSeconds = world.time, simulationStepCount = world.steps };
        simulationPipeline.RestoreWorldClock(clock, world.compensation);
        Require(sunSkyRotator.ApplySnapshot(world.sun, clock), "Could not restore the solar clock.");
    }
}
