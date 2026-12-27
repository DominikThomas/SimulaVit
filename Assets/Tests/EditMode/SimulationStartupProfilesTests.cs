using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public class SimulationStartupProfilesTests
{
    private string dataPath;
    private SimulationStartupProfiles profiles;

    [SetUp]
    public void SetUp()
    {
        dataPath = Path.Combine(Path.GetTempPath(), "SimulaVitProfilesTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataPath);
        profiles = new SimulationStartupProfiles(dataPath);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(dataPath, recursive: true);

    [Test]
    public void NamedProfileRoundTripsAuthoritativeConfigAndEmptyAvailability()
    {
        var config = new SimulationStartupConfig
        {
            gridType = PlanetGridType.GeodesicIcosphere,
            planetSeed = 283,
            useRandomSeed = false,
            geodesicSubdivisionLevel = 5,
            geodesicBiologicalStepSeconds = .5f,
            geodesicTargetOceanCoveragePercent = 62.5f,
            geodesicFounderEmergenceMode = GeodesicFounderEmergenceMode.Gradual,
            geodesicFounderOngoingEmergence = true,
            initialSpawnCount = 337,
            simulationSpeedMultiplier = 10f,
            enablePerformanceRecording = true,
            performanceSummaryIntervalSeconds = 7f,
            performanceAppendTimestampToCsvFileName = false
        };
        config.biology.geodesicAvailability = default;
        config.biology.hydrogenToFermentationMutationChance = 0.02f;
        config.biology.hydrogenToSulfurMutationChance = 0f;
        config.biology.fermentationEnergyPerTick = 0.091f;
        config.biology.maxPopulation = 10000;
        config.ventVisuals.enableSmoke = false;
        SimulationStartupController.NormalizeAtmosphereComposition(config);
        var fallback = new SimulationStartupConfig();
        fallback.biology.hydrogenToFermentationMutationChance = 0.73f;

        const string name = "Écosystème — 10 000";
        profiles.Create(name, config, null);
        var loaded = new SimulationStartupProfiles(dataPath).Load(name, fallback, out var experiments);

        Assert.That(profiles.List(), Is.EqualTo(new[] { name }));
        Assert.That(loaded.biology.geodesicAvailability.metabolismMask, Is.Zero);
        Assert.That(loaded.biology.geodesicAvailability.locomotionMask, Is.Zero);
        Assert.That(loaded.biology.hydrogenToFermentationMutationChance, Is.EqualTo(0.02f));
        Assert.That(loaded.biology.fermentationEnergyPerTick, Is.EqualTo(0.091f));
        Assert.That(loaded.simulationSpeedMultiplier, Is.EqualTo(10f));
        Assert.That(loaded.geodesicBiologicalStepSeconds, Is.EqualTo(.5f));
        Assert.That(experiments.HasValue, Is.False);
        SimulationStartupController.NormalizeAtmosphereComposition(loaded);
        Assert.That(SimulationStartupController.SerializeSavedConfig(loaded),
            Is.EqualTo(SimulationStartupController.SerializeSavedConfig(config)));
    }

    [Test]
    public void SaveAsRejectsConflictsAndSaveOverwritesOnlyItsTarget()
    {
        profiles.Create("Café", new SimulationStartupConfig { planetSeed = 11 }, null);
        profiles.Create("Another", new SimulationStartupConfig { planetSeed = 22 }, null);
        var replacement = new SimulationStartupConfig { planetSeed = 33 };

        Assert.Throws<IOException>(() => profiles.Create("Café", replacement, null));
        Assert.Throws<IOException>(() => profiles.Create("CAFÉ", replacement, null));
        Assert.Throws<IOException>(() => profiles.Create("Cafe\u0301", replacement, null));
        Assert.That(profiles.Load("Café", null, out _).planetSeed, Is.EqualTo(11));

        profiles.Overwrite("Café", replacement, null);
        Assert.That(profiles.Load("Café", null, out _).planetSeed, Is.EqualTo(33));
        Assert.That(profiles.Load("Another", null, out _).planetSeed, Is.EqualTo(22));
    }

    [Test]
    public void RenamePreservesContentsAndDeleteLeavesOrdinaryConfigAlone()
    {
        string ordinaryPath = Path.Combine(dataPath, "startup_config.json");
        File.WriteAllText(ordinaryPath, "ordinary");
        profiles.Create("Original", new SimulationStartupConfig(), null);
        profiles.Create("Occupied", new SimulationStartupConfig(), null);
        byte[] before = File.ReadAllBytes(ProfilePath("Original"));

        Assert.Throws<IOException>(() => profiles.Rename("Original", "occupied"));
        profiles.Rename("Original", "Trial 2");

        Assert.That(File.Exists(ProfilePath("Original")), Is.False);
        Assert.That(File.ReadAllBytes(ProfilePath("Trial 2")), Is.EqualTo(before));
        profiles.Delete("Trial 2");
        Assert.That(profiles.List(), Is.EqualTo(new[] { "Occupied" }));
        Assert.That(File.ReadAllText(ordinaryPath), Is.EqualTo("ordinary"));
    }

    [TestCase("")]
    [TestCase(" ")]
    [TestCase(" leading")]
    [TestCase("trailing.")]
    [TestCase("../startup_config")]
    [TestCase("..\\startup_config")]
    [TestCase("C:\\external")]
    [TestCase("a:b")]
    [TestCase("NUL.json")]
    [TestCase("COM¹")]
    [TestCase("startup_config")]
    public void InvalidNamesCannotCreateRenameOrDeleteFiles(string name)
    {
        profiles.Create("Original", new SimulationStartupConfig(), null);
        Assert.Throws<ArgumentException>(() => profiles.Create(name, new SimulationStartupConfig(), null));
        Assert.Throws<ArgumentException>(() => profiles.Load(name, null, out _));
        Assert.Throws<ArgumentException>(() => profiles.Rename("Original", name));
        Assert.Throws<ArgumentException>(() => profiles.Delete(name));
        Assert.That(profiles.List(), Is.EqualTo(new[] { "Original" }));
    }

    [TestCase("not json")]
    [TestCase("{\"profileVersion\":1,\"configurationJson\":\"bad json\"}")]
    [TestCase("{\"profileVersion\":1,\"configurationJson\":\"{}\"}")]
    [TestCase("{\"profileVersion\":1,\"configurationJson\":\"{\\\"version\\\":999}\"}")]
    [TestCase("{\"profileVersion\":99,\"configurationJson\":\"{\\\"version\\\":25}\"}")]
    public void InvalidProfilesCannotLoadOrOverwriteAndOtherProfilesStillWork(string json)
    {
        profiles.Create("Valid", new SimulationStartupConfig { planetSeed = 44 }, null);
        File.WriteAllText(ProfilePath("Invalid"), json);

        Assert.Throws<InvalidDataException>(() => profiles.Load("Invalid", null, out _));
        Assert.Throws<InvalidDataException>(() => profiles.Overwrite("Invalid", new SimulationStartupConfig(), null));
        Assert.That(File.ReadAllText(ProfilePath("Invalid")), Is.EqualTo(json));
        Assert.That(profiles.Load("Valid", null, out _).planetSeed, Is.EqualTo(44));
    }

    [Test]
    public void EmbeddedHistoricalConfigUsesExistingMigrationAndSceneFallback()
    {
        const string oldConfig = "{\"version\":6,\"atmosphericN2Bar\":2,\"atmosphericCO2Bar\":0.5}";
        File.WriteAllText(ProfilePath("Historical"), JsonUtility.ToJson(new HistoricalProfile { configurationJson = oldConfig }));
        var fallback = new SimulationStartupConfig();
        fallback.simulationSpeedMultiplier = 2f;
        fallback.biology.hydrogenToFermentationMutationChance = 0.027f;

        var loaded = profiles.Load("Historical", fallback, out _);

        Assert.That(loaded.initialAtmospherePressureBar, Is.EqualTo(2.5f));
        Assert.That(loaded.atmosphericCO2Fraction, Is.EqualTo(0.2f));
        Assert.That(loaded.biology.geodesicAvailability.metabolismMask, Is.EqualTo(GeodesicBiologyAvailability.CoreMetabolisms));
        Assert.That(loaded.biology.geodesicAvailability.locomotionMask, Is.EqualTo(GeodesicBiologyAvailability.AllLocomotions));
        Assert.That(loaded.biology.hydrogenToFermentationMutationChance, Is.EqualTo(0.027f));
        Assert.That(loaded.simulationSpeedMultiplier, Is.EqualTo(2f));
    }

    [TestCase(VisualPreparationExecutionMode.ReferenceManaged)]
    [TestCase(VisualPreparationExecutionMode.OptimizedManaged)]
    public void ExperimentSettingsRequireOptInToCaptureAndApply(VisualPreparationExecutionMode savedPreparation)
    {
        var config = new SimulationStartupConfig { enablePerformanceRecording = true };
        profiles.Create("Basic", config, null);
        profiles.Create("Detailed", config,
            new SimulationStartupProfiles.ExperimentSettings(true, LifecycleThermalSamplingMode.Reference,
                LifecycleThermalExecutionMode.ReferenceManaged, new PassiveMovementOptions
                {
                    Mode = PassiveMovementExecutionMode.StagedManaged, BatchSize = 128, MinimumNativeCount = 250
                }, PassiveRadialPoseExecutionMode.OptimizedManaged, ActiveMovementExecutionMode.OptimizedManaged,
                savedPreparation));

        profiles.Load("Detailed", null, out var detailedSettings);
        bool detailed = false;
        var mode = LifecycleThermalSamplingMode.Optimized;
        var execution = LifecycleThermalExecutionMode.OptimizedManaged;
        var passive = PassiveMovementOptions.Default;
        var radial = PassiveRadialPoseExecutionMode.ReferenceManaged;
        var sessionPreparation = savedPreparation == VisualPreparationExecutionMode.ReferenceManaged
            ? VisualPreparationExecutionMode.OptimizedManaged : VisualPreparationExecutionMode.ReferenceManaged;
        var preparation = sessionPreparation;
        Assert.That(SimulationStartupController.ResolveProfileExperiments(false, detailedSettings, ref detailed, ref mode,
            ref execution, ref passive, ref radial, ref preparation), Is.Null);
        Assert.That(preparation, Is.EqualTo(sessionPreparation));
        Assert.That(detailed, Is.False);
        Assert.That(mode, Is.EqualTo(LifecycleThermalSamplingMode.Optimized));
        Assert.That(execution, Is.EqualTo(LifecycleThermalExecutionMode.OptimizedManaged));
        Assert.That(passive.Mode, Is.EqualTo(PassiveMovementExecutionMode.BurstParallel));
        Assert.That(radial, Is.EqualTo(PassiveRadialPoseExecutionMode.ReferenceManaged));

        Assert.That(SimulationStartupController.ResolveProfileExperiments(true, detailedSettings, ref detailed, ref mode,
            ref execution, ref passive, ref radial, ref preparation), Is.EqualTo(ActiveMovementExecutionMode.OptimizedManaged));
        Assert.That(preparation, Is.EqualTo(savedPreparation));
        Assert.That(detailed, Is.True);
        Assert.That(mode, Is.EqualTo(LifecycleThermalSamplingMode.Reference));
        Assert.That(execution, Is.EqualTo(LifecycleThermalExecutionMode.ReferenceManaged));
        Assert.That(passive.Mode, Is.EqualTo(PassiveMovementExecutionMode.StagedManaged));
        Assert.That(passive.BatchSize, Is.EqualTo(128));
        Assert.That(passive.MinimumNativeCount, Is.EqualTo(250));
        Assert.That(radial, Is.EqualTo(PassiveRadialPoseExecutionMode.OptimizedManaged));

        var loaded = profiles.Load("Basic", null, out var missingSettings);
        radial = PassiveRadialPoseExecutionMode.ReferenceManaged;
        preparation = VisualPreparationExecutionMode.ReferenceManaged;
        Assert.That(SimulationStartupController.ResolveProfileExperiments(false, missingSettings, ref detailed, ref mode,
            ref execution, ref passive, ref radial, ref preparation), Is.EqualTo(ActiveMovementExecutionMode.ReferenceManaged));
        Assert.That(preparation, Is.EqualTo(VisualPreparationExecutionMode.OptimizedManaged));
        Assert.That(detailed, Is.False);
        Assert.That(mode, Is.EqualTo(LifecycleThermalSamplingMode.Optimized));
        Assert.That(execution, Is.EqualTo(LifecycleThermalExecutionMode.OptimizedManaged));
        Assert.That(passive.Mode, Is.EqualTo(PassiveMovementExecutionMode.BurstParallel));
        Assert.That(passive.BatchSize, Is.EqualTo(64));
        Assert.That(passive.MinimumNativeCount, Is.Zero);
        Assert.That(radial, Is.EqualTo(PassiveRadialPoseExecutionMode.OptimizedManaged));
        StringAssert.DoesNotContain("lifecycleThermalSamplingMode", SimulationStartupController.SerializeSavedConfig(loaded));
        StringAssert.DoesNotContain("lifecycleThermalExecutionMode", SimulationStartupController.SerializeSavedConfig(loaded));
        StringAssert.DoesNotContain("detailedGeodesicProfiling", SimulationStartupController.SerializeSavedConfig(loaded));
        StringAssert.DoesNotContain("passiveMovementExecutionMode", SimulationStartupController.SerializeSavedConfig(loaded));
        StringAssert.DoesNotContain("passiveRadialPoseExecutionMode", SimulationStartupController.SerializeSavedConfig(loaded));
        StringAssert.DoesNotContain("activeMovementExecutionMode", SimulationStartupController.SerializeSavedConfig(loaded));
        StringAssert.DoesNotContain("visualPreparationExecutionMode", SimulationStartupController.SerializeSavedConfig(loaded));

        var invalidActive = new SimulationStartupProfiles.ExperimentSettings { activeMovementExecutionMode = "invalid" };
        Assert.That(invalidActive.ActiveMovement, Is.EqualTo(ActiveMovementExecutionMode.ReferenceManaged));
    }

    [TestCase(null, VisualPreparationExecutionMode.OptimizedManaged)]
    [TestCase("", VisualPreparationExecutionMode.OptimizedManaged)]
    [TestCase("FutureMode", VisualPreparationExecutionMode.ReferenceManaged)]
    [TestCase("2", VisualPreparationExecutionMode.ReferenceManaged)]
    public void VisualPreparationMetadataUsesDefaultOrSafeFallback(string mode, VisualPreparationExecutionMode expected)
    {
        var experiments = new SimulationStartupProfiles.ExperimentSettings { visualPreparationExecutionMode = mode };
        Assert.That(experiments.VisualPreparation, Is.EqualTo(expected));
    }

    [TestCase("", true)]
    [TestCase(",\"lifecycleThermalExecutionMode\":\"\"", true)]
    [TestCase(",\"lifecycleThermalExecutionMode\":\"ReferenceManaged\"", false)]
    [TestCase(",\"lifecycleThermalExecutionMode\":\"OptimizedManaged\"", true)]
    [TestCase(",\"lifecycleThermalExecutionMode\":\"FutureMode\"", false)]
    public void LegacyAndExplicitExecutionModesKeepOtherSavedExperiments(string optionalField, bool expectOptimized)
    {
        File.WriteAllText(ProfilePath("Earlier"),
            "{\"profileVersion\":1,\"configurationJson\":\"{\\\"version\\\":6}\",\"includesExperimentSettings\":true,"
            + "\"experimentSettings\":{\"detailedGeodesicProfiling\":true,\"lifecycleThermalSamplingMode\":\"Reference\""
            + optionalField + "}}");
        profiles.Load("Earlier", new SimulationStartupConfig(), out var experiments);
        bool detailed = false;
        var sampling = LifecycleThermalSamplingMode.Optimized;
        var execution = expectOptimized ? LifecycleThermalExecutionMode.ReferenceManaged : LifecycleThermalExecutionMode.OptimizedManaged;
        var passive = new PassiveMovementOptions { Mode = PassiveMovementExecutionMode.BurstSequential };
        var radial = PassiveRadialPoseExecutionMode.ReferenceManaged;
        var preparation = VisualPreparationExecutionMode.ReferenceManaged;
        SimulationStartupController.ResolveProfileExperiments(true, experiments, ref detailed, ref sampling, ref execution, ref passive, ref radial, ref preparation);
        Assert.That(preparation, Is.EqualTo(VisualPreparationExecutionMode.OptimizedManaged));
        Assert.That(detailed, Is.True);
        Assert.That(sampling, Is.EqualTo(LifecycleThermalSamplingMode.Reference));
        Assert.That(execution, Is.EqualTo(expectOptimized
            ? LifecycleThermalExecutionMode.OptimizedManaged : LifecycleThermalExecutionMode.ReferenceManaged));
        Assert.That(passive.Mode, Is.EqualTo(PassiveMovementExecutionMode.BurstParallel));
        Assert.That(passive.BatchSize, Is.EqualTo(64));
        Assert.That(passive.MinimumNativeCount, Is.Zero);
        Assert.That(radial, Is.EqualTo(PassiveRadialPoseExecutionMode.OptimizedManaged));
    }

    [Test]
    public void ResetAdvancedRestoresIndependentExperimentDefaults()
    {
        var owner = new GameObject("Startup experiment reset");
        owner.SetActive(false);
        try
        {
            var controller = owner.AddComponent<SimulationStartupController>();
            const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(SimulationStartupController);
            var detailed = type.GetField("detailedGeodesicProfiling", instance);
            var sampling = type.GetField("lifecycleThermalSampling", instance);
            var execution = type.GetField("lifecycleThermalExecution", instance);
            var passive = type.GetField("passiveMovement", instance);
            var radialPose = type.GetField("passiveRadialPose", instance);
            var preparation = type.GetField("visualPreparation", instance);
            Assert.That(preparation.GetValue(controller), Is.EqualTo(VisualPreparationExecutionMode.OptimizedManaged));
            Assert.That(detailed.GetValue(controller), Is.False);
            Assert.That(sampling.GetValue(controller), Is.EqualTo(LifecycleThermalSamplingMode.Optimized));
            Assert.That(execution.GetValue(controller), Is.EqualTo(LifecycleThermalExecutionMode.OptimizedManaged));
            var fresh = (PassiveMovementOptions)passive.GetValue(controller);
            Assert.That(fresh.Mode, Is.EqualTo(PassiveMovementExecutionMode.BurstParallel));
            Assert.That(fresh.BatchSize, Is.EqualTo(64));
            Assert.That(fresh.MinimumNativeCount, Is.Zero);
            Assert.That(radialPose.GetValue(controller), Is.EqualTo(PassiveRadialPoseExecutionMode.OptimizedManaged));
            detailed.SetValue(controller, true);
            preparation.SetValue(controller, VisualPreparationExecutionMode.ReferenceManaged);
            sampling.SetValue(controller, LifecycleThermalSamplingMode.Reference);
            execution.SetValue(controller, LifecycleThermalExecutionMode.ReferenceManaged);
            radialPose.SetValue(controller, PassiveRadialPoseExecutionMode.ReferenceManaged);
            passive.SetValue(controller, new PassiveMovementOptions
            {
                Mode = PassiveMovementExecutionMode.ReferenceManaged, BatchSize = 256, MinimumNativeCount = 900
            });
            controller.ResetAdvancedToDefaults();
            Assert.That(preparation.GetValue(controller), Is.EqualTo(VisualPreparationExecutionMode.OptimizedManaged));
            Assert.That(detailed.GetValue(controller), Is.False);
            Assert.That(sampling.GetValue(controller), Is.EqualTo(LifecycleThermalSamplingMode.Optimized));
            Assert.That(execution.GetValue(controller), Is.EqualTo(LifecycleThermalExecutionMode.OptimizedManaged));
            var reset = (PassiveMovementOptions)passive.GetValue(controller);
            Assert.That(reset.Mode, Is.EqualTo(PassiveMovementExecutionMode.BurstParallel));
            Assert.That(reset.BatchSize, Is.EqualTo(64));
            Assert.That(reset.MinimumNativeCount, Is.Zero);
            Assert.That(radialPose.GetValue(controller), Is.EqualTo(PassiveRadialPoseExecutionMode.OptimizedManaged));
            preparation.SetValue(controller, VisualPreparationExecutionMode.ReferenceManaged);
            detailed.SetValue(controller, true);
            controller.ResetDefaults();
            Assert.That(preparation.GetValue(controller), Is.EqualTo(VisualPreparationExecutionMode.OptimizedManaged));
            Assert.That(detailed.GetValue(controller), Is.True);
        }
        finally { UnityEngine.Object.DestroyImmediate(owner); }
    }

    [TestCase(0, "ReferenceManaged")]
    [TestCase(1, "StagedManaged")]
    [TestCase(2, "BurstSequential")]
    [TestCase(3, "BurstParallel")]
    public void NamedProfilesRoundTripExplicitPassiveModes(int value, string modeName)
    {
        var savedMode = (PassiveMovementExecutionMode)value;
        profiles.Create("Explicit mode", new SimulationStartupConfig(),
            new SimulationStartupProfiles.ExperimentSettings(false, LifecycleThermalSamplingMode.Optimized,
                LifecycleThermalExecutionMode.OptimizedManaged, new PassiveMovementOptions
                {
                    Mode = savedMode, BatchSize = 128, MinimumNativeCount = 17
                }));
        profiles.Load("Explicit mode", null, out var saved);
        Assert.That(saved.Value.passiveMovementExecutionMode, Is.EqualTo(modeName));
        bool detailed = false;
        var sampling = LifecycleThermalSamplingMode.Optimized;
        var execution = LifecycleThermalExecutionMode.OptimizedManaged;
        var movement = PassiveMovementOptions.Default;
        var radial = PassiveRadialPoseExecutionMode.ReferenceManaged;
        var preparation = VisualPreparationExecutionMode.ReferenceManaged;
        SimulationStartupController.ResolveProfileExperiments(true, saved, ref detailed, ref sampling, ref execution, ref movement, ref radial, ref preparation);
        Assert.That(movement.Mode, Is.EqualTo(savedMode));
        Assert.That(movement.BatchSize, Is.EqualTo(128));
        Assert.That(movement.MinimumNativeCount, Is.EqualTo(17));
        Assert.That(radial, Is.EqualTo(PassiveRadialPoseExecutionMode.OptimizedManaged));
    }

    [TestCase(null, false)]
    [TestCase("", false)]
    [TestCase("n/a", false)]
    [TestCase("99", false)]
    [TestCase("FutureMode", false)]
    [TestCase("ReferenceManaged", true)]
    [TestCase("OptimizedManaged", false)]
    public void NamedProfileRadialPoseMetadataPreservesOrdinarySettings(string mode, bool expectReference)
    {
        var config = new SimulationStartupConfig { simulationSpeedMultiplier = 5f };
        config.biology.hydrogenToFermentationMutationChance = .02f;
        var experiments = new SimulationStartupProfiles.ExperimentSettings(false, LifecycleThermalSamplingMode.Optimized,
            LifecycleThermalExecutionMode.OptimizedManaged, PassiveMovementOptions.Default)
        {
            passiveRadialPoseExecutionMode = mode
        };
        profiles.Create("Radial pose", config, experiments);
        var loaded = profiles.Load("Radial pose", new SimulationStartupConfig(), out var saved);
        var expectedRadial = expectReference
            ? PassiveRadialPoseExecutionMode.ReferenceManaged : PassiveRadialPoseExecutionMode.OptimizedManaged;
        Assert.That(saved.Value.PassiveRadialPose, Is.EqualTo(expectedRadial));
        bool detailed = false;
        var sampling = LifecycleThermalSamplingMode.Optimized;
        var execution = LifecycleThermalExecutionMode.OptimizedManaged;
        var movement = PassiveMovementOptions.Default;
        var radial = expectReference ? PassiveRadialPoseExecutionMode.OptimizedManaged : PassiveRadialPoseExecutionMode.ReferenceManaged;
        var preparation = VisualPreparationExecutionMode.ReferenceManaged;
        SimulationStartupController.ResolveProfileExperiments(true, saved, ref detailed, ref sampling, ref execution, ref movement, ref radial, ref preparation);
        Assert.That(radial, Is.EqualTo(expectedRadial));
        Assert.That(saved.Value.PassiveMovement.Mode, Is.EqualTo(PassiveMovementExecutionMode.BurstParallel));
        Assert.That(loaded.simulationSpeedMultiplier, Is.EqualTo(5f));
        Assert.That(loaded.biology.hydrogenToFermentationMutationChance, Is.EqualTo(.02f));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("n/a")]
    [TestCase("FutureMode")]
    public void MissingOrUnknownPassiveModeFallsBackAndNormalizesInvalidControls(string savedMode)
    {
        var experiments = new SimulationStartupProfiles.ExperimentSettings(true, LifecycleThermalSamplingMode.Optimized,
            LifecycleThermalExecutionMode.OptimizedManaged)
        {
            passiveMovementExecutionMode = savedMode,
            passiveMovementParallelBatchSize = -3,
            passiveMovementMinimumNativeCount = -1
        };
        profiles.Create("Unknown", new SimulationStartupConfig(), experiments);
        profiles.Load("Unknown", null, out var saved);
        Assert.That(saved.Value.PassiveMovement.Mode, Is.EqualTo(PassiveMovementExecutionMode.BurstParallel));
        Assert.That(saved.Value.PassiveMovement.BatchSize, Is.EqualTo(64));
        Assert.That(saved.Value.PassiveMovement.MinimumNativeCount, Is.Zero);
    }

    [Test]
    public void DisabledAutoSaveLeavesOrdinaryFileUntouchedAndExplicitProfilesStillSave()
    {
        string ordinaryPath = Path.Combine(dataPath, "startup_config.json");
        File.WriteAllText(ordinaryPath, "existing setup");
        var owner = new GameObject("Uninitialized startup controller");
        owner.SetActive(false);
        try
        {
            var controller = owner.AddComponent<SimulationStartupController>();
            const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(SimulationStartupController);
            type.GetField("savedConfigFileName", instance).SetValue(controller, ordinaryPath);
            type.GetField("saveStartupConfigOnStart", instance).SetValue(controller, false);
            type.GetField("logAppliedStartupConfig", instance).SetValue(controller, false);
            var uiState = type.GetField("startupUiState", instance);
            uiState.SetValue(controller, Enum.Parse(uiState.FieldType, "ConfigScreen"));
            type.GetField("profileStore", instance).SetValue(controller, profiles);

            // Generated startup, Back and application quit funnel through these methods.
            type.GetMethod("SaveLastUsedStartupConfig", instance).Invoke(controller, null);
            type.GetMethod("SaveSetupDraft", instance).Invoke(controller, null);
            type.GetMethod("OnApplicationQuit", instance).Invoke(controller, null);
            type.GetMethod("SaveSelectedProfile", instance).Invoke(controller, new object[] { "Explicit", false });

            Assert.That(File.ReadAllText(ordinaryPath), Is.EqualTo("existing setup"));
            Assert.That(profiles.List(), Is.EqualTo(new[] { "Explicit" }));
        }
        finally { UnityEngine.Object.DestroyImmediate(owner); }
    }

    [Test]
    public void EnabledAutoSaveOmitsRadialPoseSelectionAndPreservesOrdinarySettings()
    {
        string ordinaryPath = Path.Combine(dataPath, "startup_config.json");
        var owner = new GameObject("Startup auto-save experiment isolation");
        owner.SetActive(false);
        try
        {
            var controller = owner.AddComponent<SimulationStartupController>();
            const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(SimulationStartupController);
            type.GetField("savedConfigFileName", instance).SetValue(controller, ordinaryPath);
            type.GetField("saveStartupConfigOnStart", instance).SetValue(controller, true);
            type.GetField("logAppliedStartupConfig", instance).SetValue(controller, false);
            type.GetField("profileStore", instance).SetValue(controller, profiles);
            var radialPose = type.GetField("passiveRadialPose", instance);
            radialPose.SetValue(controller, PassiveRadialPoseExecutionMode.ReferenceManaged);
            controller.CurrentConfig.simulationSpeedMultiplier = 5f;
            controller.CurrentConfig.biology.hydrogenToFermentationMutationChance = .02f;

            type.GetMethod("SaveLastUsedStartupConfig", instance).Invoke(controller, null);
            Assert.That(File.ReadAllText(ordinaryPath), Does.Not.Contain("passiveRadialPoseExecutionMode"));
            Assert.That(radialPose.GetValue(controller), Is.EqualTo(PassiveRadialPoseExecutionMode.ReferenceManaged));

            controller.ResetAdvancedToDefaults();
            Assert.That(type.GetMethod("LoadSavedStartupConfig", instance).Invoke(controller, null), Is.True);
            Assert.That(radialPose.GetValue(controller), Is.EqualTo(PassiveRadialPoseExecutionMode.OptimizedManaged));
            Assert.That(controller.CurrentConfig.simulationSpeedMultiplier, Is.EqualTo(5f));
            Assert.That(controller.CurrentConfig.biology.hydrogenToFermentationMutationChance, Is.EqualTo(.02f));
        }
        finally { UnityEngine.Object.DestroyImmediate(owner); }
    }

    [Test]
    public void CaptureSnapshotMatchesCsvStemAndSeparatesRequestedAndResolvedSeed()
    {
        string csv = Path.Combine(dataPath, "simulation_performance_20261126_005950_509_2.csv");
        File.WriteAllText(csv, "header\n");
        var effective = new SimulationStartupConfig { planetSeed = 847, useRandomSeed = false, enablePerformanceRecording = true };
        var experiments = new SimulationStartupProfiles.ExperimentSettings(true, LifecycleThermalSamplingMode.Optimized,
            LifecycleThermalExecutionMode.OptimizedManaged);

        SimulationStartupController.WriteStartupCaptureSnapshot(csv, effective, 283, true, "Trial", true, experiments);

        string path = Path.Combine(dataPath, "simulation_performance_20261126_005950_509_2.config.json");
        var snapshot = JsonUtility.FromJson<SnapshotProbe>(File.ReadAllText(path));
        Assert.That(snapshot.sourceProfileName, Is.EqualTo("Trial"));
        Assert.That(snapshot.profileModified, Is.True);
        Assert.That(snapshot.configuredSeed, Is.EqualTo(283));
        Assert.That(snapshot.configuredUseRandomSeed, Is.True);
        Assert.That(snapshot.resolvedWorldSeed, Is.EqualTo(847));
        Assert.That(snapshot.configuration.planetSeed, Is.EqualTo(847));
        Assert.That(snapshot.configuration.useRandomSeed, Is.False);
        Assert.That(snapshot.configuration.enablePerformanceRecording, Is.True);
        Assert.That(snapshot.experimentSettings.detailedGeodesicProfiling, Is.True);
        Assert.That(snapshot.experimentSettings.ThermalMode, Is.EqualTo(LifecycleThermalSamplingMode.Optimized));
        Assert.That(snapshot.experimentSettings.lifecycleThermalExecutionMode, Is.EqualTo("OptimizedManaged"));
        Assert.That(snapshot.experimentSettings.passiveRadialPoseExecutionMode, Is.EqualTo("OptimizedManaged"));
        Assert.That(snapshot.experimentSettings.visualPreparationExecutionMode, Is.EqualTo("OptimizedManaged"));
        Assert.Throws<IOException>(() =>
            SimulationStartupController.WriteStartupCaptureSnapshot(csv, effective, 0, false, null, false, experiments));
        Assert.That(File.ReadAllText(csv), Is.EqualTo("header\n"));
    }

    private string ProfilePath(string name) => Path.Combine(profiles.OpenDirectory(), name + ".profile.json");

    [Serializable]
    private sealed class HistoricalProfile
    {
        public int profileVersion = 1;
        public string configurationJson;
    }

    [Serializable]
    private sealed class SnapshotProbe
    {
        [Serializable]
        public sealed class Configuration
        {
            public int planetSeed;
            public bool useRandomSeed, enablePerformanceRecording;
        }

        public string sourceProfileName;
        public bool profileModified, configuredUseRandomSeed;
        public int configuredSeed, resolvedWorldSeed;
        public Configuration configuration;
        public SimulationStartupProfiles.ExperimentSettings experimentSettings;
    }
}
