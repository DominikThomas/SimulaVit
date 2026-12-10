using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine.TestTools;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class SimulationPerformanceRecorderTests
{
    [TestCase(null, "Rendered")]
    [TestCase("Rendered", "Rendered")]
    [TestCase("Headless", "Headless")]
    public void BenchmarkEnvironmentRequiresExplicitHeadlessSelection(string input, string expected)
    {
        Assert.That(GeodesicBenchmarkEnvironment.ParseSelection(input), Is.EqualTo(expected));
        Assert.Throws<System.ArgumentException>(() => GeodesicBenchmarkEnvironment.ParseSelection("hedless"));
    }

    [TestCase(false, false, GraphicsDeviceType.Direct3D11, true, true)]
    [TestCase(false, false, GraphicsDeviceType.Vulkan, true, true)]
    [TestCase(true, false, GraphicsDeviceType.Direct3D11, true, false)]
    [TestCase(false, true, GraphicsDeviceType.Direct3D11, true, false)]
    [TestCase(false, false, GraphicsDeviceType.Null, true, false)]
    [TestCase(false, false, GraphicsDeviceType.Direct3D11, false, false)]
    public void RenderedProfilingEditorRequiresInteractiveRenderingCapabilities(bool headless, bool batchMode,
        GraphicsDeviceType graphicsDevice, bool supportsInstancing, bool expected)
    {
        Assert.That(GeodesicBenchmarkEnvironment.SupportsRenderedProfiling(headless, true, batchMode,
            RuntimePlatform.WindowsEditor, graphicsDevice, supportsInstancing), Is.EqualTo(expected));
    }

    [TestCase(RuntimePlatform.WindowsPlayer, GraphicsDeviceType.Direct3D11, true)]
    [TestCase(RuntimePlatform.WindowsPlayer, GraphicsDeviceType.Null, false)]
    [TestCase(RuntimePlatform.LinuxPlayer, GraphicsDeviceType.Vulkan, false)]
    public void RenderedProfilingStandaloneRequiresGraphicalWindowsPlayer(RuntimePlatform platform,
        GraphicsDeviceType graphicsDevice, bool expected)
    {
        Assert.That(GeodesicBenchmarkEnvironment.SupportsRenderedProfiling(false, false, false,
            platform, graphicsDevice, true), Is.EqualTo(expected));
    }

    [Test]
    public void NewPipelineAndBiologyUseProductionDefaults()
    {
        var fixture = new GameObject("Benchmark defaults test");
        fixture.SetActive(false);
        try
        {
            var pipeline = fixture.AddComponent<ReplicatorSimulationPipeline>();
            Assert.That(pipeline.UseBenchmarkFixedStep, Is.False);
            Assert.That(pipeline.MaximumSimulationStepDeltaSeconds, Is.EqualTo(ReplicatorSimulationPipeline.BenchmarkStepSeconds));
            Assert.That(PassiveMovementOptions.Default.Mode, Is.EqualTo(PassiveMovementExecutionMode.BurstParallel));
            Assert.That(GeodesicBiologyRuntime.DefaultPassiveRadialPoseMode, Is.EqualTo(PassiveRadialPoseExecutionMode.OptimizedManaged));
            Assert.That(GeodesicBiologyRuntime.DefaultLifecycleThermalSampling, Is.EqualTo(LifecycleThermalSamplingMode.Optimized));
            Assert.That(GeodesicBiologyRuntime.DefaultLifecycleThermalExecution, Is.EqualTo(LifecycleThermalExecutionMode.OptimizedManaged));
        }
        finally { Object.DestroyImmediate(fixture); }
    }

    [Test]
    public void HeadlessWindowsRequireFixedStepsAndContinuingEnvironmentPublications()
    {
        const string header = "frames,steps_executed,real_seconds,simulated_seconds,end_simulated_seconds,benchmark_environment,benchmark_timestep_policy,end_transport_ticks,end_thermal_integrated_seconds";
        var columns = header.Split(',').Select((column, index) => (column, index)).ToDictionary(pair => pair.column, pair => pair.index);
        GeodesicBenchmarkMeasurements.Row Row(string values, int number) => new(columns, values.Split(','), number);
        var first = Row("30,300,1,10,40,Headless,FixedStep1Over30,8,40", 1);
        var valid = Row("30,300,1,10,50,Headless,FixedStep1Over30,10,50", 2);
        var stalled = Row("30,300,1,10,50,Headless,FixedStep1Over30,8,40", 2);
        Assert.DoesNotThrow(() => GeodesicBenchmarkMeasurements.CheckHeadlessWindows(new[] { first, valid }, 30, 10));
        Assert.Throws<System.IO.InvalidDataException>(() => GeodesicBenchmarkMeasurements.CheckHeadlessWindows(new[] { first, stalled }, 30, 10));
        Assert.Throws<System.IO.InvalidDataException>(() => GeodesicBenchmarkMeasurements.CheckHeadlessWindows(new[] { first, valid }, 30, 9));
    }

    [Test]
    public void RenderedLifecycleWindowsRequireAdaptiveWorkAndContinuingEnvironmentPublications()
    {
        const string header = "frames,steps_executed,real_seconds,simulated_seconds,end_simulated_seconds,benchmark_environment,benchmark_timestep_policy," +
            "end_transport_ticks,end_thermal_integrated_seconds,benchmark_context,benchmark_recording_level";
        var columns = header.Split(',').Select((column, index) => (column, index)).ToDictionary(pair => pair.column, pair => pair.index);
        GeodesicBenchmarkMeasurements.Row Row(string values, int number) => new(columns, values.Split(','), number);
        var first = Row("50,50,5,1.3,40,Rendered,RenderedFrameCapped,8,40,Editor PlayMode,Basic", 1);
        var second = Row("63,63,5,1.5,41.5,Rendered,RenderedFrameCapped,8,40,Editor PlayMode,Basic", 2);
        var last = Row("77,77,5,1.9,43.4,Rendered,RenderedFrameCapped,9,42,Editor PlayMode,Basic", 3);
        var valid = new[] { first, second, last };
        Assert.DoesNotThrow(() => GeodesicBenchmarkMeasurements.CheckRenderedLifecycleWindows(valid));
        Assert.DoesNotThrow(() => GeodesicBenchmarkMeasurements.CheckRecordingContext(valid,
            GeodesicBenchmarkEnvironment.Rendered, GeodesicBenchmarkEnvironment.Adaptive, "Editor PlayMode", "Basic"));
        Assert.Throws<System.IO.InvalidDataException>(() => GeodesicBenchmarkMeasurements.CheckRecordingContext(valid,
            GeodesicBenchmarkEnvironment.Rendered, GeodesicBenchmarkEnvironment.Adaptive, "Windows test Player", "Basic"));
        Assert.Throws<System.IO.InvalidDataException>(() => GeodesicBenchmarkMeasurements.CheckRecordingContext(valid,
            GeodesicBenchmarkEnvironment.Rendered, GeodesicBenchmarkEnvironment.Adaptive, "Editor PlayMode", "Detailed"));
        var stalled = Row("77,77,5,1.9,43.4,Rendered,RenderedFrameCapped,8,40,Editor PlayMode,Basic", 3);
        var fixedStep = Row("77,77,5,2.5667,44.0667,Headless,FixedStep1Over30,9,42,Editor PlayMode,Basic", 3);
        Assert.Throws<System.IO.InvalidDataException>(() => GeodesicBenchmarkMeasurements.CheckRenderedLifecycleWindows(new[] { first, second, stalled }));
        Assert.Throws<System.IO.InvalidDataException>(() => GeodesicBenchmarkMeasurements.CheckRenderedLifecycleWindows(new[] { first, second, fixedStep }));
    }

    [Test]
    public void P2BenchmarkCapturesPinBothBackendsAndNativeControls()
    {
        const PassiveMovementExecutionMode reference = PassiveMovementExecutionMode.ReferenceManaged;
        const PassiveMovementExecutionMode parallel = PassiveMovementExecutionMode.BurstParallel;
        const PassiveMovementExecutionMode sequential = PassiveMovementExecutionMode.BurstSequential;
        var firstPair = GeodesicPerformanceBenchmarkTests.CaptureOrder(false, 1);
        Assert.That(firstPair, Is.EqualTo(new[] { reference, parallel }));
        Assert.That(GeodesicPerformanceBenchmarkTests.CaptureOrder(false, 2), Is.EqualTo(new[] { parallel, reference }));
        Assert.That(GeodesicPerformanceBenchmarkTests.CaptureOrder(true, 1), Is.EqualTo(new[] { reference, parallel, sequential }));

        var variants = GeodesicPerformanceBenchmarkTests.CaptureVariants(GeodesicBenchmarkAxis.PassiveHorizontal,
            detailed: false, includeSequential: true, repetition: 1).ToArray();
        Assert.That(variants.Select(experiments => experiments.PassiveMovement.Mode), Is.EqualTo(new[] { reference, parallel, sequential }));
        foreach (var experiments in variants)
        {
            Assert.That(experiments.PassiveMovement.BatchSize, Is.EqualTo(64));
            Assert.That(experiments.PassiveMovement.MinimumNativeCount, Is.Zero);
            Assert.That(experiments.ThermalMode, Is.EqualTo(LifecycleThermalSamplingMode.Optimized));
            Assert.That(experiments.ThermalExecutionMode, Is.EqualTo(LifecycleThermalExecutionMode.OptimizedManaged));
            Assert.That(experiments.PassiveRadialPose, Is.EqualTo(PassiveRadialPoseExecutionMode.ReferenceManaged));
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void P2bBenchmarkPairsChangeOnlyRadialPose(bool detailed)
    {
        var firstPair = GeodesicPerformanceBenchmarkTests.CaptureVariants(GeodesicBenchmarkAxis.PassiveRadialPose,
            detailed, includeSequential: true, repetition: 1).ToArray();
        var secondPair = GeodesicPerformanceBenchmarkTests.CaptureVariants(GeodesicBenchmarkAxis.PassiveRadialPose,
            detailed, includeSequential: true, repetition: 2).ToArray();
        Assert.That(firstPair.Select(settings => settings.PassiveRadialPose), Is.EqualTo(new[]
        {
            PassiveRadialPoseExecutionMode.ReferenceManaged, PassiveRadialPoseExecutionMode.OptimizedManaged
        }));
        Assert.That(secondPair, Is.EqualTo(firstPair.Reverse()));
        foreach (var capture in firstPair)
        {
            Assert.That(capture.PassiveMovement.Mode, Is.EqualTo(PassiveMovementExecutionMode.BurstParallel));
            Assert.That(capture.PassiveMovement.BatchSize, Is.EqualTo(64));
            Assert.That(capture.PassiveMovement.MinimumNativeCount, Is.Zero);
            Assert.That(capture.ThermalMode, Is.EqualTo(LifecycleThermalSamplingMode.Optimized));
            Assert.That(capture.ThermalExecutionMode, Is.EqualTo(LifecycleThermalExecutionMode.OptimizedManaged));
            Assert.That(capture.detailedGeodesicProfiling, Is.EqualTo(detailed));
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void VisualPreparationPairChangesOnlyThePreparationMode(bool optimizedFirst)
    {
        var variants = GeodesicPerformanceBenchmarkTests.CaptureVariants(GeodesicBenchmarkAxis.VisualPreparation,
            detailed: true, includeSequential: true, repetition: 1, optimizedFirst: optimizedFirst).ToArray();
        var expectedOrder = new[]
        {
            VisualPreparationExecutionMode.ReferenceManaged, VisualPreparationExecutionMode.OptimizedManaged
        };
        if (optimizedFirst) System.Array.Reverse(expectedOrder);
        Assert.That(variants.Select(capture => capture.VisualPreparation), Is.EqualTo(expectedOrder));
        foreach (var capture in variants)
        {
            Assert.That(capture.detailedGeodesicProfiling, Is.False);
            Assert.That(capture.PassiveMovement.Mode, Is.EqualTo(PassiveMovementExecutionMode.BurstParallel));
            Assert.That(capture.PassiveMovement.BatchSize, Is.EqualTo(64));
            Assert.That(capture.PassiveMovement.MinimumNativeCount, Is.Zero);
            Assert.That(capture.PassiveRadialPose, Is.EqualTo(PassiveRadialPoseExecutionMode.OptimizedManaged));
            Assert.That(capture.ActiveMovement, Is.EqualTo(ActiveMovementExecutionMode.ReferenceManaged));
            Assert.That(capture.ThermalMode, Is.EqualTo(LifecycleThermalSamplingMode.Optimized));
            Assert.That(capture.ThermalExecutionMode, Is.EqualTo(LifecycleThermalExecutionMode.OptimizedManaged));
        }
    }

    [Test]
    public void VisualPreparationStartsOptimizedAndRejectsAnInvalidRuntimeMode()
    {
        var renderer = new ReplicatorRenderSystem();
        Assert.That(renderer.PreparationMode, Is.EqualTo(VisualPreparationExecutionMode.OptimizedManaged));
        renderer.PreparationMode = (VisualPreparationExecutionMode)99;
        Assert.That(renderer.PreparationMode, Is.EqualTo(VisualPreparationExecutionMode.ReferenceManaged));
    }

    [Test]
    public void OtherBenchmarkAxesPinReferenceVisualPreparation()
    {
        foreach (var axis in System.Enum.GetValues(typeof(GeodesicBenchmarkAxis)).Cast<GeodesicBenchmarkAxis>()
            .Where(axis => axis != GeodesicBenchmarkAxis.VisualPreparation && axis != GeodesicBenchmarkAxis.VisibilityProfile
                && axis != GeodesicBenchmarkAxis.HudFeasibility && axis != GeodesicBenchmarkAxis.SuspendedMixing
                && axis != GeodesicBenchmarkAxis.ProductionBaseline))
        {
            var variants = GeodesicPerformanceBenchmarkTests.CaptureVariants(axis, detailed: false, includeSequential: true, repetition: 1);
            Assert.That(variants.Select(v => v.VisualPreparation), Is.All.EqualTo(VisualPreparationExecutionMode.ReferenceManaged), axis.ToString());
        }
    }

    [TestCase((int)GeodesicBenchmarkAxis.VisibilityProfile, 1)]
    [TestCase((int)GeodesicBenchmarkAxis.HudFeasibility, 1)]
    [TestCase((int)GeodesicBenchmarkAxis.SuspendedMixing, 2)]
    [TestCase((int)GeodesicBenchmarkAxis.ProductionBaseline, 1)]
    public void ProductionStackBenchmarksPinBasicExecution(int axis, int count)
    {
        var variants = GeodesicPerformanceBenchmarkTests.CaptureVariants((GeodesicBenchmarkAxis)axis,
            detailed: true, includeSequential: true, repetition: 1).ToArray();
        Assert.That(variants, Has.Length.EqualTo(count));
        foreach (var variant in variants)
        {
            Assert.That(variant.VisualPreparation, Is.EqualTo(VisualPreparationExecutionMode.OptimizedManaged));
            Assert.That(variant.PassiveMovement.Mode, Is.EqualTo(PassiveMovementExecutionMode.BurstParallel));
            Assert.That(variant.PassiveMovement.BatchSize, Is.EqualTo(64));
            Assert.That(variant.PassiveMovement.MinimumNativeCount, Is.Zero);
            Assert.That(variant.PassiveRadialPose, Is.EqualTo(PassiveRadialPoseExecutionMode.OptimizedManaged));
            Assert.That(variant.ActiveMovement, Is.EqualTo(ActiveMovementExecutionMode.ReferenceManaged));
            Assert.That(variant.ThermalMode, Is.EqualTo(LifecycleThermalSamplingMode.Optimized));
            Assert.That(variant.ThermalExecutionMode, Is.EqualTo(LifecycleThermalExecutionMode.OptimizedManaged));
            Assert.That(variant.detailedGeodesicProfiling, Is.False);
        }
    }

    [Test]
    public void VisualPreparationCaptureRejectsOptimizedModeWithoutOptimizedWork()
    {
        const string prefix = "visual_preparation_";
        string[] fields = new[] { "frames", "steps_executed", "real_seconds", "simulated_seconds", "end_simulated_seconds" }
            .Concat(new[] { "execution_mode", "actual_mode", "organisms", "optimized_passives", "reference_organisms",
                "passive_fallbacks", "records", "draw_calls", "growth_updates", "dividing" }.Select(field => prefix + field)).ToArray();
        var columns = fields.Select((column, index) => (column, index)).ToDictionary(pair => pair.column, pair => pair.index);
        GeodesicBenchmarkMeasurements.Row Row(string values) =>
            new(columns, ("1,1,1,0.03,50," + values).Split(','), 1);
        var reference = Row("ReferenceManaged,ReferenceManaged,3,0,3,0,4,1,2,1");
        var optimized = Row("OptimizedManaged,OptimizedManaged,3,1,2,1,4,1,2,1");
        var bypassed = Row("OptimizedManaged,ReferenceManaged,3,0,3,2,4,1,2,1");
        Assert.DoesNotThrow(() => GeodesicBenchmarkMeasurements.ValidatePreparationCounters(reference, VisualPreparationExecutionMode.ReferenceManaged));
        Assert.DoesNotThrow(() => GeodesicBenchmarkMeasurements.ValidatePreparationCounters(optimized, VisualPreparationExecutionMode.OptimizedManaged));
        Assert.Throws<System.IO.InvalidDataException>(() =>
            GeodesicBenchmarkMeasurements.ValidatePreparationCounters(bypassed, VisualPreparationExecutionMode.OptimizedManaged));
    }

    [Test]
    public void VisualProfilePairsBasicAndDetailedOnTheProductionStack()
    {
        var variants = GeodesicPerformanceBenchmarkTests.CaptureVariants(GeodesicBenchmarkAxis.VisualProfile,
            detailed: false, includeSequential: true, repetition: 1).ToArray();
        Assert.That(variants.Select(capture => capture.detailedGeodesicProfiling), Is.EqualTo(new[] { false, true }));
        foreach (var capture in variants)
        {
            Assert.That(capture.PassiveMovement.Mode, Is.EqualTo(PassiveMovementExecutionMode.BurstParallel));
            Assert.That(capture.PassiveMovement.BatchSize, Is.EqualTo(64));
            Assert.That(capture.PassiveMovement.MinimumNativeCount, Is.Zero);
            Assert.That(capture.PassiveRadialPose, Is.EqualTo(PassiveRadialPoseExecutionMode.OptimizedManaged));
            Assert.That(capture.ActiveMovement, Is.EqualTo(ActiveMovementExecutionMode.ReferenceManaged));
            Assert.That(capture.ThermalMode, Is.EqualTo(LifecycleThermalSamplingMode.Optimized));
            Assert.That(capture.ThermalExecutionMode, Is.EqualTo(LifecycleThermalExecutionMode.OptimizedManaged));
        }
    }

    [Test]
    public void VisualProfileValidatesPartialBatchTrafficAndRecordingLevel()
    {
        const string header = "frames,steps_executed,real_seconds,simulated_seconds,end_simulated_seconds,replicator_flush_avg_ms," +
            "replicator_flush_samples,replicator_set_color_arrays_samples,replicator_draw_api_samples,replicator_organisms," +
            "replicator_records,replicator_draw_calls,replicator_growth_updates,replicator_dividing,replicator_color_array_calls," +
            "replicator_color_array_bytes,replicator_active_matrix_bytes,frame_timing_gpu_samples";
        var columns = header.Split(',').Select((column, index) => (column, index)).ToDictionary(pair => pair.column, pair => pair.index);
        GeodesicBenchmarkMeasurements.Row Row(string values) => new(columns, ("1,1,1,0.03,50," + values).Split(','), 1);
        var basic = Row("n/a,n/a,n/a,n/a,n/a,n/a,n/a,n/a,n/a,n/a,n/a,n/a,n/a");
        var detailed = Row("0.3,1,1,1,3,4,1,2,1,3,49104,256,0");
        var badTraffic = Row("0.3,1,1,1,3,4,1,2,1,3,192,256,0");
        Assert.DoesNotThrow(() => GeodesicBenchmarkMeasurements.ValidateRenderCounters(basic, detailed: false));
        Assert.DoesNotThrow(() => GeodesicBenchmarkMeasurements.ValidateRenderCounters(detailed, detailed: true));
        Assert.Throws<System.IO.InvalidDataException>(() => GeodesicBenchmarkMeasurements.ValidateRenderCounters(detailed, detailed: false));
        Assert.Throws<System.IO.InvalidDataException>(() => GeodesicBenchmarkMeasurements.ValidateRenderCounters(badTraffic, detailed: true));
    }

    [Test]
    public void VisualProfileDiscardsImpossibleGpuTimestamps()
    {
        Assert.That(SimulationPerformanceAnalyzer.IsValidGpuFrameTime(17.2, 1), Is.True);
        Assert.That(SimulationPerformanceAnalyzer.IsValidGpuFrameTime(0, 1), Is.False);
        Assert.That(SimulationPerformanceAnalyzer.IsValidGpuFrameTime(double.NaN, 1), Is.False);
        Assert.That(SimulationPerformanceAnalyzer.IsValidGpuFrameTime(double.PositiveInfinity, 1), Is.False);
        Assert.That(SimulationPerformanceAnalyzer.IsValidGpuFrameTime(1001, 1), Is.False);
    }

    [Test]
    public void P3aBenchmarkPairsChangeOnlyActiveExecution()
    {
        foreach (bool detailed in new[] { false, true })
        {
            var pair = GeodesicPerformanceBenchmarkTests.CaptureVariants(GeodesicBenchmarkAxis.ActiveMovement,
                detailed, includeSequential: true, repetition: 1).ToArray();
            Assert.That(pair.Select(capture => capture.ActiveMovement), Is.EqualTo(new[]
            {
                ActiveMovementExecutionMode.ReferenceManaged, ActiveMovementExecutionMode.OptimizedManaged
            }));
            foreach (var capture in pair)
            {
                Assert.That(capture.PassiveMovement.Mode, Is.EqualTo(PassiveMovementExecutionMode.BurstParallel));
                Assert.That(capture.PassiveMovement.BatchSize, Is.EqualTo(64));
                Assert.That(capture.PassiveMovement.MinimumNativeCount, Is.Zero);
                Assert.That(capture.PassiveRadialPose, Is.EqualTo(PassiveRadialPoseExecutionMode.OptimizedManaged));
                Assert.That(capture.ThermalMode, Is.EqualTo(LifecycleThermalSamplingMode.Optimized));
                Assert.That(capture.ThermalExecutionMode, Is.EqualTo(LifecycleThermalExecutionMode.OptimizedManaged));
                Assert.That(capture.detailedGeodesicProfiling, Is.EqualTo(detailed));
            }
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void P3bProfilePinsOneProductionStackCapture(bool detailed)
    {
        var capture = GeodesicPerformanceBenchmarkTests.CaptureVariants(GeodesicBenchmarkAxis.LifecycleProfile,
            detailed, includeSequential: true, repetition: 1).Single();
        Assert.That(capture.PassiveMovement.Mode, Is.EqualTo(PassiveMovementExecutionMode.BurstParallel));
        Assert.That(capture.PassiveMovement.BatchSize, Is.EqualTo(64));
        Assert.That(capture.PassiveMovement.MinimumNativeCount, Is.Zero);
        Assert.That(capture.PassiveRadialPose, Is.EqualTo(PassiveRadialPoseExecutionMode.OptimizedManaged));
        Assert.That(capture.ActiveMovement, Is.EqualTo(ActiveMovementExecutionMode.ReferenceManaged));
        Assert.That(capture.ThermalMode, Is.EqualTo(LifecycleThermalSamplingMode.Optimized));
        Assert.That(capture.ThermalExecutionMode, Is.EqualTo(LifecycleThermalExecutionMode.OptimizedManaged));
        Assert.That(capture.detailedGeodesicProfiling, Is.EqualTo(detailed));
    }

    [TestCase("active_reference_slots")]
    [TestCase("lifecycle_births")]
    [TestCase("lifecycle_thermal_evaluated")]
    [TestCase("predation_searches")]
    [TestCase("lifecycle_thermal_captured_prey_bypassed")]
    public void MixedLifecycleProfileRejectsMissingWork(string field)
    {
        var metrics = new Dictionary<string, double?>
        {
            ["lifecycle_loop_ms_per_step"] = 13, ["reactions_ms_per_step"] = 3, ["chemistry_ticks"] = 1,
            ["lifecycle_thermal_evaluated"] = 4949999, ["passive_horizontal_burst_parallel_batches"] = 50,
            ["GeodesicBiology.Lifecycle.TemperatureAndVents_samples"] = 77343,
            ["GeodesicBiology.Lifecycle.ThermalExposureAndEligibility_samples"] = 77343,
            ["lifecycle_births"] = 12, ["lifecycle_deaths"] = 12, ["active_reference_slots"] = 1000,
            ["active_integration_steps"] = 1000, ["active_locomotion_share"] = 0.25, ["passive_avg"] = 25000,
            ["predation_avg"] = 1, ["predation_searches"] = 3, ["predation_captures"] = 1,
            ["lifecycle_thermal_captured_prey_bypassed"] = 1
        };
        Assert.DoesNotThrow(() => GeodesicBenchmarkMeasurements.CheckLifecycleProfileWork(metrics, mixed: true));
        metrics[field] = 0;
        Assert.Throws<System.IO.InvalidDataException>(() =>
            GeodesicBenchmarkMeasurements.CheckLifecycleProfileWork(metrics, mixed: true));
    }

    [Test]
    public void StartupCapturesWithoutTimestampsUseSeparateFiles()
    {
        var go = new GameObject("Startup performance capture test");
        go.SetActive(false);
        var analyzer = go.AddComponent<SimulationPerformanceAnalyzer>();
        string prefix = "performance_startup_test_" + System.Guid.NewGuid().ToString("N");
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        typeof(SimulationPerformanceAnalyzer).GetField("csvFileNamePrefix", flags).SetValue(analyzer, prefix);
        analyzer.enabled = false;
        go.SetActive(true);
        string first = null, second = null, headless = null, rendered = null;
        try
        {
            analyzer.BeginCapture(true, false, 5f, false);
            first = analyzer.CsvOutputPath;
            Assert.That(System.IO.Path.GetFileName(first), Is.EqualTo(prefix + ".csv"));
            string header = System.IO.File.ReadAllText(first);
            Assert.That(header, Does.Contain("end_simulated_seconds"));
            Assert.That(header, Does.Contain("methanotrophy_avg"));
            Assert.That(header, Does.Contain("detailed_slot_stride"));
            Assert.That(header, Does.Contain("GeodesicBiology.Lifecycle.TemperatureAndVents_estimated_avg_ms"));
            Assert.That(header, Does.Contain("lifecycle_thermal_sampling_mode,lifecycle_thermal_lookup_setup_ms"));
            Assert.That(header, Does.Contain("lifecycle_thermal_influence_evaluations_sampled"));
            Assert.That(header, Does.Contain("lifecycle_thermal_execution_mode,lifecycle_thermal_evaluated,lifecycle_thermal_captured_prey_bypassed"));
            Assert.That(header, Does.Contain("passive_movement_execution_mode,passive_movement_parallel_batch_size,passive_movement_minimum_native_count"));
            Assert.That(analyzer.DetailedGeodesicProfilingActive, Is.False);

            analyzer.BeginCapture(true, false, 5f, false, detailedGeodesicProfiling: true);
            second = analyzer.CsvOutputPath;
            Assert.That(System.IO.Path.GetFileName(second), Is.EqualTo(prefix + "_2.csv"));
            Assert.That(System.IO.File.ReadAllText(second), Is.EqualTo(header));
            Assert.That(System.IO.File.ReadAllText(first), Is.EqualTo(header));
            Assert.That(analyzer.DetailedGeodesicProfilingActive, Is.True);

            analyzer.BeginCapture(true, false, 5f, false, framesPerWindow: 30,
                environment: GeodesicBenchmarkEnvironment.Headless, timestepPolicy: GeodesicBenchmarkEnvironment.Fixed);
            headless = analyzer.CsvOutputPath;
            Assert.That(System.IO.File.ReadAllText(headless), Does.Contain("benchmark_environment,benchmark_timestep_policy,end_transport_ticks,end_thermal_integrated_seconds"));
            string headlessHeader = System.IO.File.ReadAllText(headless);
            Assert.That(headlessHeader.TrimEnd(), Does.EndWith(",benchmark_context,benchmark_recording_level"));
            Assert.That(header, Does.Not.Contain("benchmark_environment"));

            analyzer.BeginCapture(true, false, 5f, false, environment: GeodesicBenchmarkEnvironment.Rendered,
                timestepPolicy: GeodesicBenchmarkEnvironment.Adaptive, includeBenchmarkWork: true);
            rendered = analyzer.CsvOutputPath;
            Assert.That(analyzer.BenchmarkWorkCountersActive, Is.True);
            Assert.That(analyzer.RenderBatchProfilingActive, Is.False);
            Assert.That(System.IO.File.ReadAllText(rendered), Is.EqualTo(headlessHeader));

            analyzer.BeginCapture(false, false, 5f, false);
            Assert.That(analyzer.CsvOutputPath, Is.Null);
            Assert.That(analyzer.BenchmarkWorkCountersActive, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(go);
            if (!string.IsNullOrEmpty(first)) System.IO.File.Delete(first);
            if (!string.IsNullOrEmpty(second)) System.IO.File.Delete(second);
            if (!string.IsNullOrEmpty(headless)) System.IO.File.Delete(headless);
            if (!string.IsNullOrEmpty(rendered)) System.IO.File.Delete(rendered);
        }
    }

    [UnityTest]
    public IEnumerator BasicCsvFinalWindowMatchesHeaderAndConfig() =>
        CsvFinalWindowMatchesHeaderAndConfig(false, null, "OptimizedManaged");

    [UnityTest]
    public IEnumerator DetailedCsvFinalWindowMatchesHeaderAndConfig() =>
        CsvFinalWindowMatchesHeaderAndConfig(true, PassiveRadialPoseExecutionMode.OptimizedManaged, "OptimizedManaged");

    [UnityTest]
    public IEnumerator ExplicitReferenceRadialPoseAppearsInCsvAndSnapshot() =>
        CsvFinalWindowMatchesHeaderAndConfig(false, PassiveRadialPoseExecutionMode.ReferenceManaged, "ReferenceManaged");

    private static IEnumerator CsvFinalWindowMatchesHeaderAndConfig(bool detailed, PassiveRadialPoseExecutionMode? selectedRadialPose,
        string expectedRadialPose)
    {
        var go = new GameObject("Performance CSV test");
        go.SetActive(false);
        var populationFixture = new GameObject("Performance population test");
        populationFixture.SetActive(false);
        string path = null, snapshotPath = null;
        var previousCulture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            var analyzer = go.AddComponent<SimulationPerformanceAnalyzer>();
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var manager = populationFixture.AddComponent<ReplicatorManager>();
            typeof(ReplicatorManager).GetField("simulationTimeSeconds", flags).SetValue(manager, 123.5d);
            var runtime = new GeodesicBiologyRuntime();
            if (detailed) runtime.SetLifecycleThermalExecutionMode((LifecycleThermalExecutionMode)99);
            if (selectedRadialPose.HasValue) runtime.SetPassiveRadialPoseMode(selectedRadialPose.Value);
            runtime.SetPassiveMovementOptions(new PassiveMovementOptions
            {
                Mode = PassiveMovementExecutionMode.BurstParallel, BatchSize = 128, MinimumNativeCount = 42
            });
            typeof(ReplicatorManager).GetField("geodesicBiology", flags).SetValue(manager, runtime);
            manager.SetLifecycleThermalSamplingMode(LifecycleThermalSamplingMode.Optimized);
            var state = (ReplicatorPopulationState)typeof(ReplicatorManager).GetField("populationState", flags).GetValue(manager);
            var agents = (List<Replicator>)typeof(ReplicatorManager).GetField("agents", flags).GetValue(manager);
            var metabolisms = new[]
            {
                (MetabolismType.Hydrogenotrophy, "hydrogenotrophy_avg"),
                (MetabolismType.SulfurChemosynthesis, "sulfur_chemosynthesis_avg"),
                (MetabolismType.Fermentation, "fermentation_avg"),
                (MetabolismType.Photosynthesis, "photosynthesis_avg"),
                (MetabolismType.Saprotrophy, "saprotrophy_avg"),
                (MetabolismType.Methanogenesis, "methanogenesis_avg"),
                (MetabolismType.Methanotrophy, "methanotrophy_avg"),
                (MetabolismType.Predation, "predation_avg")
            };
            for (int i = 0; i < metabolisms.Length; i++)
            {
                for (int j = 0; j <= i; j++)
                {
                    var agent = new Replicator(Vector3.up, Quaternion.identity, 100f, Color.white, default, 0f, metabolisms[i].Item1);
                    agents.Add(agent);
                    state.AddAgentFromReplicatorData(agent);
                }
            }
            manager.UpdateMetabolismCounts();
            typeof(SimulationPerformanceAnalyzer).GetField("replicatorManager", flags).SetValue(analyzer, manager);
            typeof(SimulationPerformanceAnalyzer).GetField("csvFileNamePrefix", flags).SetValue(analyzer,
                "performance_recorder_test_" + System.Guid.NewGuid().ToString("N"));
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
            analyzer.enabled = false;
            go.SetActive(true);
            analyzer.BeginCapture(true, false, 5f, false, detailed);
            path = analyzer.CsvOutputPath;
            var experiments = new SimulationStartupProfiles.ExperimentSettings(analyzer.DetailedGeodesicProfilingActive,
                manager.GeodesicLifecycleThermalMode, manager.GeodesicLifecycleThermalExecutionMode,
                manager.GeodesicPassiveMovementCapture?.Options, manager.GeodesicPassiveRadialPoseMode,
                visualPreparation: manager.VisualPreparationMode);
            snapshotPath = SimulationStartupController.StartupCaptureSnapshotPath(path);
            var configuration = new SimulationStartupConfig
            {
                gridType = PlanetGridType.GeodesicIcosphere, simulationSpeedMultiplier = 10f, startPaused = true
            };
            SimulationStartupController.WriteStartupCaptureSnapshot(path, configuration, 283, false, null, false, experiments);
            for (int i = 0; i < 3; i++) yield return null;
            // Inject a window delta, independently of whether Burst is available to this recorder fixture.
            var movement = new GeodesicBiologyRuntime.MovementWork
            {
                PassiveRadialFastPaths = detailed ? 40 : 0,
                PassiveRadialFullPaths = detailed ? 8 : 0,
                PassiveRadialRepairs = detailed ? 3 : 0,
                PassiveHorizontal = new GeodesicBiologyRuntime.PassiveHorizontalWork
                {
                    DueInputs = 45, ProcessedInputs = 45, ReferenceBatches = 1, ReferenceFallbackBatches = 1,
                    BurstParallelBatches = 1, Searches = 45
                }
            };
            typeof(GeodesicBiologyRuntime).GetField("movementPerformance", flags).SetValue(runtime, movement);
            typeof(ReplicatorManager).GetField("simulationStepCount", flags).SetValue(manager, 2);
            for (int i = 0; i < 3; i++) yield return null;
            analyzer.enabled = false;
            string[] lines = System.IO.File.ReadAllLines(path);
            Assert.That(lines.Length, Is.EqualTo(2), "Header and final partial-window row must both flush on disable.");
            string[] header = lines[0].Split(','), row = lines[1].Split(',');
            Assert.That(row.Length, Is.EqualTo(header.Length));
            Assert.That(double.Parse(row[3], System.Globalization.CultureInfo.InvariantCulture), Is.GreaterThan(0d));
            Assert.That(double.Parse(row[4], System.Globalization.CultureInfo.InvariantCulture), Is.GreaterThan(0d));
            double ReadColumn(string name)
            {
                int index = System.Array.IndexOf(header, name);
                Assert.That(index, Is.GreaterThanOrEqualTo(0), name);
                return double.Parse(row[index], System.Globalization.CultureInfo.InvariantCulture);
            }
            double population = 0d;
            for (int i = 0; i < metabolisms.Length; i++)
            {
                string column = metabolisms[i].Item2;
                double count = ReadColumn(column);
                Assert.That(count, Is.EqualTo(i + 1), column);
                Assert.That(analyzer.LatestSummary, Does.Contain($"{column}={i + 1} "));
                population += count;
            }
            Assert.That(ReadColumn("population_avg"), Is.EqualTo(population).And.EqualTo(manager.TotalPopulation));
            Assert.That(ReadColumn("end_simulated_seconds"), Is.EqualTo(123.5d));
            Assert.That(ReadColumn("simulated_seconds"), Is.Zero);
            Assert.That(ReadColumn("detailed_slot_stride"), Is.EqualTo(detailed ? GeodesicPerformanceMarkers.SlotSampleStride : 0));
            Assert.That(row[System.Array.IndexOf(header, "lifecycle_thermal_sampling_mode")], Is.EqualTo("Optimized"));
            string expectedMode = detailed ? "ReferenceManaged" : "OptimizedManaged";
            Assert.That(row[System.Array.IndexOf(header, "lifecycle_thermal_execution_mode")], Is.EqualTo(expectedMode));
            string json = System.IO.File.ReadAllText(snapshotPath);
            Assert.That(json, Does.Contain("\"visualPreparationExecutionMode\": \"OptimizedManaged\""));
            Assert.That(row[System.Array.IndexOf(header, "visual_preparation_execution_mode")], Is.EqualTo("OptimizedManaged"));
            Assert.That(json, Does.Contain("\"initialRequestedSimulationSpeedMultiplier\": 0"));
            Assert.That(json, Does.Match("\"simulationSpeedMultiplier\"\\s*:\\s*10(?:\\.0+)?\\s*[,}]"));
            Assert.That(json, Does.Contain($"\"lifecycleThermalExecutionMode\": \"{expectedMode}\""));
            Assert.That(row[System.Array.IndexOf(header, "passive_movement_execution_mode")], Is.EqualTo("BurstParallel"));
            Assert.That(json, Does.Contain("\"passiveMovementExecutionMode\": \"BurstParallel\""));
            Assert.That(json, Does.Contain("\"passiveMovementParallelBatchSize\": 128"));
            Assert.That(json, Does.Contain("\"passiveMovementMinimumNativeCount\": 42"));
            Assert.That(json, Does.Contain($"\"passiveRadialPoseExecutionMode\": \"{expectedRadialPose}\""));
            Assert.That(row[System.Array.IndexOf(header, "passive_radial_pose_execution_mode")], Is.EqualTo(expectedRadialPose));
            Assert.That(row[System.Array.IndexOf(header, "passive_radial_pose_updates")], Is.EqualTo(detailed ? "48" : "n/a"));
            Assert.That(row[System.Array.IndexOf(header, "passive_radial_pose_fast_paths")], Is.EqualTo(detailed ? "40" : "n/a"));
            Assert.That(row[System.Array.IndexOf(header, "passive_radial_pose_full_paths")], Is.EqualTo(detailed ? "8" : "n/a"));
            Assert.That(row[System.Array.IndexOf(header, "passive_radial_pose_repairs")], Is.EqualTo(detailed ? "3" : "n/a"));
            Assert.That(row[System.Array.IndexOf(header, "GeodesicBiology.PassiveMovement.RadialPose.Validation_estimated_avg_ms")],
                Is.EqualTo("n/a"));
            Assert.That(ReadColumn("passive_movement_parallel_batch_size"), Is.EqualTo(128));
            Assert.That(ReadColumn("passive_movement_minimum_native_count"), Is.EqualTo(42));
            Assert.That(ReadColumn("passive_horizontal_burst_parallel_batches"), Is.EqualTo(1));
            Assert.That(ReadColumn("passive_horizontal_reference_batches"), Is.EqualTo(1));
            Assert.That(ReadColumn("passive_horizontal_reference_fallback_batches"), Is.EqualTo(1));
            Assert.That(ReadColumn("passive_horizontal_due_inputs"), Is.EqualTo(45));
            Assert.That(ReadColumn("passive_horizontal_processed_inputs"), Is.EqualTo(45));
            Assert.That(row[System.Array.IndexOf(header, "passive_horizontal_searches")], Is.EqualTo(detailed ? "45" : "n/a"));
            Assert.That(row[System.Array.IndexOf(header, "GeodesicBiology.PassiveMovement.Integration_estimated_avg_ms")], Is.EqualTo("n/a"));
            foreach (string counter in new[] { "lifecycle_thermal_cache_hits_sampled", "lifecycle_thermal_evaluated", "lifecycle_thermal_captured_prey_bypassed" })
                Assert.That(row[System.Array.IndexOf(header, counter)], Is.EqualTo(detailed ? "0" : "n/a"));
            Assert.That(row[System.Array.IndexOf(header, "lifecycle_attribution_Optimal_sampled")], Is.EqualTo(detailed ? "0" : "n/a"));
            Assert.That(row[System.Array.IndexOf(header, "GeodesicBiology.Lifecycle.Attribution.EmptyBoundary_estimated_avg_ms")],
                Is.EqualTo("n/a"));
            Assert.That(analyzer.LatestSummary, Does.Contain("end_simulated_seconds=123.5 "));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previousCulture;
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(populationFixture);
            if (!string.IsNullOrEmpty(path) && System.IO.File.Exists(path)) System.IO.File.Delete(path);
            if (!string.IsNullOrEmpty(snapshotPath) && System.IO.File.Exists(snapshotPath)) System.IO.File.Delete(snapshotPath);
        }
    }

    [UnityTest]
    public IEnumerator AnalyzerContinuesCollectingAfterResettingCompletedFrames()
    {
        var go = new GameObject("Performance observer frame test");
        try
        {
            var analyzer = go.AddComponent<SimulationPerformanceAnalyzer>();
            for (int i = 0; i < 4; i++) yield return null;
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var totals = (double[])typeof(SimulationPerformanceAnalyzer).GetField("markerTotals", flags).GetValue(analyzer);
            int frames = (int)typeof(SimulationPerformanceAnalyzer).GetField("frames", flags).GetValue(analyzer);
            Assert.That(frames, Is.GreaterThan(0));
            Assert.That(totals[24], Is.GreaterThan(0d), "The analyzer's own marker must continue recording across per-frame resets.");
        }
        finally { Object.DestroyImmediate(go); }
    }

    [Test]
    public void EnablingAndDisablingAnalyzerPreservesRandomStateAndTimeSettings()
    {
        string randomState = JsonUtility.ToJson(Random.state);
        float timeScale = Time.timeScale, fixedDelta = Time.fixedDeltaTime, maximumDelta = Time.maximumDeltaTime;
        var go = new GameObject("Performance observer test");
        try
        {
            var analyzer = go.AddComponent<SimulationPerformanceAnalyzer>();
            analyzer.enabled = false;
            Assert.That(JsonUtility.ToJson(Random.state), Is.EqualTo(randomState));
            Assert.That(Time.timeScale, Is.EqualTo(timeScale));
            Assert.That(Time.fixedDeltaTime, Is.EqualTo(fixedDelta));
            Assert.That(Time.maximumDeltaTime, Is.EqualTo(maximumDelta));
        }
        finally { Object.DestroyImmediate(go); }
    }

    [TestCase(314.99, 5000, 0)]
    [TestCase(315, 4800, 90)]
    [TestCase(350, 4799, 0)]
    [TestCase(410, 4500, 0)]
    [TestCase(430, 7000, 90)]
    [TestCase(430, 7001, 0)]
    [TestCase(470.01, 5000, 0)]
    public void HudWarmupStreakRequiresTheActiveBandAtEveryFrame(double age, double flagellars, int expected)
    {
        Assert.That(GeodesicPerformanceBenchmarkTests.AdvanceHudWarmupStreak(89, age, flagellars), Is.EqualTo(expected));
    }

    [Test]
    public void HudRequestScheduleBalancesCadenceAndParityAcrossReversedBlocks()
    {
        const int movementAndReactionCycle = 15;
        string order = GeodesicPerformanceBenchmarkTests.HudRepeatabilityOrder.Replace(" ", "");
        Assert.That(order, Is.EqualTo("BAABABBA"));
        var parity = new int[2, 2];
        for (int block = 0; block < order.Length; block++)
        {
            var offsets = Enumerable.Range(0, GeodesicPerformanceBenchmarkTests.HudRequestsPerBlock)
                .Select(request => GeodesicPerformanceBenchmarkTests.HudRequestOffset(block, request)).ToArray();
            Assert.That(offsets, Is.All.InRange(8, 257));
            Assert.That(offsets.Select(offset => offset % movementAndReactionCycle).Distinct().Count(),
                Is.EqualTo(movementAndReactionCycle));
            parity[order[block] == 'A' ? 0 : 1, offsets[0] % 2]++;
        }
        Assert.That(parity.Cast<int>(), Is.All.EqualTo(2));
    }

    [Test]
    public void HudMeasurementKeepsGuiEventOrderAndCompletesOnlyAtMatchingRepaint()
    {
        var sample = new ReplicatorHudMeasurement(10, 4, 2, 1, 1);
        Assert.That(sample.TryRequest(11, 0), Is.True);
        Assert.That(sample.BeginEvent(11, EventType.Layout, true), Is.True);
        sample.RecordStateChange(TemperatureDisplayUnit.Kelvin);
        sample.RecordStatistics(System.Diagnostics.Stopwatch.GetTimestamp(), true, 12);
        sample.EndEvent(TemperatureDisplayUnit.Kelvin);
        Assert.That(sample.Requests[0].repaintAt, Is.Zero);
        Assert.That(sample.BeginEvent(11, EventType.MouseDown, true), Is.False);
        sample.EndEvent(TemperatureDisplayUnit.Kelvin);
        Assert.That(sample.BeginEvent(11, EventType.Repaint, true), Is.False);
        sample.RecordStatistics(System.Diagnostics.Stopwatch.GetTimestamp(), false, 12);
        sample.EndEvent(TemperatureDisplayUnit.Kelvin);
        Assert.That(sample.Requests[0].processedFrame, Is.EqualTo(11));
        Assert.That(sample.Requests[0].repaintFrame, Is.EqualTo(11));
        Assert.That(sample.Requests[0].repaintAt, Is.GreaterThanOrEqualTo(sample.Requests[0].changedAt));
        Assert.That(sample.Frames[1].candidateEvents, Is.EqualTo(3));
        Assert.That(sample.Frames[1].recounts, Is.EqualTo(1));
        Assert.That(sample.Frames[1].visits, Is.EqualTo(12));
        sample.RecordCompletedCollections(11, 1);
        sample.RecordCompletedCollections(9, 1);
        Assert.That(sample.Frames[1].managedCollections, Is.EqualTo(1));
        Assert.That(sample.Frames[0].managedCollections, Is.Zero);
        Assert.That(sample.Events[ReplicatorHudMeasurement.EventTypeCapacity + (int)EventType.Repaint].count, Is.EqualTo(1));
    }

    [Test]
    public void HudSidecarIdentifiesVisualModeAndPreservesSeparateHudEvents()
    {
        var export = new GeodesicPerformanceBenchmarkTests.HudExport
        {
            frames = new[]
            {
                new SimulationPerformanceAnalyzer.TraceFrame { mode = (int)VisualPreparationExecutionMode.OptimizedManaged },
                new SimulationPerformanceAnalyzer.TraceFrame { mode = (int)VisualPreparationExecutionMode.OptimizedManaged }
            },
            hud = new[]
            {
                new ReplicatorHudMeasurement.Frame { referenceEvents = 1 },
                new ReplicatorHudMeasurement.Frame { candidateEvents = 1 }
            }
        };
        string json = JsonUtility.ToJson(export);
        StringAssert.Contains("\"frameModeMeaning\":\"VisualPreparationExecutionMode\"", json);
        var saved = JsonUtility.FromJson<GeodesicPerformanceBenchmarkTests.HudExport>(json);
        Assert.That(saved.frames.Select(frame => frame.mode), Is.EqualTo(new[] { 1, 1 }));
        Assert.That(saved.hud.Select(frame => frame.referenceEvents), Is.EqualTo(new[] { 1, 0 }));
        Assert.That(saved.hud.Select(frame => frame.candidateEvents), Is.EqualTo(new[] { 0, 1 }));
    }

    [Test]
    public void TailTraceRejectsMisalignedFramesAndStopsAtCapacity()
    {
        var trace = new SimulationPerformanceAnalyzer.FrameTrace(1);
        trace.Add(9, new SimulationPerformanceAnalyzer.TraceFrame { frame = 7 });
        Assert.That(trace.Count, Is.Zero);
        trace.Add(9, new SimulationPerformanceAnalyzer.TraceFrame { frame = 8, visualMs = 7 });
        trace.Add(10, new SimulationPerformanceAnalyzer.TraceFrame { frame = 9 });
        Assert.That(trace.Count, Is.EqualTo(1));
        Assert.That(trace.Frames[0].frame, Is.EqualTo(8));
        Assert.That(trace.Frames[0].visualMs, Is.EqualTo(7));
    }

    [UnityTest]
    public IEnumerator TailTraceRecordsVisualMarkerWithTheFrameThatRanIt()
    {
        var go = new GameObject("Frame trace test");
        try
        {
            var analyzer = go.AddComponent<SimulationPerformanceAnalyzer>();
            yield return null;
            yield return null;
            var trace = new SimulationPerformanceAnalyzer.FrameTrace(4);
            analyzer.BenchmarkTrace = trace;
            int measured = Time.frameCount;
            var marker = new ProfilerMarker("ReplicatorManager.VisualSync");
            using (marker.Auto()) { System.Threading.Thread.SpinWait(1000); }
            yield return null;
            yield return null;
            Assert.That(trace.Frames.Single(frame => frame.frame == measured).visualMs, Is.Positive);
            Assert.That(trace.Frames.Single(frame => frame.frame == measured + 1).visualMs, Is.Zero);
        }
        finally { Object.DestroyImmediate(go); }
    }

    [UnityTest]
    public IEnumerator RepeatedInvocationsAreSummedAndIdleFramesDoNotRepeatOldSamples()
    {
        var marker = new ProfilerMarker("SimulaVit.PerformanceRecorder.Test");
        using (var recorder = ProfilerRecorder.StartNew(marker, 1,
            ProfilerRecorderOptions.SumAllSamplesInFrame | ProfilerRecorderOptions.WrapAroundWhenCapacityReached |
            ProfilerRecorderOptions.CollectOnlyOnCurrentThread))
        {
            Assert.That(recorder.Valid, Is.True);
            yield return null;
            recorder.Reset();
            recorder.Start();
            for (int i = 0; i < 7; i++) { using (marker.Auto()) { } }
            yield return null;
            Assert.That(recorder.Count, Is.EqualTo(1));
            Assert.That(recorder.GetSample(0).Count, Is.EqualTo(7), "All substep invocations must contribute to one frame sample.");
            recorder.Reset();
            recorder.Start();
            yield return null;
            Assert.That(recorder.Count == 0 || recorder.LastValue == 0, Is.True, "Idle frames must not repeat the last nonzero duration.");
        }
    }
}
