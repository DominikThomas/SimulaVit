using NUnit.Framework;

public class SimulationStartupConfigTests
{
    [TestCase(0f)]
    [TestCase(12.5f)]
    public void PopulationLogIntervalRoundTripsAndResetsWithAdvancedSettings(float seconds)
    {
        var config = new SimulationStartupConfig { populationTelemetryIntervalSimSeconds = seconds };
        var loaded = SimulationStartupController.DeserializeSavedConfig(
            SimulationStartupController.SerializeSavedConfig(config), new SimulationStartupConfig());
        Assert.That(loaded.populationTelemetryIntervalSimSeconds, Is.EqualTo(seconds));
        SimulationStartupController.CopyAdvancedSettings(new SimulationStartupConfig(), loaded);
        Assert.That(loaded.populationTelemetryIntervalSimSeconds, Is.EqualTo(30f));
        Assert.That(SimulationStartupController.DeserializeSavedConfig("{\"version\":25}", null)
            .populationTelemetryIntervalSimSeconds, Is.EqualTo(30f));
    }

    [TestCase(ReplicatorSimulationPipeline.BenchmarkStepSeconds)]
    [TestCase(.1f)]
    [TestCase(.2f)]
    [TestCase(.5f)]
    [TestCase(1f)]
    public void BiologicalStepRoundTripsAndResetsWithAdvancedSettings(float seconds)
    {
        var config = new SimulationStartupConfig { geodesicBiologicalStepSeconds = seconds, planetSeed = 123 };
        var loaded = SimulationStartupController.DeserializeSavedConfig(
            SimulationStartupController.SerializeSavedConfig(config), new SimulationStartupConfig());
        Assert.That(loaded.geodesicBiologicalStepSeconds, Is.EqualTo(seconds));
        SimulationStartupController.CopyAdvancedSettings(new SimulationStartupConfig(), loaded);
        Assert.That(loaded.geodesicBiologicalStepSeconds, Is.EqualTo(ReplicatorSimulationPipeline.BenchmarkStepSeconds));
        Assert.That(loaded.planetSeed, Is.EqualTo(123));
    }

    [TestCase(-1f)]
    [TestCase(0f)]
    [TestCase(.4f)]
    [TestCase(float.NaN)]
    [TestCase(float.PositiveInfinity)]
    public void UnsupportedBiologicalStepFallsBackToReference(float seconds)
    {
        Assert.That(SimulationStartupController.NormalizeBiologicalStep(seconds),
            Is.EqualTo(ReplicatorSimulationPipeline.BenchmarkStepSeconds));
    }

    [Test]
    public void MissingBiologicalStepKeepsHistoricalReference()
    {
        var fallback = new SimulationStartupConfig { geodesicBiologicalStepSeconds = .5f };
        var loaded = SimulationStartupController.DeserializeSavedConfig("{\"version\":25}", fallback);
        Assert.That(loaded.geodesicBiologicalStepSeconds, Is.EqualTo(ReplicatorSimulationPipeline.BenchmarkStepSeconds));
    }

    [TestCase(.1f, 3)]
    [TestCase(.2f, 6)]
    [TestCase(.5f, 15)]
    [TestCase(1f, 30)]
    public void CoarseDivisionProbabilityMatchesRepeatedReferenceSurvival(float elapsed, int trials)
    {
        const float rate = .8f, performance = .9f;
        double reference = GeodesicBiologyRuntime.DivisionProbability(rate, performance,
            ReplicatorSimulationPipeline.BenchmarkStepSeconds, false);
        double coarse = GeodesicBiologyRuntime.DivisionProbability(rate, performance, elapsed, true);
        Assert.That(coarse, Is.EqualTo(1 - System.Math.Pow(1 - reference, trials)).Within(1e-7));
    }

    [Test]
    public void MissingStartupSpeedPreservesHistoricalUnpausedSceneSpeed()
    {
        Assert.That(new SimulationStartupConfig().simulationSpeedMultiplier, Is.EqualTo(1f));
        var fallback = new SimulationStartupConfig { simulationSpeedMultiplier = 5f };
        var loaded = SimulationStartupController.DeserializeSavedConfig("{\"version\":25}", fallback);
        Assert.That(loaded.simulationSpeedMultiplier, Is.EqualTo(5f));
        Assert.That(SimulationStartupController.DeserializeSavedConfig("{}", null).simulationSpeedMultiplier, Is.EqualTo(1f));
    }

    [TestCase(-1f)]
    [TestCase(3f)]
    [TestCase(10.5f)]
    [TestCase(float.NaN)]
    [TestCase(float.PositiveInfinity)]
    [TestCase(float.NegativeInfinity)]
    public void UnsupportedStartupSpeedUsesSceneFallback(float value)
    {
        Assert.That(SimulationSpeedController.NormalizeStartupMultiplier(value, 2f), Is.EqualTo(2));
    }

    [TestCase(3, 5)]
    [TestCase(0, 0)]
    [TestCase(10, 10)]
    public void SavedStartupSpeedIsNormalizedAndPauseDoesNotChangeTheConfiguredSpeed(int saved, int expected)
    {
        var fallback = new SimulationStartupConfig { simulationSpeedMultiplier = 5f };
        var config = SimulationStartupController.DeserializeSavedConfig(
            $"{{\"version\":25,\"startPaused\":true,\"simulationSpeedMultiplier\":{saved}}}", fallback);
        Assert.That(config.startPaused, Is.True);
        Assert.That(config.simulationSpeedMultiplier, Is.EqualTo(expected));
        Assert.That(SimulationStartupController.InitialRequestedMultiplier(config, true, 5f), Is.Zero);
        Assert.That(SimulationStartupController.InitialRequestedMultiplier(config, false, 5f), Is.EqualTo(expected));
        Assert.That(config.simulationSpeedMultiplier, Is.EqualTo(expected));
    }
    [Test]
    public void GeologicalInfillIsOptInAndOlderRepairSettingsDoNotCarryOver()
    {
        var defaults = new SimulationStartupConfig();
        Assert.That(defaults.infillExcludedInlandBasins, Is.False);
        var old = SimulationStartupController.DeserializeSavedConfig(
            "{\"version\":19,\"repairTinyInlandSeaDepressions\":true,\"excludeSmallDisconnectedSeas\":true,\"minimumOceanComponentAreaFraction\":0.01,\"depressionRepairLimits\":{\"totalArea\":0.0005}}", defaults);
        Assert.That(old.infillExcludedInlandBasins, Is.False);
        Assert.That(old.excludeSmallDisconnectedSeas, Is.True);
        Assert.That(old.minimumOceanComponentAreaFraction, Is.EqualTo(.01f));
        Assert.That(old.basinInfillLimits.totalArea, Is.EqualTo(GeodesicBasinInfillLimits.Defaults.totalArea));

        var current = SimulationStartupController.DeserializeSavedConfig(
            "{\"version\":20,\"infillExcludedInlandBasins\":true,\"basinInfillLimits\":{\"totalArea\":0.12,\"liftFraction\":0.35,\"transitionGrade\":0.45}}", defaults);
        Assert.That(current.infillExcludedInlandBasins, Is.True);
        Assert.That(current.basinInfillLimits.totalArea, Is.EqualTo(.12f));
        Assert.That(current.basinInfillLimits.liftFraction, Is.EqualTo(.35f));
        Assert.That(current.basinInfillLimits.transitionGrade, Is.EqualTo(.45f));
    }

    [TestCase(20)]
    [TestCase(21)]
    [TestCase(22)]
    public void RetiredOutletSettingsDoNotChangeCarvingOrLakeSettings(int version)
    {
        string active = $"{{\"version\":{version},\"enableTerminationValleyCarving\":true,\"valleyCarvingPasses\":3," +
            "\"maximumValleyCarveDepth\":0.025,\"minimumValleyCarveRunoff\":5,\"valleyCarveWidth\":0.009," +
            "\"showValleyCarvingDebug\":true,\"generateHydrologicalLakes\":true,\"minimumLakeBasinAreaFraction\":0.000225," +
            "\"minimumLakeDepth\":0,\"infillExcludedInlandBasins\":true,\"colourRiversByUltimateDestination\":true";
        var loaded = SimulationStartupController.DeserializeSavedConfig(active +
            ",\"enableMajorOutletBreaching\":true,\"maximumMajorOutletDepth\":0.5," +
            "\"maximumMajorOutletVolume\":0.1,\"maximumMajorOutletDegrees\":35}", new SimulationStartupConfig());

        Assert.That(loaded.enableTerminationValleyCarving, Is.True);
        Assert.That(loaded.valleyCarvingPasses, Is.EqualTo(3));
        Assert.That(loaded.maximumValleyCarveDepth, Is.EqualTo(.025f));
        Assert.That(loaded.minimumValleyCarveRunoff, Is.EqualTo(5f));
        Assert.That(loaded.valleyCarveWidth, Is.EqualTo(.009f));
        Assert.That(loaded.showValleyCarvingDebug, Is.True);
        Assert.That(loaded.generateHydrologicalLakes, Is.True);
        Assert.That(loaded.minimumLakeBasinAreaFraction, Is.EqualTo(.000225f));
        Assert.That(loaded.minimumLakeDepth, Is.Zero);
        Assert.That(loaded.infillExcludedInlandBasins, Is.True);
        Assert.That(loaded.colourRiversByUltimateDestination, Is.EqualTo(version >= 22));
    }

    [Test]
    public void RiverThresholdDefaultsMigrationAndSaveLoad()
    {
        var defaults = new SimulationStartupConfig();
        Assert.That(defaults.riverFlowThreshold, Is.EqualTo(8f));
        Assert.That(defaults.majorRiverThreshold, Is.EqualTo(64f));
        Assert.That(defaults.colourRiversByUltimateDestination, Is.False);
        var custom = new SimulationStartupConfig { riverFlowThreshold = 2.5f, majorRiverThreshold = 90.25f, colourRiversByUltimateDestination = true };
        foreach (string json in new[] { "{}", "{\"version\":14}", "{\"version\":15}" })
        {
            var migrated = SimulationStartupController.DeserializeSavedConfig(json, custom);
            Assert.That(migrated.riverFlowThreshold, Is.EqualTo(8f));
            Assert.That(migrated.majorRiverThreshold, Is.EqualTo(64f));
            Assert.That(migrated.colourRiversByUltimateDestination, Is.False);
        }
        var type = typeof(SimulationStartupController).GetNestedType("SavedStartupConfig", System.Reflection.BindingFlags.NonPublic);
        var saved = type.GetMethod("FromConfig").Invoke(null, new object[] { custom });
        var loaded = SimulationStartupController.DeserializeSavedConfig(UnityEngine.JsonUtility.ToJson(saved), defaults);
        Assert.That(loaded.riverFlowThreshold, Is.EqualTo(custom.riverFlowThreshold));
        Assert.That(loaded.majorRiverThreshold, Is.EqualTo(custom.majorRiverThreshold));
        Assert.That(loaded.colourRiversByUltimateDestination, Is.True);
        Assert.That(loaded.Clone().riverFlowThreshold, Is.EqualTo(custom.riverFlowThreshold));
        var invalid = SimulationStartupController.DeserializeSavedConfig("{\"version\":15,\"riverFlowThreshold\":0,\"majorRiverThreshold\":-1}", defaults);
        Assert.That(invalid.riverFlowThreshold, Is.EqualTo(8f));
        Assert.That(invalid.majorRiverThreshold, Is.EqualTo(64f));
    }

    [TestCase(0f)]
    [TestCase(-1f)]
    [TestCase(float.NaN)]
    [TestCase(float.PositiveInfinity)]
    [TestCase(float.NegativeInfinity)]
    public void RiverThresholdRejectsNonPositiveOrNonFiniteValues(float value)
    {
        Assert.That(SimulationStartupController.NormalizeRiverThreshold(value, 8f), Is.EqualTo(8f));
        Assert.That(SimulationStartupController.NormalizeRiverThreshold(value, 64f), Is.EqualTo(64f));
    }

    [Test]
    public void RiverDebugDefaultsOffAndClonesIndependentlyOfAdvancedSettings()
    {
        var config = new SimulationStartupConfig();
        Assert.That(config.showRejectedUphillRiverSegments, Is.False);
        config.showRejectedUphillRiverSegments = true;
        Assert.That(config.Clone().showRejectedUphillRiverSegments, Is.True);
        SimulationStartupController.CopyAdvancedSettings(new SimulationStartupConfig(), config);
        Assert.That(config.showRejectedUphillRiverSegments, Is.True);
    }

    [TestCase(float.NaN, 2f)]
    [TestCase(float.PositiveInfinity, 2f)]
    [TestCase(0f, 2f)]
    [TestCase(-1f, 2f)]
    [TestCase(1.2f, 1f)]
    [TestCase(4.8f, 5f)]
    public void ApproximateThermalCadence_NormalizesSafely(float input, float expected)
    {
        Assert.That(SimulationStartupController.NormalizeToPreset(
            input,
            SimulationStartupController.ApproximateThermalIntervalPresets,
            SimulationStartupController.DefaultApproximateThermalIntervalSeconds), Is.EqualTo(expected));
    }

    [TestCase(float.NaN, 5f)]
    [TestCase(float.NegativeInfinity, 5f)]
    [TestCase(0f, 5f)]
    [TestCase(1.6f, 2f)]
    [TestCase(9f, 10f)]
    public void ResourceTransportCadence_NormalizesSafely(float input, float expected)
    {
        Assert.That(SimulationStartupController.NormalizeToPreset(
            input,
            SimulationStartupController.ResourceTransportIntervalPresets,
            SimulationStartupController.DefaultResourceTransportIntervalSeconds), Is.EqualTo(expected));
    }

    [Test]
    public void NewConfig_UsesValidatedProductionCadences()
    {
        var config = new SimulationStartupConfig();
        Assert.That(config.approximateThermalIntervalSeconds, Is.EqualTo(2f));
        Assert.That(config.geodesicResourceTransportIntervalSeconds, Is.EqualTo(5f));
        Assert.That(config.atmosphereInventoryPerBar, Is.EqualTo(1000f));
        Assert.That(config.airSeaExchangeHalfLifeSeconds, Is.EqualTo(300f));
        Assert.That(config.geodesicBiologySpawnDelaySeconds, Is.Zero);
        SimulationStartupController.NormalizeAtmosphereComposition(config);
        Assert.That(config.initialAtmospherePressureBar, Is.EqualTo(0.85f));
        Assert.That(config.atmosphericN2Bar, Is.EqualTo(0.8f).Within(1e-5f));
        Assert.That(config.atmosphericCO2Bar, Is.EqualTo(0.05f).Within(1e-5f));
        Assert.That(config.ventCO2PerTick, Is.EqualTo(0.02f));
        Assert.That(config.ventH2PerTick, Is.EqualTo(0.006f));
        Assert.That(config.ventH2SPerTick, Is.EqualTo(0.004f));
        Assert.That(config.ventFe2PerTick, Is.EqualTo(0.002f));
        Assert.That(config.geodesicVentH2PhysicalPerSecond, Is.EqualTo(10f));
        Assert.That(config.geodesicVentH2SPhysicalPerSecond, Is.Zero);
        Assert.That(config.geodesicVentCO2PhysicalPerSecond, Is.Zero);
        Assert.That(config.geodesicVentFe2PhysicalPerSecond, Is.Zero);
    }

    [Test]
    public void NormalResetPreservesEveryAdvancedSetting()
    {
        var defaults = new SimulationStartupConfig();
        var current = CreateCustomizedConfig();
        SimulationStartupConfig advancedBefore = current.Clone();

        SimulationStartupController.CopyNormalSettings(defaults, current);

        AssertNormalSettingsEqual(defaults, current);
        AssertAdvancedSettingsEqual(advancedBefore, current);
    }

    [Test]
    public void AdvancedResetPreservesEveryNormalSettingAndRestoresAirSeaDefault()
    {
        var defaults = new SimulationStartupConfig();
        var current = CreateCustomizedConfig();
        SimulationStartupConfig normalBefore = current.Clone();

        SimulationStartupController.CopyAdvancedSettings(defaults, current);

        AssertAdvancedSettingsEqual(defaults, current);
        AssertNormalSettingsEqual(normalBefore, current);
        Assert.That(current.airSeaExchangeHalfLifeSeconds, Is.EqualTo(300f));
    }

    [Test]
    public void NormalAndAdvancedResetsRemainSequentiallyIndependent()
    {
        var defaults = new SimulationStartupConfig();
        var current = CreateCustomizedConfig();
        SimulationStartupController.CopyNormalSettings(defaults, current);
        current.initialSpawnCount = 777;
        SimulationStartupController.CopyAdvancedSettings(defaults, current);
        Assert.That(current.initialSpawnCount, Is.EqualTo(777));

        current.airSeaExchangeHalfLifeSeconds = 17f;
        SimulationStartupController.CopyNormalSettings(defaults, current);
        Assert.That(current.airSeaExchangeHalfLifeSeconds, Is.EqualTo(17f));
    }

    [Test]
    public void PerformanceRecordingDefaultsAndSavedOptionsRoundTrip()
    {
        var defaults = new SimulationStartupConfig();
        var legacy = SimulationStartupController.DeserializeSavedConfig("{\"version\":24}", defaults);
        Assert.That(legacy.enablePerformanceRecording, Is.False);
        Assert.That(legacy.performanceWriteCsv, Is.True);
        Assert.That(legacy.performanceLogSummaryToConsole, Is.False);
        Assert.That(legacy.performanceSummaryIntervalSeconds, Is.EqualTo(5f));
        Assert.That(legacy.performanceAppendTimestampToCsvFileName, Is.True);

        var custom = CreateCustomizedConfig();
        var type = typeof(SimulationStartupController).GetNestedType("SavedStartupConfig", System.Reflection.BindingFlags.NonPublic);
        var saved = type.GetMethod("FromConfig").Invoke(null, new object[] { custom });
        var loaded = SimulationStartupController.DeserializeSavedConfig(UnityEngine.JsonUtility.ToJson(saved), defaults);
        Assert.That(loaded.enablePerformanceRecording, Is.True);
        Assert.That(loaded.performanceWriteCsv, Is.False);
        Assert.That(loaded.performanceLogSummaryToConsole, Is.True);
        Assert.That(loaded.performanceSummaryIntervalSeconds, Is.EqualTo(12.5f));
        Assert.That(loaded.performanceAppendTimestampToCsvFileName, Is.False);
    }

    [Test]
    public void SavedConfigFallbackUsesDefaultButExplicitZeroRemainsDisabled()
    {
        var defaults = new SimulationStartupConfig();
        SimulationStartupConfig missingField = SimulationStartupController.DeserializeSavedConfig(
            "{\"version\":7,\"initialSpawnCount\":42}", defaults);
        Assert.That(missingField.airSeaExchangeHalfLifeSeconds, Is.EqualTo(300f));

        SimulationStartupConfig explicitZero = SimulationStartupController.DeserializeSavedConfig(
            "{\"version\":7,\"airSeaExchangeHalfLifeSeconds\":0}", defaults);
        Assert.That(explicitZero.airSeaExchangeHalfLifeSeconds, Is.Zero);

        SimulationStartupConfig delayedBiology = SimulationStartupController.DeserializeSavedConfig(
            "{\"version\":7,\"geodesicBiologySpawnDelaySeconds\":300}", defaults);
        Assert.That(delayedBiology.geodesicBiologySpawnDelaySeconds, Is.EqualTo(300f));
    }

    [Test]
    public void SavedConfigWithoutPhysicalVentFieldsUsesNewDefaultsWithoutReinterpretingLegacyRates()
    {
        var defaults = new SimulationStartupConfig();
        SimulationStartupConfig migrated = SimulationStartupController.DeserializeSavedConfig(
            "{\"version\":7,\"gridType\":1,\"ventH2PerTick\":0.12,\"ventH2SPerTick\":0.004,\"ventCO2PerTick\":0.05,\"ventFe2PerTick\":0.002}", defaults);
        Assert.That(migrated.ventH2PerTick, Is.EqualTo(0.12f));
        Assert.That(migrated.geodesicVentH2PhysicalPerSecond, Is.EqualTo(10f));
        Assert.That(migrated.geodesicVentH2SPhysicalPerSecond, Is.Zero);
        Assert.That(migrated.geodesicVentCO2PhysicalPerSecond, Is.Zero);
        Assert.That(migrated.geodesicVentFe2PhysicalPerSecond, Is.Zero);
    }

    [Test]
    public void AtmosphereComposition_NormalizesTraceGasesAndUsesN2Remainder()
    {
        var config = new SimulationStartupConfig
        {
            initialAtmospherePressureBar = 2f,
            atmosphericCO2Fraction = 0.8f,
            atmosphericO2Fraction = 0.8f
        };
        SimulationStartupController.NormalizeAtmosphereComposition(config);
        float sum = config.atmosphericN2Bar + config.atmosphericCO2Bar + config.atmosphericO2Bar + config.atmosphericCH4Bar + config.atmosphericH2Bar + config.atmosphericH2SBar;
        Assert.That(sum, Is.EqualTo(2f).Within(1e-6f));
        Assert.That(config.atmosphericN2Bar, Is.Zero.Within(1e-6f));
        Assert.That(config.atmosphericCO2Bar, Is.EqualTo(1f).Within(1e-6f));
        Assert.That(config.atmosphericO2Bar, Is.EqualTo(1f).Within(1e-6f));
    }

    [Test]
    public void DenseAtmosphere_RequiresExplicitAdvancedOptIn()
    {
        var config = new SimulationStartupConfig { initialAtmospherePressureBar = 20f, allowDenseAtmosphere = false };
        SimulationStartupController.NormalizeAtmosphereComposition(config);
        Assert.That(config.initialAtmospherePressureBar, Is.EqualTo(5f));
        config.allowDenseAtmosphere = true;
        config.initialAtmospherePressureBar = 20f;
        SimulationStartupController.NormalizeAtmosphereComposition(config);
        Assert.That(config.initialAtmospherePressureBar, Is.EqualTo(20f));
    }

    [Test]
    public void LegacyPartialPressures_AreExplicitlyMigratedWithoutReinterpretation()
    {
        var config = new SimulationStartupConfig();
        SimulationStartupController.MigrateLegacyAtmospherePartials(config, 20f, 1f, 0.5f, 0f, 0f, 0f);
        Assert.That(config.initialAtmospherePressureBar, Is.EqualTo(21.5f));
        Assert.That(config.allowDenseAtmosphere, Is.True);
        Assert.That(config.atmosphericN2Bar, Is.EqualTo(20f).Within(1e-5f));
        Assert.That(config.atmosphericCO2Bar, Is.EqualTo(1f).Within(1e-5f));
        Assert.That(config.atmosphericO2Bar, Is.EqualTo(0.5f).Within(1e-5f));
    }

    private static SimulationStartupConfig CreateCustomizedConfig()
    {
        return new SimulationStartupConfig
        {
            planetSeed = 9876, useRandomSeed = false, gridType = PlanetGridType.GeodesicIcosphere,
            cubeSphereResolution = 99, axisTiltDegrees = 7f, dayLengthSeconds = 17f, yearLengthInDays = 23f,
            insolationTempGain = 12f, initialCO2 = 3f, initialO2 = 4f, initialCH4 = 5f,
            initialAtmospherePressureBar = 2f, atmosphericCO2Fraction = 0.1f, atmosphericO2Fraction = 0.2f,
            atmosphericCH4Fraction = 0.1f, atmosphericH2Fraction = 0.05f, atmosphericH2SFraction = 0.03f,
            initialDissolvedFe2Plus = 6f, ventClustering = 0.2f, ventH2PerTick = 0.1f,
            ventH2SPerTick = 0.2f, ventCO2PerTick = 0.3f, ventFe2PerTick = 0.4f, initialSpawnCount = 321,
            geodesicVentH2PhysicalPerSecond = 10.25f, geodesicVentH2SPhysicalPerSecond = 0.25f,
            geodesicVentCO2PhysicalPerSecond = 2f, geodesicVentFe2PhysicalPerSecond = 1f,
            geodesicSubdivisionLevel = 5, baseTempKelvin = 310f, terrestrialVentFraction = 0.7f,
            riverFlowThreshold = 3.5f, majorRiverThreshold = 120f,
            allowDenseAtmosphere = true, atmosphereInventoryPerBar = 4321f,
            airSeaExchangeHalfLifeSeconds = 17f, approximateThermalIntervalSeconds = 5f,
            geodesicResourceTransportIntervalSeconds = 10f, chemistryTelemetryIntervalSimSeconds = 19f,
            geodesicBiologySpawnDelaySeconds = 300f,
            enablePerformanceRecording = true, performanceWriteCsv = false, performanceLogSummaryToConsole = true,
            performanceSummaryIntervalSeconds = 12.5f, performanceAppendTimestampToCsvFileName = false
        };
    }

    private static void AssertNormalSettingsEqual(SimulationStartupConfig expected, SimulationStartupConfig actual)
    {
            Assert.That(actual.planetSeed, Is.EqualTo(expected.planetSeed)); Assert.That(actual.useRandomSeed, Is.EqualTo(expected.useRandomSeed));
            Assert.That(actual.gridType, Is.EqualTo(expected.gridType)); Assert.That(actual.cubeSphereResolution, Is.EqualTo(expected.cubeSphereResolution));
            Assert.That(actual.axisTiltDegrees, Is.EqualTo(expected.axisTiltDegrees)); Assert.That(actual.dayLengthSeconds, Is.EqualTo(expected.dayLengthSeconds));
            Assert.That(actual.yearLengthInDays, Is.EqualTo(expected.yearLengthInDays)); Assert.That(actual.insolationTempGain, Is.EqualTo(expected.insolationTempGain));
            Assert.That(actual.initialCO2, Is.EqualTo(expected.initialCO2)); Assert.That(actual.initialO2, Is.EqualTo(expected.initialO2)); Assert.That(actual.initialCH4, Is.EqualTo(expected.initialCH4));
            Assert.That(actual.initialAtmospherePressureBar, Is.EqualTo(expected.initialAtmospherePressureBar));
            Assert.That(actual.atmosphericCO2Fraction, Is.EqualTo(expected.atmosphericCO2Fraction)); Assert.That(actual.atmosphericO2Fraction, Is.EqualTo(expected.atmosphericO2Fraction));
            Assert.That(actual.atmosphericCH4Fraction, Is.EqualTo(expected.atmosphericCH4Fraction)); Assert.That(actual.atmosphericH2Fraction, Is.EqualTo(expected.atmosphericH2Fraction)); Assert.That(actual.atmosphericH2SFraction, Is.EqualTo(expected.atmosphericH2SFraction));
            Assert.That(actual.atmosphericN2Bar, Is.EqualTo(expected.atmosphericN2Bar)); Assert.That(actual.atmosphericCO2Bar, Is.EqualTo(expected.atmosphericCO2Bar));
            Assert.That(actual.atmosphericO2Bar, Is.EqualTo(expected.atmosphericO2Bar)); Assert.That(actual.atmosphericCH4Bar, Is.EqualTo(expected.atmosphericCH4Bar));
            Assert.That(actual.atmosphericH2Bar, Is.EqualTo(expected.atmosphericH2Bar)); Assert.That(actual.atmosphericH2SBar, Is.EqualTo(expected.atmosphericH2SBar));
            Assert.That(actual.initialDissolvedFe2Plus, Is.EqualTo(expected.initialDissolvedFe2Plus)); Assert.That(actual.ventClustering, Is.EqualTo(expected.ventClustering));
            Assert.That(actual.ventH2PerTick, Is.EqualTo(expected.ventH2PerTick)); Assert.That(actual.ventH2SPerTick, Is.EqualTo(expected.ventH2SPerTick));
            Assert.That(actual.ventCO2PerTick, Is.EqualTo(expected.ventCO2PerTick)); Assert.That(actual.ventFe2PerTick, Is.EqualTo(expected.ventFe2PerTick)); Assert.That(actual.initialSpawnCount, Is.EqualTo(expected.initialSpawnCount));
            Assert.That(actual.geodesicVentH2PhysicalPerSecond, Is.EqualTo(expected.geodesicVentH2PhysicalPerSecond)); Assert.That(actual.geodesicVentH2SPhysicalPerSecond, Is.EqualTo(expected.geodesicVentH2SPhysicalPerSecond));
            Assert.That(actual.geodesicVentCO2PhysicalPerSecond, Is.EqualTo(expected.geodesicVentCO2PhysicalPerSecond)); Assert.That(actual.geodesicVentFe2PhysicalPerSecond, Is.EqualTo(expected.geodesicVentFe2PhysicalPerSecond));
    }

    private static void AssertAdvancedSettingsEqual(SimulationStartupConfig expected, SimulationStartupConfig actual)
    {
            Assert.That(actual.riverFlowThreshold, Is.EqualTo(expected.riverFlowThreshold));
            Assert.That(actual.majorRiverThreshold, Is.EqualTo(expected.majorRiverThreshold));
            Assert.That(actual.geodesicSubdivisionLevel, Is.EqualTo(expected.geodesicSubdivisionLevel)); Assert.That(actual.baseTempKelvin, Is.EqualTo(expected.baseTempKelvin));
            Assert.That(actual.terrestrialVentFraction, Is.EqualTo(expected.terrestrialVentFraction)); Assert.That(actual.allowDenseAtmosphere, Is.EqualTo(expected.allowDenseAtmosphere));
            Assert.That(actual.atmosphereInventoryPerBar, Is.EqualTo(expected.atmosphereInventoryPerBar)); Assert.That(actual.airSeaExchangeHalfLifeSeconds, Is.EqualTo(expected.airSeaExchangeHalfLifeSeconds));
            Assert.That(actual.approximateThermalIntervalSeconds, Is.EqualTo(expected.approximateThermalIntervalSeconds)); Assert.That(actual.geodesicResourceTransportIntervalSeconds, Is.EqualTo(expected.geodesicResourceTransportIntervalSeconds));
            Assert.That(actual.chemistryTelemetryIntervalSimSeconds, Is.EqualTo(expected.chemistryTelemetryIntervalSimSeconds));
            Assert.That(actual.geodesicBiologySpawnDelaySeconds, Is.EqualTo(expected.geodesicBiologySpawnDelaySeconds));
            Assert.That(actual.enablePerformanceRecording, Is.EqualTo(expected.enablePerformanceRecording));
            Assert.That(actual.performanceWriteCsv, Is.EqualTo(expected.performanceWriteCsv));
            Assert.That(actual.performanceLogSummaryToConsole, Is.EqualTo(expected.performanceLogSummaryToConsole));
            Assert.That(actual.performanceSummaryIntervalSeconds, Is.EqualTo(expected.performanceSummaryIntervalSeconds));
            Assert.That(actual.performanceAppendTimestampToCsvFileName, Is.EqualTo(expected.performanceAppendTimestampToCsvFileName));
    }
}
