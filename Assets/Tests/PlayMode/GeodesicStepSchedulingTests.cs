using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed partial class GeodesicStepSchedulingTests
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const string ScenePath = "Assets/PlanetScene.unity";
    private static readonly int[] Batches = { 1, 2, 5, 10, 20, 50, 100 };
    private static readonly FieldInfo DiagnosticId =
        typeof(Replicator).GetField("nextDiagnosticId", BindingFlags.Static | BindingFlags.NonPublic);
    private Scene scene, previousScene;
    private SimulationStartupController startup;
    private PlanetGenerator planet;
    private ReplicatorManager manager;
    private ReplicatorSimulationPipeline clock;
    private SunSkyRotator sun;
    private Camera camera;
    private GeodesicOceanResourceField resource;
    private GeodesicSurfaceTemperatureField thermal;
    private GeodesicOceanTemperatureField ocean;
    private GeodesicAtmosphereField atmosphere;
    private GeodesicAbioticChemistry chemistry;
    private GeodesicBiologyRuntime biology;
    private ReplicatorPopulationState packed;
    private List<Replicator> agents;
    private SimulationStartupConfig menuConfiguration;
    private UnityEngine.Random.State previousRandom;
    private long previousId;
    private bool previousAutosave, haveSavedGlobals;
    private int cameraFrames, previousCameraFrame = -1;
    private Action<float> stepObserver, thermalObserver;
    private string output;
    private bool HasGraphics => SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;

    private float BurstRequestTemperature(int slot)
    {
        object results = Read<object>(biology, "reactionDemandResults");
        object result = results.GetType().GetProperty("Item").GetValue(results, new object[] { slot });
        Assert.That(Read<bool>(result, "SampledInBurst"), Is.True);
        return Read<float>(Read<Array>(biology, "requests").GetValue(slot), "Temperature");
    }

    [UnityTest]
    public IEnumerator ReactionMatchesManagedVentRoundingInPlayerAndEditor()
    {
        if (!GeodesicBiologyRuntime.ReactionDemandBurstAvailable) Assert.Ignore("Burst required.");
        yield return LoadScene();
        yield return StartWorld(GeodesicThermalModel.ApproximateEcologicalProfiles, GeodesicSchedulingMode.FixedDemand,
            false, 2, biologicalStep: .5f);
        DriveClockDirectly();
        biology.ReactionDemandParallelMinimumCount = 1;
        manager.reproductionRate = 0f;
        manager.temperatureDirectDamageEnabled = false;
        var vents = planet.GetComponent<GeodesicExperiencedTemperatureField>();
        // Use generated outlet strengths. A unit-strength vent hides rounding
        // between the smootherstep polynomial and the strength multiplication.
        for (int i = 0; i < resource.CompactOutletCount && packed.Count < 512; i++)
        {
            if (!resource.TryGetVentInjectionHabitat(i, out var outlet, out int cell, out int layer)
                || outlet.Habitat != GeodesicVentHabitat.Submarine || layer < 1) continue;
            for (int j = 0; j < 128; j++)
                AddAgent(cell, layer, LocomotionType.Anchored, MetabolismType.Hydrogenotrophy,
                    .21f, 1f, 0f, offset: .02f + j * .00144f);
        }
        int count = packed.Count;
        Assert.That(count, Is.Positive);
        manager.SetSimulationTiming(1);
        clock.UseBenchmarkFixedStep = true;
        clock.RunFrame(ClockStep);
        Assert.That(packed.Count, Is.EqualTo(count));
        for (int i = 0; i < count; i++)
        {
            int cell = packed.GeodesicCellIndex[i], layer = packed.CurrentOceanLayerIndex[i];
            float expected = vents.SampleKnownOceanTemperature(cell, layer, packed.Position[i],
                ocean.GetLayerTemperatureKelvin(cell, layer), false, out _, out _);
            Assert.That(BurstRequestTemperature(i), Is.EqualTo(expected), $"slot {i}");
        }
        ReturnToMenu();
    }

    [UnityTest]
    public IEnumerator ReactionAtThermalDeadlineReadsPreviousPublication()
    {
        if (!GeodesicBiologyRuntime.ReactionDemandBurstAvailable) Assert.Ignore("Burst required.");
        yield return LoadScene();
        yield return StartWorld(GeodesicThermalModel.ApproximateEcologicalProfiles, GeodesicSchedulingMode.FixedDemand,
            false, 2, biologicalStep: .5f);
        DriveClockDirectly();
        biology.ReactionDemandParallelMinimumCount = 1;
        biology.LifecycleParallelMinimumCount = 1;
        var vents = planet.GetComponent<GeodesicExperiencedTemperatureField>();
        int cell = Enumerable.Range(0, resource.SourceGrid.CellCount).First(i =>
            resource.SourceGrid.IsNodeActive(i, 0) && !vents.HasLocalInfluenceCandidates(i, 0));
        AddAgent(cell, 0, LocomotionType.Anchored, MetabolismType.Hydrogenotrophy, .21f, 1f, 0f);
        manager.reproductionRate = 0f;
        manager.temperatureDirectDamageEnabled = false;
        manager.SetSimulationTiming(1);
        clock.UseBenchmarkFixedStep = true;
        // A night-side cell can start exactly at equilibrium. Give the first real
        // thermal update a measurable gradient before any biology samples it.
        Read<float[]>(thermal, "surfaceTemperatureKelvinByCell")[cell] += 10f;
        float before = ocean.GetLayerTemperatureKelvin(cell, 0);

        for (int i = 0; i < 3; i++) clock.RunFrame(ClockStep);
        Assert.That(thermal.SurfaceTemperatureTickSequence, Is.Zero);
        Assert.That(biology.AgentEvaluations, Is.EqualTo(6));
        clock.RunFrame(ClockStep);
        Assert.That(clock.SimulationTimeSeconds, Is.EqualTo(2d));
        Assert.That(biology.AgentEvaluations, Is.EqualTo(8));
        Assert.That(thermal.SurfaceTemperatureTickSequence, Is.EqualTo(1));
        Assert.That(ocean.LastCompletedOceanTemperatureTick, Is.EqualTo(2d));
        float after = ocean.GetLayerTemperatureKelvin(cell, 0);
        Assert.That(after, Is.Not.EqualTo(before));
        Assert.That(BurstRequestTemperature(0), Is.EqualTo(before));
        Assert.That(biology.LastLifecycleSampledInBurst, Is.True);
        Assert.That(Read<double>(biology, "cachedOceanTemperatureTick"), Is.Zero);
        clock.RunFrame(ClockStep);
        Assert.That(biology.AgentEvaluations, Is.EqualTo(10));
        Assert.That(BurstRequestTemperature(0), Is.EqualTo(after));
        Assert.That(Read<double>(biology, "cachedOceanTemperatureTick"), Is.EqualTo(2d));
        ReturnToMenu();
    }

    [UnityTest]
    [Timeout(650000)]
    public IEnumerator PlanetSceneGroupingMatrix()
    {
        RequireMode("matrix");
        yield return GroupingMatrix(GeodesicSchedulingMode.AuthoritativeStep);
    }

    private IEnumerator GroupingMatrix(GeodesicSchedulingMode mode)
    {
        yield return LoadScene();
        foreach (GeodesicThermalModel model in Enum.GetValues(typeof(GeodesicThermalModel)))
        {
            string label = model == GeodesicThermalModel.ApproximateEcologicalProfiles ? "approximate" : "implicit";
            List<string> baseline = null;
            foreach (int batch in Batches)
            {
                yield return StartWorld(model, mode, mixed: true, subdivision: 2);
                StageBiology(label == "approximate");
                var trace = new List<string>(601);
                yield return TraceWorld(trace, batch, control: false,
                    operands: mode == GeodesicSchedulingMode.FixedDemand && batch == 1 ? label : null);
                WriteTrace(label + "-" + batch, trace);
                ValidateStocks();
                Assert.That(Read<long>(biology, "fermentationAllowed"), Is.GreaterThan(0));
                Assert.That(Read<long>(biology, "emergenceSuccesses"), Is.GreaterThan(0));
                Assert.That(manager.GeodesicPerformanceWork.Births, Is.GreaterThan(0));
                Assert.That(manager.GeodesicPerformanceWork.Deaths, Is.GreaterThan(0));
                Assert.That(manager.GeodesicMovementPerformance.Senses, Is.GreaterThan(0));
                if (baseline == null) baseline = trace;
                else AssertExact(baseline, trace, label + "/" + batch);
                ReturnToMenu();
                yield return null;
            }
            yield return StartWorld(model, mode, mixed: true, subdivision: 2);
            StageBiology(label == "approximate");
            if (sun.VisibleSunTransform != null) sun.VisibleSunTransform.gameObject.SetActive(false);
            if (sun.CurrentDirectionalLight != null) sun.CurrentDirectionalLight.enabled = false;
            sun.enabled = false;
            var control = new List<string>(601);
            yield return TraceWorld(control, 2, control: true);
            WriteTrace(label + "-switch", control);
            AssertExact(baseline, control, label + " pause, focus, speed switch and stopped sun");
            ReturnToMenu();
            yield return null;
            sun.GetComponent<Light>().enabled = true;
            if (sun.VisibleSunTransform != null) sun.VisibleSunTransform.gameObject.SetActive(true);
            sun.enabled = true;
            if (mode == GeodesicSchedulingMode.FixedDemand)
                yield return DemandMatrix(model, label, baseline);
        }
        if (HasGraphics && !Application.isEditor) Assert.That(cameraFrames, Is.GreaterThan(0));
        TestContext.WriteLine($"graphics={SystemInfo.graphicsDeviceType} player={!Application.isEditor} cameraFrames={cameraFrames}");
    }

    [UnityTest]
    public IEnumerator OwnershipPauseBacklogAndSupportedClockRestore()
    {
        RequireMode("matrix");
        yield return OwnershipAndClockRestore(GeodesicSchedulingMode.AuthoritativeStep);
    }

    private IEnumerator OwnershipAndClockRestore(GeodesicSchedulingMode mode)
    {
        yield return LoadScene();
        yield return StartWorld(GeodesicThermalModel.ApproximateEcologicalProfiles, mode, false, 2);
        Assert.That(packed.Count, Is.Zero);
        Assert.That(clock.OwnsGeodesicEnvironment && resource.UsesStepPublication && thermal.UsesStepPublication, Is.True);
        Assert.Throws<InvalidOperationException>(() => manager.SelectGeodesicScheduling(GeodesicSchedulingMode.LegacyFrame));
        Set(resource, "maximumTransportTicksPerFrame", 1);
        Set(thermal, "maximumThermalTicksPerFrame", 1);
        clock.ApplyClockSnapshot(new SimulationClockSnapshot { simulationTimeSeconds = 20d });
        yield return null;
        Assert.That(thermal.SurfaceTemperatureTickSequence, Is.Zero);
        Assert.That(resource.CompletedTransportTicks, Is.Zero);
        manager.SetSimulationTiming(1);
        yield return null;
        Assert.That(manager.SimulationStepCount, Is.Zero, "A restored clock discards the next advancing frame");
        yield return null;
        Assert.That(thermal.SurfaceTemperatureTickSequence, Is.EqualTo(1));
        Assert.That(resource.CompletedTransportTicks, Is.Zero);
        Assert.That(thermal.UnconsumedThermalRemainderSeconds, Is.GreaterThanOrEqualTo(18d));
        for (int i = 0; i < 9; i++) yield return null;
        manager.SetSimulationTiming(0);
        Assert.That(thermal.SurfaceTemperatureTickSequence, Is.EqualTo(10));
        Assert.That(resource.CompletedTransportTicks, Is.EqualTo(4));
        Assert.That(chemistry.ChemistryTicks, Is.EqualTo(4));
        Assert.That(packed.Count, Is.Zero);
        Assert.That(Find<SimulationSaveLoadService>().SaveSnapshot(), Is.Null, "Full geodesic saves remain unsupported");

        Call(sun, "Update");
        var solarSnapshot = sun.CaptureSnapshot();
        var clockSnapshot = clock.CaptureClockSnapshot();
        Assert.That(thermal.TryGetSimulationTimeSun(clockSnapshot.simulationTimeSeconds, out Vector3 initialSun), Is.True);
        Assert.That(sun.ApplySnapshot(solarSnapshot, clockSnapshot), Is.True);
        Assert.That(thermal.TryGetSimulationTimeSun(clockSnapshot.simulationTimeSeconds, out Vector3 restoredSun), Is.True);
        Assert.That(Vector3.Distance(restoredSun, initialSun), Is.LessThanOrEqualTo(5e-7f));
        clock.ApplyClockSnapshot(new SimulationClockSnapshot { simulationTimeSeconds = 3.173d });
        yield return null;
        Assert.That(thermal.ThermalIntegrationCursorTime, Is.EqualTo(3.173d));
        Assert.That(resource.ResourceIntegrationCursorTime, Is.EqualTo(3.173d));
        manager.SetSimulationTiming(1);
        Call(clock, "OnApplicationFocus", false);
        yield return null;
        Assert.That(manager.SimulationStepCount, Is.Zero);
        Call(clock, "OnApplicationFocus", true);
        yield return null;
        Assert.That(manager.SimulationStepCount, Is.Zero);
        yield return null;
        Assert.That(manager.SimulationStepCount, Is.EqualTo(1));
        ReturnToMenu();
        yield return null;

        yield return StartWorld(GeodesicThermalModel.ApproximateEcologicalProfiles,
            GeodesicSchedulingMode.LegacyFrame, false, 2, PlanetGridType.LegacyCubeSphere);
        Assert.That(planet.CurrentGridType, Is.EqualTo(PlanetGridType.LegacyCubeSphere));
        Assert.That(clock.OwnsGeodesicEnvironment || resource.UsesStepPublication || thermal.UsesStepPublication, Is.False);
        var save = Find<SimulationSaveLoadService>();
        var legacySnapshot = ReadSaveSnapshot(save);
        string legacySnapshotPath = Path.Combine(output, "legacy-restore.sim");
        using (var file = File.Create(legacySnapshotPath))
        using (var zip = new System.IO.Compression.GZipStream(file, System.IO.Compression.CompressionMode.Compress))
        using (var json = new StreamWriter(zip))
            json.Write(JsonUtility.ToJson(legacySnapshot));
        ReturnToMenu();
        yield return null;

        sun.scaleRotationWithSimulationSpeed = false;
        yield return StartWorld(GeodesicThermalModel.ApproximateEcologicalProfiles, mode, false, 2);
        Assert.That(thermal.HasSimulationTimeSun, Is.False);
        manager.SetSimulationTiming(100);
        yield return null;
        yield return null;
        manager.SetSimulationTiming(0);
        Assert.That(clock.OwnsGeodesicEnvironment, Is.True);
        Assert.That(thermal.SurfaceTemperatureTickSequence, Is.GreaterThan(0));
        Assert.That(save.LoadSnapshotFromPath(legacySnapshotPath), Is.True);
        Assert.That(planet.CurrentGridType, Is.EqualTo(PlanetGridType.LegacyCubeSphere));
        Assert.That(clock.OwnsGeodesicEnvironment || resource.UsesStepPublication || thermal.UsesStepPublication, Is.False);
        Assert.That(Read<GeodesicBiologyRuntime>(manager, "geodesicBiology"), Is.Null);
        Assert.That(manager.SimulationTimeSeconds, Is.EqualTo(legacySnapshot.clock.simulationTimeSeconds));
        manager.SetSimulationTiming(0);
    }

    private static SimulationSaveFile ReadSaveSnapshot(SimulationSaveLoadService service) =>
        (SimulationSaveFile)typeof(SimulationSaveLoadService).GetMethod("BuildSaveFile", Fields).Invoke(service, null);

    [UnityTest]
    [Timeout(450000)]
    public IEnumerator FixedWorkPopulationScreen()
    {
        RequireMode("screen");
        yield return LoadScene();
        using var csv = new StreamWriter(Path.Combine(output, "P23-performance.csv"));
        csv.WriteLine("requested,population,variant,steps,sim_seconds,real_seconds,cpu_ns,resource_ns,thermal_ns,gc_bytes,frame_p50_ms,frame_p95_ms,frame_max_ms,transport,thermal,passive_inputs,active_steps,births,deaths,hash");
        foreach (int size in new[] {128, 2000, 30000})
        {
            string reference = null;
            foreach (var mode in new[] { GeodesicSchedulingMode.LegacyFrame, GeodesicSchedulingMode.AuthoritativeStep })
            {
                yield return StartWorld(GeodesicThermalModel.ApproximateEcologicalProfiles, mode, false, 3);
                sun.orbitDegreesPerSecond = 0f;
                sun.ResetOrbitPhase();
                sun.SynchronizePhysicalLight(false);
                manager.enableRendering = false;
                if (mode == GeodesicSchedulingMode.LegacyFrame)
                {
                    // Align the reference work explicitly. The same legacy callbacks run
                    // once per frame after biology and in the approved tie order.
                    resource.enabled = thermal.enabled = false;
                    Action publishResources = UpdateAction(resource);
                    Action publishThermal = UpdateAction(thermal);
                    stepObserver = _ =>
                    {
                        publishResources();
                        publishThermal();
                    };
                    clock.GeodesicStepCompleted += stepObserver;
                }
                var grid = resource.SourceGrid;
                int[] cells = Enumerable.Range(0, grid.CellCount).Where(cell => grid.IsNodeActive(cell, 0)).ToArray();
                for (int i = 0; i < size; i++)
                    AddAgent(cells[i % cells.Length], 0, i % 10 == 0 ? LocomotionType.Amoeboid : LocomotionType.PassiveDrift,
                        MetabolismType.Hydrogenotrophy, (i + 1f) / (size + 1f), .5f, .001f);
                // Flush startup and staging work before beginning this measured window.
                yield return null;
                yield return null;
                const int framesToMeasure = 300;
                using var simulation = CreateRecorder(ProfilerCategory.Scripts, "ReplicatorManager.Simulation", framesToMeasure);
                using var transport = CreateRecorder(ProfilerCategory.Scripts, "GeodesicOceanResource.Transport", framesToMeasure);
                using var temperature = CreateRecorder(ProfilerCategory.Scripts, "GeodesicTemperature.SurfaceTick", framesToMeasure);
                using var allocation = CreateRecorder(ProfilerCategory.Memory, "GC Allocated In Frame", framesToMeasure);
                Assert.That(simulation.Valid && transport.Valid && temperature.Valid && allocation.Valid, Is.True);
                var frames = new double[framesToMeasure];
                manager.SetSimulationTiming(1);
                Set(clock, "discardNextFrameDelta", false);
                double start = Time.realtimeSinceStartupAsDouble;
                for (int frame = 0; frame < frames.Length; frame++)
                {
                    yield return null;
                    frames[frame] = Time.unscaledDeltaTime * 1000d;
                }
                manager.SetSimulationTiming(0);
                double real = Time.realtimeSinceStartupAsDouble - start;
                yield return null;
                yield return null;
                long cpu = SumRecorder(simulation, framesToMeasure);
                long resourceTime = SumRecorder(transport, 2);
                long thermalTime = SumRecorder(temperature, 5);
                long allocated = SumRecorder(allocation);
                string hash = AuthorityHash(false);
                Assert.That(manager.SimulationStepCount, Is.EqualTo(frames.Length));
                Assert.That(resource.CompletedTransportTicks, Is.EqualTo(2));
                Assert.That(thermal.SurfaceTemperatureTickSequence, Is.EqualTo(5));
                var move = manager.GeodesicMovementPerformance;
                var work = manager.GeodesicPerformanceWork;
                Array.Sort(frames);
                csv.WriteLine(FormattableString.Invariant($"{size},{packed.Count},{mode},{frames.Length},{manager.SimulationTimeSeconds:R},{real:R},{cpu},{resourceTime},{thermalTime},{allocated},{frames[149]:R},{frames[284]:R},{frames[299]:R},{resource.CompletedTransportTicks},{thermal.SurfaceTemperatureTickSequence},{move.PassiveHorizontal.ProcessedInputs},{move.ActiveSteps},{work.Births},{work.Deaths},{hash}"));
                csv.Flush();
                string receipt = $"{hash}/{move.PassiveHorizontal.ProcessedInputs}/{move.ActiveSteps}/{work.Births}/{work.Deaths}";
                if (reference == null) reference = receipt;
                else Assert.That(receipt, Is.EqualTo(reference), $"Fixed-work endpoint {size}");
                DetachObservers();
                resource.enabled = thermal.enabled = true;
                ReturnToMenu();
                yield return null;
            }
        }
    }

    private static Action UpdateAction(object target) =>
        (Action)Delegate.CreateDelegate(typeof(Action), target, target.GetType().GetMethod("Update", Fields));

    private static ProfilerRecorder CreateRecorder(ProfilerCategory category, string label, int frames) =>
        ProfilerRecorder.StartNew(category, label, frames + 4,
            ProfilerRecorderOptions.SumAllSamplesInFrame | ProfilerRecorderOptions.WrapAroundWhenCapacityReached);

    private static long SumRecorder(ProfilerRecorder recorder, int expectedCount = -1)
    {
        var samples = new List<ProfilerRecorderSample>();
        recorder.CopyTo(samples);
        if (expectedCount >= 0)
            Assert.That(samples.Sum(sample => sample.Count), Is.EqualTo(expectedCount), "Measured marker sample count");
        return samples.Sum(sample => sample.Value);
    }

    [UnityTest]
    public IEnumerator CrossContextPrecisionProbe()
    {
        RequireMode("probe");
        yield return LoadScene();
        foreach (GeodesicThermalModel model in Enum.GetValues(typeof(GeodesicThermalModel)))
        {
            bool approximate = model == GeodesicThermalModel.ApproximateEcologicalProfiles;
            yield return StartWorld(model, GeodesicSchedulingMode.AuthoritativeStep, mixed: true, subdivision: 2);
            StageBiology(approximate);
            string label = approximate ? "approximate" : "implicit";
            using var log = new StreamWriter(Path.Combine(output, label + "-operands.csv"));
            using var thermalLog = new StreamWriter(Path.Combine(output, label + "-thermal-operands.csv"));
            log.WriteLine("step,time,cell,orbit_offset_bits,orbit_angle_bits,declination_bits,local_normal,world_normal,initial_forward,axis,rotation,sun,light_bits,live_hash,full_hash,photo_request");
            thermalLog.WriteLine("step,midpoint,tick_sun,surface_values,target_values,ocean_values");
            stepObserver = _ =>
            {
                if (manager.SimulationStepCount < 1 || manager.SimulationStepCount > 265) return;
                double time = manager.SimulationTimeSeconds;
                float angle = (float)sun.GetOrbitAngleDegreesAtSimulationTime(time);
                Vector3 axis = (Vector3)typeof(SunSkyRotator).GetMethod("GetOrbitAxis", Fields).Invoke(sun, null);
                float declination = (float)typeof(SunSkyRotator).GetMethod("GetSeasonalDeclinationDegrees", Fields, null,
                    new[] {typeof(float)}, null).Invoke(sun, new object[] {angle});
                Quaternion rotation = Quaternion.AngleAxis(angle, axis);
                Vector3 normal = resource.SourceGrid.SourceTopology.CellDirections[lightCell];
                Vector3 worldNormal = thermal.transform.TransformDirection(normal).normalized;
                thermal.TryGetSimulationTimeSun(time, out Vector3 direction);
                float light = thermal.GetCellInsolationCosineInDirection(lightCell, direction);
                int step = manager.SimulationStepCount;
                if (step == (approximate ? 252 : 158) || step == (approximate ? 251 : 157))
                    WriteAuthorityOperands(Path.Combine(output, $"{label}-state-{step}.csv"));
                if (step is >= 156 and <= 160 or >= 250 and <= 254)
                {
                    double midpoint = thermal.ThermalIntegrationCursorTime - thermal.ActiveUpdateIntervalSeconds * .5d;
                    Vector3 tickSun = sun.GetPlanetToSunDirectionWorldAtSimulationTime(midpoint);
                    string surface = string.Join("/", Read<float[]>(thermal, "surfaceTemperatureKelvinByCell").Select(FloatBits));
                    string targets = string.Join("/", Read<float[]>(thermal, "targetTemperatureKelvinByCell").Select(FloatBits));
                    string layers = string.Join("/", Read<float[]>(ocean, "subsurfaceTemperatureKelvinByNode").Select(FloatBits));
                    thermalLog.WriteLine(FormattableString.Invariant($"{step},{midpoint:R},{VectorBits(tickSun)},{surface},{targets},{layers}"));
                }
                Array requests = Read<Array>(biology, "requests");
                var photo = new List<string>();
                for (int i = 0; i < Math.Min(packed.Count, requests.Length); i++)
                {
                    object request = requests.GetValue(i);
                    if (Read<int>(request, "Cell") != lightCell ||
                        Read<MetabolismType>(request, "Metabolism") != MetabolismType.Photosynthesis) continue;
                    photo.Add($"{i}/{Read<int>(request, "Node")}/{DoubleBits(Read<double>(request, "NeedA"))}/{DoubleBits(Read<double>(request, "Desired"))}/{DoubleBits(Read<double>(request, "Actual"))}");
                }
                log.WriteLine(FormattableString.Invariant(
                    $"{manager.SimulationStepCount},{time:R},{lightCell},{DoubleBits(Read<double>(sun, "orbitAngleOffsetDegrees"))},{FloatBits(angle)},{FloatBits(declination)},{VectorBits(normal)},{VectorBits(worldNormal)},{VectorBits(Read<Vector3>(sun, "initialOrbitForward"))},{VectorBits(axis)},{VectorBits(new Vector3(rotation.x, rotation.y, rotation.z))}/{FloatBits(rotation.w)},{VectorBits(direction)},{FloatBits(light)},{AuthorityHash(false)},{AuthorityHash(true)},{string.Join(";", photo)}"));
            };
            clock.GeodesicStepCompleted += stepObserver;
            manager.SetSimulationTiming(5);
            Set(clock, "discardNextFrameDelta", false);
            for (int i = 0; i < 53; i++) yield return null;
            Assert.That(manager.SimulationStepCount, Is.EqualTo(265));
            ReturnToMenu();
            yield return null;
        }
    }

    private void WriteAuthorityOperands(string path)
    {
        using var output = new StreamWriter(path);
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        output.WriteLine("operand,bits");
        void Record(string label, object value)
        {
            stream.Position = 0;
            stream.SetLength(0);
            GeodesicAuthorityDigest.WriteValue(writer, value);
            writer.Flush();
            output.WriteLine($"{label},{BitConverter.ToString(stream.GetBuffer(), 0, (int)stream.Length)}");
        }
        void RecordArray(string label, Array values, int count)
        {
            for (int i = 0; i < count; i++) Record($"{label}[{i}]", values.GetValue(i));
        }

        Record("population.count", packed.Count);
        foreach (FieldInfo field in GeodesicAuthorityDigest.PackedArrays)
            RecordArray("population." + field.Name, GeodesicAuthorityDigest.LiveValues(field, packed).Cast<object>().ToArray(), packed.Count);
        var concentrations = Read<double[]>(resource, "concentrationsByResourceThenNode");
        RecordArray("resource.concentration", concentrations, concentrations.Length);
        Record("atmosphere.inventory", Read<object>(atmosphere, "inventory"));
        foreach (string field in new[] {"inventories","produced","deposited","downward"})
            Record("particles." + field, Read<object>(resource.SuspendedMinerals, field));
        foreach (string field in new[] {"elementalSulfurS0ByCell","oxidizedIronFe3ByCell","ironSulphideFeSByCell"})
            Record("sediment." + field, Read<object>(planet.GetComponent<GeodesicOceanSedimentField>(), field));
        foreach (string field in new[] {"births","deaths","fermentationAllowed","passiveMovementTime","passiveKinematicsAccumulator","reactionAccumulator"})
            Record("biology." + field, Read<object>(biology, field));
        var requests = Read<Array>(biology, "requests");
        for (int i = 0; i < requests.Length; i++)
        {
            object request = requests.GetValue(i);
            foreach (var field in request.GetType().GetFields(Fields))
                Record($"request[{i}].{field.Name}", field.GetValue(request));
        }
    }

    private static string FloatBits(float value) => BitConverter.SingleToInt32Bits(value).ToString("X8");
    private static string DoubleBits(double value) => BitConverter.DoubleToInt64Bits(value).ToString("X16");
    private static string VectorBits(Vector3 value) =>
        $"{FloatBits(value.x)}/{FloatBits(value.y)}/{FloatBits(value.z)}";

    [UnityTearDown]
    public IEnumerator Cleanup()
    {
        if (!haveSavedGlobals) yield break;
        RenderPipelineManager.endCameraRendering -= CameraRendered;
        if (startup != null && manager != null && menuConfiguration != null) ReturnToMenu();
        if (previousScene.IsValid() && previousScene.isLoaded) SceneManager.SetActiveScene(previousScene);
        if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
        UnityEngine.Random.state = previousRandom;
        DiagnosticId.SetValue(null, previousId);
    }

    private void RequireMode(string mode)
    {
        if (Environment.GetEnvironmentVariable("SIMULAVIT_P23_MODE") != mode)
            Assert.Ignore("Use the P2.3 validation launcher.");
        string directory = Environment.GetEnvironmentVariable("SIMULAVIT_TEST_OUTPUT");
        output = Path.Combine(string.IsNullOrEmpty(directory) ? Application.temporaryCachePath : directory,
            HasGraphics ? (Application.isEditor ? "p23-editor" : "p23-player") : "p23-null");
        Directory.CreateDirectory(output);
        UnityEngine.Debug.Log($"P23_ARTIFACT_PATH={output}");
    }

    private IEnumerator LoadScene()
    {
        previousScene = SceneManager.GetActiveScene();
        previousRandom = UnityEngine.Random.state;
        previousId = (long)DiagnosticId.GetValue(null);
        haveSavedGlobals = true;
        Assert.That(SceneManager.GetSceneByPath(ScenePath).isLoaded, Is.False);
        SceneManager.sceneLoaded += OnLoaded;
        try { yield return SceneManager.LoadSceneAsync(ScenePath, LoadSceneMode.Additive); }
        finally { SceneManager.sceneLoaded -= OnLoaded; }
        startup = Find<SimulationStartupController>();
        manager = Find<ReplicatorManager>();
        planet = Find<PlanetGenerator>();
        clock = manager.GetComponent<ReplicatorSimulationPipeline>();
        sun = Find<SunSkyRotator>();
        camera = Find<Camera>();
        resource = planet.GetComponent<GeodesicOceanResourceField>();
        thermal = planet.GetComponent<GeodesicSurfaceTemperatureField>();
        ocean = planet.GetComponent<GeodesicOceanTemperatureField>();
        atmosphere = planet.GetComponent<GeodesicAtmosphereField>();
        chemistry = planet.GetComponent<GeodesicAbioticChemistry>();
        var timer = Stopwatch.StartNew();
        while (!startup.HasEnteredStartupMenu)
        {
            Assert.That(timer.Elapsed.TotalSeconds, Is.LessThan(30));
            yield return null;
        }
        menuConfiguration = startup.CurrentConfig;
        previousAutosave = Read<bool>(startup, "saveStartupConfigOnStart");
        Assert.That(sun.replicatorManager, Is.EqualTo(manager));
        RenderPipelineManager.endCameraRendering += CameraRendered;
    }

    private void OnLoaded(Scene loaded, LoadSceneMode mode)
    {
        if (loaded.path != ScenePath) return;
        scene = loaded;
        SceneManager.SetActiveScene(scene);
        var music = Find<RandomMusicPlayer>();
        if (music != null) music.enabled = false;
    }

    private T Find<T>() where T : Component => scene.GetRootGameObjects()
        .Select(root => root.GetComponentInChildren<T>(true)).FirstOrDefault(component => component != null);

    private void CameraRendered(ScriptableRenderContext context, Camera observed)
    {
        if (observed != camera || previousCameraFrame == Time.frameCount) return;
        previousCameraFrame = Time.frameCount;
        cameraFrames++;
    }

    private IEnumerator StartWorld(GeodesicThermalModel model, GeodesicSchedulingMode? mode, bool mixed,
        int subdivision, PlanetGridType gridType = PlanetGridType.GeodesicIcosphere, bool useBenchmarkStep = true,
        float biologicalStep = ClockStep, int seed = 283, bool additionalMetabolisms = false,
        float? populationLogInterval = null)
    {
        UnityEngine.Random.InitState(seed);
        DiagnosticId.SetValue(null, 0L);
        if (mode.HasValue) manager.SelectGeodesicScheduling(mode.Value);
        planet.geodesicRenderSubdivisionLevel = subdivision;
        planet.geodesicColliderSubdivisionLevel = subdivision;
        planet.geodesicOceanRenderSubdivisionLevel = subdivision;
        Set(thermal, "thermalModel", model);
        Set(thermal, "maximumThermalTicksPerFrame", 64);
        Set(resource, "maximumTransportTicksPerFrame", 64);
        var config = startup.SceneStartupDefaults;
        config.planetSeed = seed;
        config.useRandomSeed = false;
        config.gridType = gridType;
        config.geodesicSubdivisionLevel = subdivision;
        config.geodesicBiologicalStepSeconds = biologicalStep;
        if (populationLogInterval.HasValue)
            config.populationTelemetryIntervalSimSeconds = populationLogInterval.Value;
        config.cubeSphereResolution = 8;
        config.geodesicSeaLevelControlMode = GeodesicSeaLevelControlMode.OceanWorld;
        config.geodesicOceanWorldMinimumDepth = .3f;
        config.enableGeodesicRivers = false;
        config.excludeSmallDisconnectedSeas = false;
        config.dayLengthSeconds = 480f;
        config.initialCO2 = .1f;
        config.initialO2 = 0f;
        config.initialCH4 = 0f;
        config.initialDissolvedFe2Plus = .02f;
        config.geodesicVentH2SPhysicalPerSecond = config.geodesicVentFe2PhysicalPerSecond = 0f;
        config.airSeaExchangeHalfLifeSeconds = 300f;
        config.initialSpawnCount = mixed ? 6 : 0;
        config.biology.geodesicPhotosyntheticFounderCount = mixed ? 4 : 0;
        config.biology.geodesicSaprotrophFounderCount = 0;
        config.biology.geodesicMethanogenFounderCount = config.biology.geodesicMethanotrophFounderCount = 0;
        config.biology.geodesicPredation.founderCount = 0;
        config.biology.geodesicAvailability = new GeodesicBiologyAvailability
        {
            metabolismMask = (1 << (int)MetabolismType.Hydrogenotrophy) |
                (mixed ? (1 << (int)MetabolismType.Photosynthesis) | (1 << (int)MetabolismType.Fermentation) : 0),
            locomotionMask = GeodesicBiologyAvailability.AllLocomotions
        };
        if (additionalMetabolisms)
        {
            config.biology.geodesicAvailability.metabolismMask |= (1 << (int)MetabolismType.Methanogenesis) |
                (1 << (int)MetabolismType.Saprotrophy) | (1 << (int)MetabolismType.Predation);
            config.biology.geodesicPredation.collectDiagnostics = true;
        }
        config.geodesicBiologySpawnDelaySeconds = 0f;
        config.geodesicFounderEmergenceMode = mixed ? GeodesicFounderEmergenceMode.Gradual : GeodesicFounderEmergenceMode.Batch;
        config.geodesicFounderMeanIntervalSeconds = 1f;
        config.geodesicFounderOngoingEmergence = false;
        config.enablePerformanceRecording = false;
        Set(startup, "saveStartupConfigOnStart", false);
        Call(startup, "ApplyLoadedStartupConfig", config);
        manager.enableRendering = HasGraphics;
        manager.showSimulationHud = false;
        startup.StartSimulationPaused();
        var timer = Stopwatch.StartNew();
        while (!startup.StartupComplete)
        {
            Assert.That(startup.GenerationFailed, Is.False);
            Assert.That(timer.Elapsed.TotalSeconds, Is.LessThan(100), "PlanetScene startup");
            yield return null;
        }
        Assert.That(manager.SimulationStepCount, Is.Zero);
        Assert.That(manager.hydrogenToFermentationMutationChance, Is.EqualTo(.02f));
        clock.UseBenchmarkFixedStep = useBenchmarkStep;
        biology = Read<GeodesicBiologyRuntime>(manager, "geodesicBiology");
        packed = Read<ReplicatorPopulationState>(manager, "populationState");
        agents = Read<List<Replicator>>(manager, "agents");
        if (gridType == PlanetGridType.GeodesicIcosphere)
        {
            Assert.That(manager.IsInitializedForSimulation && thermal.ActiveThermalModel == model, Is.True);
            Assert.That(clock.OwnsGeodesicEnvironment, Is.EqualTo(manager.GeodesicScheduling != GeodesicSchedulingMode.LegacyFrame));
            if (mixed)
                Assert.That(agents.Count(a => a.metabolism == MetabolismType.Photosynthesis), Is.EqualTo(4), "Production startup founder selection");
        }
        if (!HasGraphics)
        {
            if (camera != null) camera.enabled = false;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var component in root.GetComponentsInChildren<Behaviour>(true))
                    if (component is GeodesicOceanFe2Visual or GeodesicOceanSedimentVisual or VentVisualizer or
                        UnderwaterVolumeController or SimulationSpeedController or PlanetCellInspectorController or GeodesicCellPicker)
                        component.enabled = false;
        }
    }

    private int lightCell;
    private double iron, sulfur;
    private void StageBiology(bool dawn)
    {
        var grid = resource.SourceGrid;
        int cell = -1, bottom = -1;
        for (int i = 0; i < resource.CompactOutletCount; i++)
            if (resource.TryGetVentInjectionHabitat(i, out var outlet, out int c, out int layer) &&
                outlet.Habitat == GeodesicVentHabitat.Submarine && layer >= 1)
            {
                if (cell < 0) { cell = c; bottom = layer; }
                resource.TrySetConcentration(c, layer, GeodesicOceanResource.H2, .08f);
            }
        Assert.That(cell, Is.GreaterThanOrEqualTo(0), "Seed 283 submarine vent habitat");
        int layerForCompetition = bottom - 1;
        Assert.That(resource.TryAddInventory(cell, layerForCompetition, GeodesicOceanResource.H2, .003d), Is.True);
        Assert.That(resource.TryAddInventory(cell, layerForCompetition, GeodesicOceanResource.H2S, .001d), Is.True);
        AddAgent(cell, layerForCompetition, LocomotionType.Amoeboid, MetabolismType.Hydrogenotrophy, .11f, .8f, .2f, offset: .18f);
        AddAgent(cell, layerForCompetition, LocomotionType.PassiveDrift, MetabolismType.Hydrogenotrophy, .21f, .35f, .001f, offset: .19f);
        AddAgent(cell, layerForCompetition, LocomotionType.Anchored, MetabolismType.Hydrogenotrophy, .31f, .001f, 0f, age: 119.99f);
        lightCell = Enumerable.Range(0, grid.CellCount).First(i => i != cell && grid.IsNodeActive(i, 0)
            && Mathf.Abs(grid.SourceTopology.CellDirections[i].y) < .5f);
        AddAgent(lightCell, 0, LocomotionType.Anchored, MetabolismType.Photosynthesis, .41f, .1f, 0f);
        resource.TrySetConcentration(lightCell, 0, GeodesicOceanResource.O2, .03f);
        Set(biology, "fermentationMutationRandom", FirstSuccessStream(manager.metabolismMutationChance, manager.hydrogenToFermentationMutationChance));
        iron = Mineral(true);
        sulfur = Mineral(false);
        StageHorizon(dawn);
    }

    private void StageHorizon(bool dawn)
    {
        Vector3 normal = planet.transform.TransformDirection(resource.SourceGrid.SourceTopology.CellDirections[lightCell]).normalized;
        double lo = 0d, hi = 0d;
        float previous = Vector3.Dot(normal, sun.GetPlanetToSunDirectionWorldAtSimulationTime(0d));
        for (int t = 1; t <= 480; t++)
        {
            float next = Vector3.Dot(normal, sun.GetPlanetToSunDirectionWorldAtSimulationTime(t));
            if (dawn ? previous <= 0f && next > 0f : previous >= 0f && next < 0f) { lo = t - 1; hi = t; break; }
            previous = next;
        }
        Assert.That(hi, Is.GreaterThan(0), "Horizon crossing within a configured day");
        for (int i = 0; i < 16; i++)
        {
            double mid = (lo + hi) / 2d;
            float dot = Vector3.Dot(normal, sun.GetPlanetToSunDirectionWorldAtSimulationTime(mid));
            if (dawn ? dot <= 0f : dot >= 0f) lo = mid; else hi = mid;
        }
        var snapshot = sun.CaptureSnapshot();
        snapshot.preciseOrbitOffsetAvailable = false;
        snapshot.accumulatedOrbitAngle = (float)sun.GetOrbitAngleDegreesAtSimulationTime(hi - .133d);
        sun.ApplySnapshot(snapshot, clock.CaptureClockSnapshot());
    }

    private void AddAgent(int cell, int layer, LocomotionType motion, MetabolismType metabolism,
        float seed, float energy, float store, float age = 0f, float offset = 0f)
    {
        var grid = resource.SourceGrid;
        Vector3 normal = grid.SourceTopology.CellDirections[cell];
        Vector3 tangent = Vector3.Cross(normal, Vector3.up).normalized;
        float radius = grid.LayerCenterRadius[grid.GetNodeIndex(cell, layer)];
        Vector3 pos = planet.transform.TransformPoint((normal + offset / radius * tangent).normalized * radius);
        var agent = new Replicator(pos, Quaternion.identity, 120f, Color.white, default, seed, metabolism, motion);
        GeodesicBiologyRuntime.InitializeFounderBiologicalState(agent, cell, layer, new Vector2(273f, 375f), 35f, energy, age, .002f);
        agent.organicCStore = store;
        agents.Add(agent);
        packed.AddAgentFromReplicatorData(agent);
    }

    private static System.Random FirstSuccessStream(float outer, float inner)
    {
        for (int seed = 0; seed < 100000; seed++)
        {
            var random = new System.Random(seed);
            if (random.NextDouble() < outer && random.NextDouble() < inner) return new System.Random(seed);
        }
        throw new InvalidOperationException("No deterministic fermentation stream found for the saved rates.");
    }

    private IEnumerator TraceWorld(List<string> rows, int batch, bool control,
        Func<int, int, (float delta, int speed)> demand = null, string operands = null)
    {
        using var sample = operands == null ? null : new StreamWriter(Path.Combine(output, operands + "-clock-operands.csv"));
        sample?.WriteLine("step,time,angle,sun,light,resource_cursor,thermal_cursor,midpoint_sun,requests");
        int coincident = 0, thermalEvents = 0;
        double interval = thermal.ActiveUpdateIntervalSeconds;
        thermalObserver = _ =>
        {
            thermalEvents++;
            double deadline = thermal.ThermalIntegrationCursorTime + interval;
            if (Math.Abs(deadline / resource.TransportIntervalSeconds - Math.Round(deadline / resource.TransportIntervalSeconds)) < 1e-8d)
            {
                coincident++;
                Assert.That(resource.ResourceIntegrationCursorTime, Is.EqualTo(deadline), "Resource is published before thermal at the tie");
            }
        };
        thermal.SurfaceTemperatureTickCommitted += thermalObserver;
        rows.Add("initial," + AuthorityHash(true));
        stepObserver = h =>
        {
            Assert.That(h, Is.EqualTo(1f / 30f));
            var motion = manager.GeodesicMovementPerformance;
            var lifecycle = manager.GeodesicPerformanceWork;
            Assert.That(thermal.TryGetSimulationTimeSun(manager.SimulationTimeSeconds, out Vector3 direction), Is.True);
            float light = thermal.GetCellInsolationCosineInDirection(lightCell, direction);
            if (sample != null) RecordClockOperands(sample, direction, light);
            rows.Add(FormattableString.Invariant(
                $"{manager.SimulationStepCount},{manager.SimulationTimeSeconds:R},{resource.ResourceIntegrationCursorTime:R},{thermal.ThermalIntegrationCursorTime:R},{resource.CompletedTransportTicks},{thermal.SurfaceTemperatureTickSequence},{light:R},{motion.Senses},{motion.IntegrationSteps},{lifecycle.Births},{lifecycle.Deaths},{Read<long>(biology, "fermentationAllowed")},{Read<long>(biology, "emergenceSuccesses")},{AuthorityHash(true)}"));
        };
        clock.GeodesicStepCompleted += stepObserver;
        Set(clock, "discardNextFrameDelta", false);
        if (demand != null)
        {
            manager.enabled = false;
            clock.UseBenchmarkFixedStep = false;
        }
        try
        {
            for (int step = 0, frame = 0; step < 600; frame++)
            {
                if (demand != null)
                {
                    (float delta, int speed) = demand(frame, 600 - step);
                    manager.SetSimulationTiming(speed);
                    clock.RunFrame(delta);
                    step += clock.SimulationStepsExecutedThisFrame;
                    Assert.That(frame, Is.LessThan(1200), "Bounded demand replay");
                    yield return null;
                    continue;
                }
                if (control && step == 300)
                {
                    manager.SetSimulationTiming(0);
                    double before = manager.SimulationTimeSeconds;
                    Call(clock, "OnApplicationFocus", false);
                    yield return null;
                    Call(clock, "OnApplicationFocus", true);
                    yield return null;
                    Assert.That(manager.SimulationTimeSeconds, Is.EqualTo(before));
                    manager.SetSimulationTiming(20);
                    yield return null;
                    Assert.That(manager.SimulationStepCount, Is.EqualTo(300), "Focus-resume frame is discarded");
                    batch = 20;
                }
                manager.SetSimulationTiming(batch);
                yield return null;
                step += batch;
                Assert.That(manager.SimulationStepCount, Is.EqualTo(step));
            }
        }
        finally
        {
            manager.SetSimulationTiming(0);
            if (demand != null) manager.enabled = true;
            DetachObservers();
        }
        yield return null;
        Assert.That(resource.CompletedTransportTicks, Is.EqualTo(4));
        Assert.That(thermalEvents, Is.EqualTo(thermal.SurfaceTemperatureTickSequence));
        Assert.That(coincident, Is.GreaterThan(0));
        Assert.That(thermal.SurfaceTemperatureTickSequence, Is.EqualTo((long)Math.Floor((manager.SimulationTimeSeconds + 1e-9d) / interval)));
        Assert.That(Read<int>(ocean, "duplicateOrStaleCallbackCount"), Is.Zero);
        Assert.That(chemistry.ChemistryTicks, Is.EqualTo(4));
        Assert.That(rows.Count, Is.EqualTo(601));
    }

    private void DetachObservers()
    {
        if (stepObserver != null) clock.GeodesicStepCompleted -= stepObserver;
        if (thermalObserver != null) thermal.SurfaceTemperatureTickCommitted -= thermalObserver;
        stepObserver = thermalObserver = null;
    }

    private void ReturnToMenu()
    {
        DetachObservers();
        startup.ExitToMainMenu();
        Set(startup, "currentConfig", menuConfiguration);
        Set(startup, "saveStartupConfigOnStart", previousAutosave);
        clock.UseBenchmarkFixedStep = false;
        Assert.That(clock.OwnsGeodesicEnvironment, Is.False);
        Assert.That(resource.UsesStepPublication || thermal.UsesStepPublication, Is.False);
    }

    private void WriteTrace(string name, List<string> rows)
    {
        File.WriteAllLines(Path.Combine(output, name + ".csv"), new[] {
            "step,time,resource_cursor,thermal_cursor,resource_ticks,thermal_ticks,light,senses,integrations,births,deaths,fermentation,founders,hash"
        }.Concat(rows));
    }

    private static void AssertExact(List<string> expected, List<string> actual, string label)
    {
        Assert.That(actual.Count, Is.EqualTo(expected.Count), label);
        for (int i = 0; i < expected.Count; i++)
            if (expected[i] != actual[i]) Assert.Fail($"{label}, first differing phase {i}: expected {expected[i]}, observed {actual[i]}");
    }

    private string AuthorityHash(bool includeRequests) => GeodesicAuthorityDigest.Compute(packed, agents, biology,
        resource, thermal, ocean, atmosphere, planet, includeRequests);

    private double Mineral(bool isIron)
    {
        var grid = resource.SourceGrid;
        var sediment = planet.GetComponent<GeodesicOceanSedimentField>();
        double total = isIron ? 0d : atmosphere.GetInventory(GeodesicAtmosphericGas.H2S);
        for (int cell = 0; cell < grid.CellCount; cell++)
        {
            total += sediment.GetIronSulphideInventory(cell) + (isIron
                ? sediment.GetOxidizedIronInventory(cell) : sediment.GetElementalSulfurInventory(cell));
            for (int layer = 0; layer < grid.ActiveLayerCountByCell[cell]; layer++)
            {
                total += resource.GetNodeInventory(cell, layer, isIron ? GeodesicOceanResource.Fe2 : GeodesicOceanResource.H2S);
                total += resource.SuspendedMinerals.GetInventory(cell, layer, isIron ? GeodesicSuspendedMineral.Fe3 : GeodesicSuspendedMineral.S0)
                    + resource.SuspendedMinerals.GetInventory(cell, layer, GeodesicSuspendedMineral.FeS);
            }
        }
        return total;
    }

    private void ValidateStocks()
    {
        double ironResidual = Mineral(true) - iron, sulfurResidual = Mineral(false) - sulfur;
        Assert.That(ironResidual, Is.EqualTo(0d).Within(Math.Max(1e-10d, Math.Abs(iron) * 1e-11d)));
        Assert.That(sulfurResidual, Is.EqualTo(0d).Within(Math.Max(1e-10d, Math.Abs(sulfur) * 1e-11d)));
        Assert.That(Read<double[]>(resource, "concentrationsByResourceThenNode").All(value => double.IsFinite(value) && value >= 0d), Is.True);
        var grid = resource.SourceGrid;
        int anoxic = Enumerable.Range(0, grid.CellCount).Count(cell =>
            grid.GetBottomLayerIndex(cell) >= 1 &&
            resource.TryGetConcentration(cell, grid.GetBottomLayerIndex(cell), GeodesicOceanResource.O2, out float value) && value <= 1e-6f);
        Assert.That(anoxic, Is.GreaterThan(0));
        TestContext.WriteLine(FormattableString.Invariant($"ironResidual={ironResidual:R} sulfurResidual={sulfurResidual:R} anoxicBottom={anoxic}"));
    }

    private static T Read<T>(object instance, string name) =>
        (T)instance.GetType().GetField(name, Fields).GetValue(instance);
    private static void Set(object instance, string name, object value) =>
        instance.GetType().GetField(name, Fields).SetValue(instance, value);
    private static void Call(object instance, string name, params object[] arguments) =>
        instance.GetType().GetMethod(name, Fields).Invoke(instance, arguments);
}
