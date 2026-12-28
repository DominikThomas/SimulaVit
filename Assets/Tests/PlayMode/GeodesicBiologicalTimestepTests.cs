using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;

public sealed partial class GeodesicStepSchedulingTests
{
    [UnityTest, Timeout(120000)]
    public IEnumerator PopulationLoggingMatchesHudWithFixedDemand()
    {
        yield return LoadScene();
        Assert.That(startup.SceneStartupDefaults.populationTelemetryIntervalSimSeconds, Is.EqualTo(30f));
        foreach (var (step, interval) in new[] { (ClockStep, 30f), (.5f, 30f), (.5f, 0f) })
        {
            yield return StartWorld(GeodesicThermalModel.ApproximateEcologicalProfiles, GeodesicSchedulingMode.FixedDemand,
                false, 2, biologicalStep: step, populationLogInterval: interval);
            DriveClockDirectly();
            manager.basalEnergyCostPerSecond = 0f;
            manager.geodesicTemperatureStressMaintenanceMultiplier = 0f;
            manager.temperatureDirectDamageEnabled = false;
            manager.reproductionRate = 0f;
            var grid = resource.SourceGrid;
            int cell = Enumerable.Range(0, grid.CellCount).First(i => grid.IsNodeActive(i, 0));
            AddAgent(cell, 0, LocomotionType.Anchored, MetabolismType.Hydrogenotrophy, .21f, 1f, 0f);
            AddAgent(cell, 0, LocomotionType.Anchored, MetabolismType.Hydrogenotrophy, .31f, 1f, 0f);
            AddAgent(cell, 0, LocomotionType.Anchored, MetabolismType.Photosynthesis, .41f, 1f, 0f);

            var messages = new List<string>();
            void CapturePopulationLog(string message, string stack, LogType type)
            {
                if (type == LogType.Log && message.StartsWith("[GeodesicPopulation]", StringComparison.Ordinal))
                    messages.Add(message);
            }

            Application.logMessageReceived += CapturePopulationLog;
            try
            {
                int reports = 0;
                while (clock.SimulationTimeSeconds < 61d)
                {
                    double before = clock.SimulationTimeSeconds;
                    manager.SetSimulationTiming(7);
                    clock.RunFrame(before < 30d ? .125f : .2f);
                    Assert.That(clock.SimulationTimeSeconds, Is.GreaterThan(before));
                    int expectedReports = interval > 0f ? (int)(clock.SimulationTimeSeconds / 30d) : 0;
                    Assert.That(messages.Count, Is.EqualTo(expectedReports));
                    if (reports == expectedReports) continue;

                    AssertPopulationLogMatchesHud(messages[reports++]);
                    manager.SetSimulationTiming(0);
                    clock.RunFrame(60f);
                    Assert.That(messages.Count, Is.EqualTo(reports));
                }
                Assert.That(reports, Is.EqualTo(interval > 0f ? 2 : 0));
            }
            finally { Application.logMessageReceived -= CapturePopulationLog; }

            ReturnToMenu();
            manager.enabled = true;
            yield return null;
        }
    }

    private void AssertPopulationLogMatchesHud(string message)
    {
        var fields = message.Split(' ').Skip(1).Select(part => part.Split('='))
            .ToDictionary(pair => pair[0], pair => pair[1]);
        Assert.That(fields.Count, Is.EqualTo(10));
        Assert.That(fields["simTime"], Is.EqualTo(FormattableString.Invariant($"{clock.SimulationTimeSeconds:F6}s")));
        int total = int.Parse(fields["total"], CultureInfo.InvariantCulture);
        Assert.That(total, Is.EqualTo(packed.Count).And.EqualTo(3));
        var hud = Read<ReplicatorHudPresenter>(manager, "hudPresenter");
        hud.PreparePopulationStatistics(agents, Time.frameCount);
        var locomotions = Enum.GetValues(typeof(LocomotionType)).Cast<LocomotionType>();
        int sum = 0;
        foreach (MetabolismType type in Enum.GetValues(typeof(MetabolismType)))
        {
            int count = int.Parse(fields[type.ToString()], CultureInfo.InvariantCulture);
            Assert.That(count, Is.EqualTo(locomotions.Sum(motion => hud.PopulationStatistic(motion, type))), type.ToString());
            sum += count;
        }
        Assert.That(sum, Is.EqualTo(total).And.EqualTo(locomotions.Sum(motion => hud.PopulationStatistic(motion))));
    }

    [UnityTest, Timeout(360000)]
    public IEnumerator BiologicalTimestepReplayAndEpochs()
    {
        yield return LoadScene();
        foreach (float preset in SimulationStartupController.BiologicalStepPresets)
        {
            foreach (var model in new[] { GeodesicThermalModel.ApproximateEcologicalProfiles, GeodesicThermalModel.ConservativeImplicit })
            {
                string reference = null;
                for (int arm = 0; arm < 2; arm++)
                {
                    yield return StartWorld(model, GeodesicSchedulingMode.FixedDemand, true, 2, biologicalStep: preset);
                    StageBiology(model == GeodesicThermalModel.ApproximateEcologicalProfiles);
                    DriveClockDirectly();
                    double h = clock.FixedBiologicalStepSeconds;
                    Assert.That((float)h, Is.EqualTo(preset));
                    Read<SimulationStartupConfig>(startup, "currentConfig").geodesicBiologicalStepSeconds = .5f;
                    Assert.That(clock.FixedBiologicalStepSeconds, Is.EqualTo(h), "Live step is latched");
                    Assert.That(() => manager.InitializeForSimulation(false, GeodesicBiologyRuntime.DefaultLifecycleThermalSampling,
                        GeodesicBiologyRuntime.DefaultLifecycleThermalExecution, PassiveMovementOptions.Default,
                        fixedBiologicalStepSeconds: float.NaN), Throws.TypeOf<ArgumentOutOfRangeException>());
                    if (arm == 1) TestBiologicalDemandTransitions(preset);

                    int targetSteps = (int)Math.Round(20d / h);
                    int ties = 0;
                    thermalObserver = _ =>
                    {
                        double deadline = thermal.ThermalIntegrationCursorTime + thermal.ActiveUpdateIntervalSeconds;
                        if (Math.Abs(deadline % resource.TransportIntervalSeconds) > 1e-9) return;
                        Assert.That(resource.ResourceIntegrationCursorTime, Is.EqualTo(deadline).Within(1e-9));
                        ties++;
                    };
                    thermal.SurfaceTemperatureTickCommitted += thermalObserver;
                    int completedEvents = 0;
                    stepObserver = step =>
                    {
                        Assert.That(step, Is.EqualTo(preset));
                        Assert.That(manager.SimulationStepCount, Is.EqualTo(++completedEvents));
                    };
                    clock.GeodesicStepCompleted += stepObserver;
                    manager.enableRendering = arm == 1 && HasGraphics;
                    sun.enabled = arm == 1;
                    for (int frame = 0; manager.SimulationStepCount < targetSteps; frame++)
                    {
                        Assert.That(frame, Is.LessThan(targetSteps * 3));
                        int remaining = targetSteps - manager.SimulationStepCount;
                        int batch = Math.Min(remaining, arm == 0 ? 1 : 7);
                        int speed = arm == 0 ? 1 : 8;
                        manager.SetSimulationTiming(speed);
                        clock.RunFrame((float)(h * batch / speed) * 1.000001f);
                        if (frame % (arm == 0 ? 24 : 3) == 0) yield return null;
                    }
                    Assert.That(manager.SimulationStepCount, Is.EqualTo(targetSteps));
                    Assert.That(completedEvents, Is.EqualTo(targetSteps));
                    Assert.That(clock.SimulationTimeSeconds, Is.EqualTo(targetSteps * h).Within(1e-10));
                    Assert.That(resource.CompletedTransportTicks, Is.EqualTo(4));
                    Assert.That(chemistry.ChemistryTicks, Is.EqualTo(4));
                    Assert.That(thermal.SurfaceTemperatureTickSequence,
                        Is.EqualTo((long)Math.Floor((20d + 1e-9) / thermal.ActiveUpdateIntervalSeconds)));
                    Assert.That(Read<int>(ocean, "duplicateOrStaleCallbackCount"), Is.Zero);
                    Assert.That(ties, Is.GreaterThan(0));
                    ValidateStocks();
                    AssertFiniteBiology();
                    string hash = AuthorityHash(true);
                    if (arm == 0) reference = hash;
                    else Assert.That(hash, Is.EqualTo(reference), $"h={h:R} model={model}");
                    sun.enabled = true;
                    ReturnToMenu();
                    manager.enabled = true;
                    yield return null;
                }
            }
        }
    }

    [UnityTest, Timeout(120000)]
    public IEnumerator BiologicalTimestepIntegratesMaintenanceAndPassiveTravel()
    {
        yield return LoadScene();
        foreach (float preset in SimulationStartupController.BiologicalStepPresets)
        {
            yield return StartWorld(GeodesicThermalModel.ApproximateEcologicalProfiles, GeodesicSchedulingMode.FixedDemand,
                false, 2, biologicalStep: preset);
            DriveClockDirectly();
            var grid = resource.SourceGrid;
            int cell = Enumerable.Range(0, grid.CellCount).First(i => grid.IsNodeActive(i, 0)
                && grid.SourceTopology.CellDirections[i].y < .8f);
            AddAgent(cell, 0, LocomotionType.PassiveDrift, MetabolismType.Hydrogenotrophy, .23f, 1f, 0f);
            manager.basalEnergyCostPerSecond = .1f;
            manager.geodesicTemperatureStressMaintenanceMultiplier = 0f;
            manager.temperatureDirectDamageEnabled = false;
            manager.hydrogenotrophyEnergyPerTick = 0f;
            manager.hydrogenotrophyCO2PerTick = 0f;
            manager.reproductionRate = 0f;
            Vector3 initial = packed.Position[0];
            int steps = (int)Math.Round(1d / clock.FixedBiologicalStepSeconds);
            manager.SetSimulationTiming(steps);
            clock.UseBenchmarkFixedStep = true;
            clock.RunFrame(ClockStep);
            Assert.That(manager.SimulationStepCount, Is.EqualTo(steps));
            Assert.That(packed.Count, Is.EqualTo(1));
            Assert.That(packed.Age[0], Is.EqualTo(1f).Within(1e-5f));
            Assert.That(packed.Energy[0], Is.EqualTo(.9f).Within(1e-5f));
            Assert.That(packed.OrganicCStore[0], Is.Zero);
            Assert.That(manager.GeodesicMovementPerformance.PassiveHorizontal.ProcessedInputs, Is.EqualTo(10));
            Vector3 prior = planet.transform.InverseTransformPoint(initial).normalized;
            Vector3 final = planet.transform.InverseTransformPoint(packed.Position[0]).normalized;
            float angularDisplacement = 2f * Mathf.Asin(Vector3.Distance(prior, final) / 2f);
            Assert.That(angularDisplacement, Is.EqualTo(GeodesicBiologyRuntime.PassiveAngularSpeedRadiansPerSecond)
                .Within(.00035f));
            ReturnToMenu();
            manager.enabled = true;
            yield return null;
        }
    }

    private void TestBiologicalDemandTransitions(float preset)
    {
        manager.SetSimulationTiming(1);
        clock.RunFrame(preset / 4f);
        double residual = clock.ResidualWallDemandSeconds;
        Assert.That(residual, Is.GreaterThan(0d));
        manager.SetSimulationTiming(0);
        clock.RunFrame(1f);
        Call(clock, "OnApplicationFocus", false);
        manager.SetSimulationTiming(100);
        clock.RunFrame(1f);
        Call(clock, "OnApplicationFocus", true);
        clock.RunFrame(1f);
        Call(clock, "OnApplicationPause", true);
        clock.RunFrame(1f);
        Call(clock, "OnApplicationPause", false);
        clock.RunFrame(1f);
        Assert.That(manager.SimulationStepCount, Is.Zero);
        Assert.That(clock.ResidualWallDemandSeconds, Is.EqualTo(residual));
    }

    private void AssertFiniteBiology()
    {
        for (int slot = 0; slot < packed.Count; slot++)
        {
            Assert.That(float.IsFinite(packed.Energy[slot]) && float.IsFinite(packed.Age[slot])
                && float.IsFinite(packed.OrganicCStore[slot]) && GeodesicBiologyDiagnostics.FinitePosition(packed.Position[slot]), Is.True);
            Assert.That(packed.OrganicCStore[slot], Is.GreaterThanOrEqualTo(0f));
        }
    }

    [UnityTest, Timeout(900000)]
    public IEnumerator BiologicalTimestepEcology()
    {
        if (Environment.GetEnvironmentVariable("SIMULAVIT_TIMESTEP_ECOLOGY") != "1")
            Assert.Ignore("Set SIMULAVIT_TIMESTEP_ECOLOGY=1 when launching this measurement.");
        string directory = BiologicalTimestepEvidenceDirectory();
        yield return LoadScene();
        using var csv = new StreamWriter(Path.Combine(directory, "ecology.csv"));
        csv.WriteLine("seed,h,age,living,births_per_second,deaths_per_second,mutations_by_source_and_target,predation_captures,founders,active_senses,active_steps,passive_steps,active_km,iron_residual,sulfur_residual,population_by_metabolism,population_by_layer,oxygen_by_layer,ocean_inventories,biological_extent_by_metabolism,measured_inputs_by_metabolism,measured_products_by_metabolism,unattributed_input_plans,unattributed_product_plans,division_max_carbon_residual");
        foreach (int seed in new[] { 283, 284, 285 })
        {
            foreach (float preset in SimulationStartupController.BiologicalStepPresets)
            {
                yield return StartWorld(GeodesicThermalModel.ApproximateEcologicalProfiles, GeodesicSchedulingMode.FixedDemand,
                    true, 2, biologicalStep: preset, seed: seed, additionalMetabolisms: true);
                StageBiology(true);
                StageAdditionalMetabolisms();
                manager.geodesicLocomotion.logDiagnostics = true;
                var accounting = new GeodesicBiologyDiagnostics(true);
                biology.SetAccountingDiagnostics(accounting);
                // Keep one cumulative accounting interval across the matched-age samples.
                Set(biology, "nextDiagnosticReportRealTime", double.PositiveInfinity);
                DriveClockDirectly();
                clock.UseBenchmarkFixedStep = true;
                var mutations = new Dictionary<(MetabolismType source, MetabolismType target), int>();
                biology.MetabolismMutated += (source, target) =>
                {
                    mutations.TryGetValue((source, target), out int count);
                    mutations[(source, target)] = count + 1;
                };
                double h = clock.FixedBiologicalStepSeconds;
                double lowestLight = 1d, highestLight = 0d;
                foreach (int targetAge in new[] { 20, 240, 480, 960 })
                {
                    int targetSteps = (int)Math.Round(targetAge / h);
                    while (manager.SimulationStepCount < targetSteps)
                    {
                        double before = clock.SimulationTimeSeconds;
                        manager.SetSimulationTiming(Math.Min(60, targetSteps - manager.SimulationStepCount));
                        clock.RunFrame(ClockStep);
                        Assert.That(clock.SimulationTimeSeconds, Is.GreaterThan(before));
                        Assert.That(thermal.TryGetSimulationTimeSun(clock.SimulationTimeSeconds, out var direction), Is.True);
                        double light = thermal.GetCellInsolationCosineInDirection(lightCell, direction);
                        lowestLight = Math.Min(lowestLight, light);
                        highestLight = Math.Max(highestLight, light);
                        yield return null;
                    }
                    Assert.That(clock.SimulationTimeSeconds, Is.EqualTo(targetAge).Within(0.0001d));
                    ValidateStocks();
                    AssertFiniteBiology();
                    string transitions = Series(mutations.OrderBy(pair => pair.Key.source).ThenBy(pair => pair.Key.target)
                        .Select(pair => $"{pair.Key.source}>{pair.Key.target}={pair.Value}"));
                    WriteEcologyRow(csv, seed, h, transitions, accounting);
                }
                Assert.That(lowestLight, Is.LessThanOrEqualTo(0d), "Complete night phase sampled");
                Assert.That(highestLight, Is.GreaterThan(.1d), "Complete daylight phase sampled");
                ReturnToMenu();
                manager.enabled = true;
                yield return null;
            }
        }
    }

    private void StageAdditionalMetabolisms()
    {
        var grid = resource.SourceGrid;
        int cell = Enumerable.Range(0, grid.CellCount).First(i => grid.GetBottomLayerIndex(i) >= 1);
        int bottom = grid.GetBottomLayerIndex(cell);
        Assert.That(resource.TrySetConcentration(cell, bottom, GeodesicOceanResource.O2, 0f), Is.True);
        Assert.That(resource.TrySetConcentration(cell, bottom, GeodesicOceanResource.H2, .08f), Is.True);
        Assert.That(resource.TrySetConcentration(cell, bottom, GeodesicOceanResource.OrganicC, .04f), Is.True);
        AddAgent(cell, bottom, LocomotionType.Anchored, MetabolismType.Fermentation, .51f, 1f, 0f);
        AddAgent(cell, bottom, LocomotionType.Anchored, MetabolismType.Methanogenesis, .61f, 1f, 0f);
        AddAgent(lightCell, 0, LocomotionType.Anchored, MetabolismType.Predation, .71f, 1f, 0f);
        AddAgent(lightCell, 0, LocomotionType.Anchored, MetabolismType.Hydrogenotrophy, .81f, 1f, .02f);
    }

    private static string Series<T>(IEnumerable<T> values) =>
        string.Join("|", values.Select(value => Convert.ToString(value, CultureInfo.InvariantCulture)));

    private static string ResourceSeries(GeodesicBiologyDiagnostics.ResourceAmounts amounts) =>
        FormattableString.Invariant($"{amounts.co2:R}/{amounts.o2:R}/{amounts.ch4:R}/{amounts.h2:R}/{amounts.h2s:R}/{amounts.fe2:R}/{amounts.organicC:R}");

    private void WriteEcologyRow(StreamWriter csv, int seed, double h, string transitions, GeodesicBiologyDiagnostics accounting)
    {
        double age = clock.SimulationTimeSeconds;
        var motion = manager.GeodesicMovementPerformance;
        var work = manager.GeodesicPerformanceWork;
        var grid = resource.SourceGrid;
        var volume = new double[GeodesicOceanLayerGrid.AbsoluteMaximumLayerCount];
        var oxygen = new double[volume.Length];
        for (int cell = 0; cell < grid.CellCount; cell++)
            for (int layer = 0; layer < grid.ActiveLayerCountByCell[cell]; layer++)
            {
                volume[layer] += grid.PhysicalLayerVolumeKm3[grid.GetNodeIndex(cell, layer)];
                oxygen[layer] += resource.GetNodeInventory(cell, layer, GeodesicOceanResource.O2);
            }
        var populations = Enum.GetValues(typeof(MetabolismType)).Cast<MetabolismType>()
            .Select(type => Enumerable.Range(0, packed.Count).Count(slot => packed.Metabolism[slot] == type));
        var byLayer = Enumerable.Range(0, volume.Length)
            .Select(layer => Enumerable.Range(0, packed.Count).Count(slot => packed.CurrentOceanLayerIndex[slot] == layer));
        var inventories = Enum.GetValues(typeof(GeodesicOceanResource)).Cast<GeodesicOceanResource>().Select(resource.GetGlobalInventory);
        var reactions = Read<GeodesicBiologyDiagnostics.ReactionAccounting[]>(accounting, "reactions");
        var division = Read<GeodesicBiologyDiagnostics.DivisionAccounting>(accounting, "divisionInterval");
        csv.WriteLine(FormattableString.Invariant(
            $"{seed},{h:R},{age:R},{packed.Count},{work.Births / age:R},{work.Deaths / age:R},{transitions},{biology.PredationDiagnostics.captures},{Read<long>(biology, "emergenceSuccesses")},{motion.Senses},{motion.ActiveSteps},{motion.PassiveSteps},{Read<double>(biology, "activeDistanceKm"):R},{Mineral(true) - iron:R},{Mineral(false) - sulfur:R},{Series(populations)},{Series(byLayer)},{Series(oxygen.Select((stock, layer) => volume[layer] > 0d ? stock / volume[layer] : 0d))},{Series(inventories)},{Series(Read<double[]>(biology, "extentByMetabolism"))},{Series(reactions.Select(r => ResourceSeries(r.attributedInputs)))},{Series(reactions.Select(r => ResourceSeries(r.attributedProducts)))},{Series(reactions.Select(r => ResourceSeries(r.netOnlyInputs)))},{Series(reactions.Select(r => ResourceSeries(r.netOnlyProducts)))},{division.maxAbsCarbonResidual:R}"));
        csv.Flush();
    }

    private static string BiologicalTimestepEvidenceDirectory()
    {
        string root = Environment.GetEnvironmentVariable("SIMULAVIT_TEST_OUTPUT");
        string directory = Path.Combine(string.IsNullOrEmpty(root) ? Application.temporaryCachePath : root, "biological-timestep");
        Directory.CreateDirectory(directory);
        TestContext.WriteLine($"Biological timestep evidence directory {directory}");
        return directory;
    }

    [UnityTest, Timeout(3600000)]
    public IEnumerator BiologicalTimestepSubdivisionSix()
    {
        if (Environment.GetEnvironmentVariable("SIMULAVIT_TIMESTEP_BENCHMARK") != "1")
            Assert.Ignore("Set SIMULAVIT_TIMESTEP_BENCHMARK=1 when launching this measurement.");
        yield return LoadScene();
        using var csv = new StreamWriter(Path.Combine(BiologicalTimestepEvidenceDirectory(), "subdivision-six.csv"));
        csv.WriteLine("graphics,editor,subdivision,population,h,mode,requested,frames,wall_seconds,sim_seconds,steps,sim_per_wall,cpu_ms_per_sim_s,cpu_ms_per_step,steps_per_wall,discarded_sim_seconds,fps,frame_p50_ms,frame_p95_ms,frame_max_ms,simulation_ns,movement_ns,reaction_ns,lifecycle_ns,chemistry_ns,transport_ns,thermal_ns,gc_bytes,resource_epochs,thermal_epochs");
        foreach (int size in new[] { 0, 1000, 5000, 10000, 30000 })
        {
            foreach (float preset in SimulationStartupController.BiologicalStepPresets)
            {
                foreach (int speed in new[] { 0, 1, 10, 100 })
                {
                    int renders = cameraFrames;
                    yield return StartScreenWorld(size, GeodesicSchedulingMode.FixedDemand, 6, preset);
                    Assert.That(resource.SourceGrid.CellCount, Is.EqualTo(40962));
                    Assert.That(packed.Count, Is.EqualTo(size));
                    if (HasGraphics && !Application.isEditor)
                        Assert.That(cameraFrames, Is.GreaterThan(renders), "Rendered Player camera activity");
                    yield return MeasureBiologicalTimestep(csv, size, speed);
                    ReturnToMenu();
                    manager.enabled = true;
                    yield return null;
                }
            }
        }
    }

    private IEnumerator MeasureBiologicalTimestep(StreamWriter csv, int size, int speed)
    {
        bool matched = speed == 0;
        double h = clock.FixedBiologicalStepSeconds;
        int frames = matched ? (int)Math.Round(10d / h) : 180;
        clock.UseBenchmarkFixedStep = matched;
        clock.FixedStepBudgetOverrideMilliseconds = null;
        manager.SetSimulationTiming(matched ? 1 : speed);
        int initialSteps = manager.SimulationStepCount;
        int initialRenders = cameraFrames;
        double initialAge = clock.SimulationTimeSeconds, initialDiscard = clock.AbandonedWallDemandSeconds;
        long initialResources = resource.CompletedTransportTicks, initialThermal = thermal.SurfaceTemperatureTickSequence;
        var wall = new double[frames];
        using var simulation = CreateRecorder(ProfilerCategory.Scripts, "ReplicatorManager.Simulation", frames);
        using var movement = CreateRecorder(ProfilerCategory.Scripts, "GeodesicBiology.Movement", frames);
        using var reaction = CreateRecorder(ProfilerCategory.Scripts, "GeodesicBiology.ReactionEvaluation", frames);
        using var lifecycle = CreateRecorder(ProfilerCategory.Scripts, "GeodesicBiology.LifecycleReproduction", frames);
        using var chemistryCost = CreateRecorder(ProfilerCategory.Scripts, "GeodesicOceanResource.Chemistry.Total", frames);
        using var transport = CreateRecorder(ProfilerCategory.Scripts, "GeodesicOceanResource.Transport", frames);
        using var temperature = CreateRecorder(ProfilerCategory.Scripts, "GeodesicTemperature.SurfaceTick", frames);
        using var allocation = CreateRecorder(ProfilerCategory.Memory, "GC Allocated In Frame", frames);
        for (int frame = 0; frame < frames; frame++)
        {
            double started = Time.realtimeSinceStartupAsDouble;
            clock.RunFrame(Time.unscaledDeltaTime);
            Assert.That(clock.SimulationStepsExecutedThisFrame, Is.LessThanOrEqualTo(100));
            yield return null;
            wall[frame] = Time.realtimeSinceStartupAsDouble - started;
        }
        simulation.Stop();
        movement.Stop();
        reaction.Stop();
        lifecycle.Stop();
        chemistryCost.Stop();
        transport.Stop();
        temperature.Stop();
        allocation.Stop();
        double real = wall.Sum(), age = clock.SimulationTimeSeconds - initialAge;
        long steps = manager.SimulationStepCount - initialSteps, cpuNs = ReadWindow(simulation);
        long resourceEpochs = resource.CompletedTransportTicks - initialResources;
        long thermalEpochs = thermal.SurfaceTemperatureTickSequence - initialThermal;
        if (matched)
        {
            Assert.That(age, Is.EqualTo(10d).Within(.00001d));
            Assert.That(resourceEpochs, Is.EqualTo(2));
            Assert.That(thermalEpochs, Is.EqualTo(5));
        }
        if (HasGraphics && !Application.isEditor)
            Assert.That(cameraFrames, Is.GreaterThan(initialRenders), "Camera rendered during measurement");
        Array.Sort(wall);
        double p50 = 1000d * wall[(int)Math.Ceiling(wall.Length * .50) - 1];
        double p95 = 1000d * wall[(int)Math.Ceiling(wall.Length * .95) - 1];
        double cpuPerSimSecond = age > 0d && cpuNs >= 0 ? cpuNs / 1e6 / age : -1d;
        double cpuPerStep = steps > 0 && cpuNs >= 0 ? cpuNs / 1e6 / steps : -1d;
        csv.WriteLine(FormattableString.Invariant(
            $"{SystemInfo.graphicsDeviceType},{Application.isEditor},6,{size},{h:R},{(matched ? "matched" : "live")},{(matched ? 1 : speed)},{frames},{real:R},{age:R},{steps},{age / real:R},{cpuPerSimSecond:R},{cpuPerStep:R},{steps / real:R},{clock.AbandonedWallDemandSeconds - initialDiscard:R},{frames / real:R},{p50:R},{p95:R},{1000d * wall[wall.Length - 1]:R},{cpuNs},{ReadWindow(movement)},{ReadWindow(reaction)},{ReadWindow(lifecycle)},{ReadWindow(chemistryCost)},{ReadWindow(transport)},{ReadWindow(temperature)},{ReadWindow(allocation)},{resourceEpochs},{thermalEpochs}"));
        csv.Flush();
    }
}
