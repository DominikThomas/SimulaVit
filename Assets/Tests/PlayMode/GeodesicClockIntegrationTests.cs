using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;

public sealed partial class GeodesicStepSchedulingTests
{
    private const float ClockStep = ReplicatorSimulationPipeline.BenchmarkStepSeconds;

    [UnityTest, Timeout(90000)]
    public IEnumerator ActivatedDefaultAndLegacyRollback()
    {
        yield return LoadScene();
        yield return StartWorld(GeodesicThermalModel.ApproximateEcologicalProfiles, null, true, 2, useBenchmarkStep: false);
        Assert.That(manager.GeodesicScheduling, Is.EqualTo(GeodesicSchedulingMode.FixedDemand));
        Assert.That(packed.PreciseDeadlines, Is.True);
        Assert.That(packed.PreciseDeadlines, Is.True);
        Assert.That(clock.FixedStepBudgetOverrideMilliseconds, Is.Null);
        Assert.That(resource.UsesStepPublication && thermal.UsesStepPublication, Is.True);

        int fixedSteps = 0;
        bool resourceFirst = false;
        stepObserver = step =>
        {
            Assert.That(step, Is.EqualTo(ClockStep));
            fixedSteps++;
        };
        thermalObserver = _ =>
        {
            double deadline = thermal.ThermalIntegrationCursorTime + thermal.ActiveUpdateIntervalSeconds;
            if (deadline != 10d) return;
            Assert.That(resource.ResourceIntegrationCursorTime, Is.EqualTo(deadline));
            resourceFirst = true;
        };
        clock.GeodesicStepCompleted += stepObserver;
        thermal.SurfaceTemperatureTickCommitted += thermalObserver;
        yield return AdvanceThroughNativeFrames(10d);
        Assert.That(fixedSteps, Is.EqualTo(manager.SimulationStepCount));
        Assert.That(resourceFirst, Is.True, "Resource publication precedes the tied thermal tick");
        Assert.That(Read<int>(ocean, "duplicateOrStaleCallbackCount"), Is.Zero);

        var clockSnapshot = clock.CaptureClockSnapshot();
        var sunSnapshot = sun.CaptureSnapshot();
        Assert.That(sunSnapshot.preciseOrbitOffsetAvailable, Is.True);
        string direction = VectorBits(sun.GetPlanetToSunDirectionWorldAtSimulationTime(clockSnapshot.simulationTimeSeconds));
        Assert.That(sun.ApplySnapshot(sunSnapshot, clockSnapshot), Is.True);
        Assert.That(VectorBits(sun.GetPlanetToSunDirectionWorldAtSimulationTime(clockSnapshot.simulationTimeSeconds)),
            Is.EqualTo(direction));
        TestContext.WriteLine(FormattableString.Invariant(
            $"Default={manager.GeodesicScheduling}, h={ClockStep:R}, steps={fixedSteps}, resource={resource.CompletedTransportTicks}, thermal={thermal.SurfaceTemperatureTickSequence}, preciseSolarRestore=True"));
        ReturnToMenu();
        Assert.That(packed.PreciseDeadlines, Is.False);
        Assert.That(clock.ResidualWallDemandSeconds, Is.Zero);
        Assert.That(clock.AbandonedWallDemandSeconds, Is.Zero);
        yield return null;

        yield return StartWorld(GeodesicThermalModel.ApproximateEcologicalProfiles, GeodesicSchedulingMode.LegacyFrame, false, 2,
            useBenchmarkStep: false);
        Assert.That(manager.GeodesicScheduling, Is.EqualTo(GeodesicSchedulingMode.LegacyFrame));
        Assert.That(resource.UsesStepPublication || thermal.UsesStepPublication, Is.False);
        Assert.That(packed.PreciseDeadlines, Is.False);
        Assert.That(sun.CaptureSnapshot().preciseOrbitOffsetAvailable, Is.False);
        yield return AdvanceThroughNativeFrames(5.1d);
        Assert.That(resource.CompletedTransportTicks, Is.GreaterThanOrEqualTo(1));
        Assert.That(thermal.SurfaceTemperatureTickSequence, Is.GreaterThanOrEqualTo(2));
        Assert.That(clock.AbandonedWallDemandSeconds, Is.Zero);
        TestContext.WriteLine(FormattableString.Invariant(
            $"Rollback={manager.GeodesicScheduling}, steps={manager.SimulationStepCount}, resource={resource.CompletedTransportTicks}, thermal={thermal.SurfaceTemperatureTickSequence}, graphics={SystemInfo.graphicsDeviceType}, cameraFrames={cameraFrames}"));
        if (HasGraphics && !Application.isEditor) Assert.That(cameraFrames, Is.GreaterThan(0));
    }

    private IEnumerator AdvanceThroughNativeFrames(double target)
    {
        var timeout = Stopwatch.StartNew();
        manager.SetSimulationTiming(20);
        while (manager.SimulationTimeSeconds < target)
        {
            Assert.That(timeout.Elapsed.TotalSeconds, Is.LessThan(20d), "PlanetScene clock advances on native frames");
            yield return null;
            Assert.That(clock.SimulationStepsExecutedThisFrame, Is.LessThanOrEqualTo(100));
        }
        manager.SetSimulationTiming(0);
        yield return null;
    }

    private void RequireIntegratedValidation()
    {
        if (Environment.GetEnvironmentVariable("SIMULAVIT_P25") != "1")
            Assert.Ignore("Use the P2.5 validation launcher.");
        string directory = Environment.GetEnvironmentVariable("SIMULAVIT_TEST_OUTPUT");
        output = Path.Combine(string.IsNullOrEmpty(directory) ? Application.temporaryCachePath : directory, "p25");
        Directory.CreateDirectory(output);
    }

    [UnityTest, Timeout(740000)]
    public IEnumerator IntegratedPlanetSceneMatrix()
    {
        RequireIntegratedValidation();
        yield return GroupingMatrix(GeodesicSchedulingMode.FixedDemand);
    }

    private IEnumerator DemandMatrix(GeodesicThermalModel model, string label, List<string> baseline)
    {
        foreach (string profile in new[] { "30hz", "60hz", "120hz", "irregular", "overload", "budget" })
        {
            if (label == "implicit" && (profile == "60hz" || profile == "overload")) continue;
            yield return StartWorld(model, GeodesicSchedulingMode.FixedDemand, true, 2);
            StageBiology(label == "approximate");
            clock.FixedStepBudgetOverrideMilliseconds = profile == "budget" ? 0.001d : 0d;
            if (profile == "120hz") manager.enableRendering = false;
            if (profile == "irregular") sun.enabled = false;
            (float delta, int speed) Plan(int frame, int remaining) => profile switch
            {
                "60hz" => (ClockStep / 2f, 20),
                "120hz" => (ClockStep / 4f, 20),
                "irregular" => (ClockStep / 4f * new[] { 1, 3, 7, 9 }[frame % 4], 20),
                "overload" => (2.5f * ClockStep, 100),
                "budget" => (ClockStep, Math.Min(remaining, 20)),
                _ => (ClockStep, 20)
            };
            var trace = new List<string>(601);
            yield return TraceWorld(trace, 0, false, Plan);
            WriteTrace(label + "-demand-" + profile, trace);
            AssertExact(baseline, trace, label + "/" + profile);
            ValidateStocks();
            if (profile is "budget" or "overload")
                Assert.That(clock.AbandonedWallDemandSeconds, Is.GreaterThan(0d));
            else Assert.That(clock.AbandonedWallDemandSeconds, Is.Zero);
            TestContext.WriteLine(FormattableString.Invariant(
                $"{label}/{profile} residual={clock.ResidualWallDemandSeconds:R} abandoned={clock.AbandonedWallDemandSeconds:R}"));
            clock.FixedStepBudgetOverrideMilliseconds = null;
            sun.enabled = true;
            ReturnToMenu();
            yield return null;
        }
    }

    private void DriveClockDirectly(double budget = 0d)
    {
        manager.enabled = false;
        manager.enableRendering = false;
        clock.UseBenchmarkFixedStep = false;
        clock.FixedStepBudgetOverrideMilliseconds = budget;
        Call(clock, "OnApplicationFocus", true);
        Set(clock, "discardNextFrameDelta", false);
    }

    [UnityTest, Timeout(110000)]
    public IEnumerator IntegratedDemandLifecycleAndAdaptiveComparison()
    {
        RequireIntegratedValidation();
        yield return LoadScene();
        yield return StartWorld(GeodesicThermalModel.ApproximateEcologicalProfiles, GeodesicSchedulingMode.FixedDemand, false, 2);
        DriveClockDirectly();
        manager.SetSimulationTiming(1);
        clock.RunFrame(ClockStep / 2);
        double fraction = clock.ResidualWallDemandSeconds;
        Assert.That(fraction, Is.EqualTo((double)ClockStep / 2));
        manager.SetSimulationTiming(0);
        clock.RunFrame(30f);
        manager.SetSimulationTiming(2);
        Call(clock, "OnApplicationFocus", false);
        clock.RunFrame(30f);
        clock.RunFrame(30f);
        Call(clock, "OnApplicationFocus", true);
        clock.RunFrame(30f);
        Assert.That(clock.ResidualWallDemandSeconds, Is.EqualTo(fraction));
        Assert.That(clock.SimulationTimeSeconds, Is.Zero);
        clock.RunFrame(ClockStep / 4);
        Assert.That(manager.SimulationStepCount, Is.EqualTo(1));
        Assert.That(clock.ResidualWallDemandSeconds, Is.Zero);
        Call(clock, "OnApplicationPause", true);
        clock.RunFrame(30f);
        Call(clock, "OnApplicationPause", false);
        clock.RunFrame(30f);
        Assert.That(manager.SimulationStepCount, Is.EqualTo(1));

        Set(resource, "maximumTransportTicksPerFrame", 1);
        Set(thermal, "maximumThermalTicksPerFrame", 1);
        clock.RunFrame(ClockStep / 8);
        clock.ApplyClockSnapshot(new SimulationClockSnapshot { simulationTimeSeconds = 20d, simulationStepsPerFrame = 100 });
        Assert.That(clock.ResidualWallDemandSeconds, Is.Zero);
        clock.RunFrame(30f);
        Assert.That(thermal.SurfaceTemperatureTickSequence, Is.Zero);
        clock.FixedStepBudgetOverrideMilliseconds = .001d;
        clock.RunFrame(30f);
        Assert.That(manager.SimulationStepCount, Is.EqualTo(1));
        Assert.That(thermal.SurfaceTemperatureTickSequence, Is.EqualTo(1));
        double backlog = thermal.UnconsumedThermalRemainderSeconds;
        Assert.That(backlog, Is.GreaterThanOrEqualTo(18d));
        Assert.That(clock.AbandonedWallDemandSeconds, Is.GreaterThan(2900d));
        manager.SetSimulationTiming(1);
        for (int i = 0; i < 9; i++) clock.RunFrame(ClockStep);
        Assert.That(resource.CompletedTransportTicks, Is.EqualTo(4));
        Assert.That(thermal.SurfaceTemperatureTickSequence, Is.EqualTo(10));
        Assert.That(packed.Count, Is.Zero);
        using (var snapshot = Find<SimulationSaveLoadService>().CaptureGeodesic())
            Assert.That(snapshot.Length, Is.Positive);
        TestContext.WriteLine(FormattableString.Invariant($"retained-backlog={backlog:R}; abandoned-demand={clock.AbandonedWallDemandSeconds:R}"));
        manager.enabled = true;
        ReturnToMenu();
        Assert.That(clock.AbandonedWallDemandSeconds, Is.Zero);
        Assert.That(packed.PreciseDeadlines, Is.False);
        yield return null;

        var rows = new List<string> { "policy,h,age,steps,births,deaths,senses,integrations,fermentation,resources,thermal,hash" };
        foreach (var mode in new[] { GeodesicSchedulingMode.AuthoritativeStep, GeodesicSchedulingMode.FixedDemand })
        foreach (float delta in new[] { ClockStep, ClockStep / 2f, ClockStep / 4f })
        {
            yield return StartWorld(GeodesicThermalModel.ApproximateEcologicalProfiles, mode, true, 2);
            StageBiology(true);
            DriveClockDirectly();
            manager.SetSimulationTiming(5);
            // Equal elapsed demand and authority after two simulated seconds, without normalizing h.
            int frames = (int)Math.Round(12d * ClockStep / delta);
            for (int i = 0; i < frames; i++) clock.RunFrame(delta);
            Assert.That(manager.SimulationTimeSeconds, Is.EqualTo(60d * ClockStep));
            var motion = manager.GeodesicMovementPerformance;
            var work = manager.GeodesicPerformanceWork;
            ValidateStocks();
            rows.Add(FormattableString.Invariant($"{mode},{clock.SimulationDeltaTime:R},{manager.SimulationTimeSeconds:R},{manager.SimulationStepCount},{work.Births},{work.Deaths},{motion.Senses},{motion.IntegrationSteps},{Read<long>(biology, "fermentationAllowed")},{resource.CompletedTransportTicks},{thermal.SurfaceTemperatureTickSequence},{AuthorityHash(true)}"));
            manager.enabled = true;
            ReturnToMenu();
            yield return null;
        }
        File.WriteAllLines(Path.Combine(output, "matched-age.csv"), rows);
    }
    private static readonly double[] LongAgeSamples = { 262144d, 524288d, 1048576d, 8388608d, 16777216d };

    [UnityTest, Timeout(180000)]
    public IEnumerator IntegratedLongAgeMovement()
    {
        RequireIntegratedValidation();
        yield return LoadScene();
        var rows = new List<string> { "age,policy,step,clock,wander_deadline,vertical_deadline,wander_sequence,vertical_sequence,layer,active_pending" };
        foreach (bool precise in new[] { false, true })
        {
            yield return StartWorld(GeodesicThermalModel.ApproximateEcologicalProfiles,
                precise ? GeodesicSchedulingMode.FixedDemand : GeodesicSchedulingMode.AuthoritativeStep, false, 2);
            DriveClockDirectly();
            var grid = resource.SourceGrid;
            int cell = Enumerable.Range(0, grid.CellCount).First(i => grid.ActiveLayerCountByCell[i] >= 3);
            foreach (double age in LongAgeSamples)
            {
                while (packed.Count > 0) GeodesicBiologyRuntime.RemoveAgentAtSwapBack(packed.Count - 1, agents, packed);
                Call(biology, "SetPassiveMovementOrigin", age);
                Call(biology, "RunGeodesicMovement", ClockStep, agents, packed);
                Assert.That(MovementClock(precise), Is.EqualTo(age), "An empty runtime preserves its movement origin");
                Set(biology, "passiveKinematicsAccumulator", 0f);
                AddAgent(cell, 1, LocomotionType.PassiveDrift, MetabolismType.Hydrogenotrophy, .21f, .5f, 0f);
                AddAgent(cell, 1, LocomotionType.Amoeboid, MetabolismType.Hydrogenotrophy, .11f, .5f, 0f);
                Call(biology, "InitializeCurrentPassiveSchedules", packed, 0);
                double spawnedWander = precise ? packed.PrecisePassiveWanderDeadline[0] : packed.NextPassiveWanderUpdateTime[0];
                double spawnedVertical = precise ? packed.PrecisePassiveVerticalDeadline[0] : packed.NextPassiveVerticalDriftTime[0];
                Assert.That(spawnedWander, Is.GreaterThan(age));
                Assert.That(spawnedVertical, Is.GreaterThan(age));
                // An existing individual was already due shortly after the injected origin.
                // Retain its real vertical event stream, but bring the first deadline into the bounded window.
                if (precise) packed.PrecisePassiveVerticalDeadline[0] = age + .51d;
                else packed.NextPassiveVerticalDriftTime[0] = (float)(age + .51d);
                uint initialWander = packed.PassiveWanderSequence[0];
                uint initialVertical = packed.PassiveMovementSequence[0];
                uint expectedWander = initialWander;
                uint expectedVertical = initialVertical;
                uint seed = (uint)typeof(GeodesicBiologyRuntime).GetMethod("MovementSeedBits", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { packed.MovementSeed[0] });
                float expectedTarget = packed.PassiveTargetWanderRate[0];
                float firstInterval = 0f;
                uint firstSequence = 0;
                GeodesicBiologyRuntime.RefreshPassiveWanderTarget(ref expectedTarget, ref firstInterval, seed, ref firstSequence, 0f);
                double relativeWander = firstInterval, relativeVertical = .51d;
                for (int step = 0; step <= 360; step++)
                {
                    if (step > 0) Call(biology, "RunGeodesicMovement", ClockStep, agents, packed);
                    double elapsed = step * (double)ClockStep;
                    while (elapsed >= relativeWander)
                    {
                        float interval = 0f;
                        GeodesicBiologyRuntime.RefreshPassiveWanderTarget(ref expectedTarget, ref interval, seed, ref expectedWander, 0f);
                        relativeWander += interval;
                    }
                    while (elapsed >= relativeVertical)
                    {
                        expectedVertical++; // The direction draw precedes the interval draw.
                        relativeVertical += GeodesicBiologyRuntime.SampleVerticalInterval(seed, expectedVertical++);
                    }
                    double time = MovementClock(precise);
                    double wander = precise ? packed.PrecisePassiveWanderDeadline[0] : packed.NextPassiveWanderUpdateTime[0];
                    double vertical = precise ? packed.PrecisePassiveVerticalDeadline[0] : packed.NextPassiveVerticalDriftTime[0];
                    rows.Add(FormattableString.Invariant($"{age:R},{(precise ? "double" : "float")},{step},{time:R},{wander:R},{vertical:R},{packed.PassiveWanderSequence[0]},{packed.PassiveMovementSequence[0]},{packed.CurrentOceanLayerIndex[0]},{packed.ActiveMovement[1].pendingSeconds:R}"));
                    Assert.That(packed.ActiveMovement[1].pendingSeconds, Is.InRange(0f, 1f));
                    if (!precise) continue;
                    Assert.That(wander, Is.GreaterThan(time));
                    Assert.That(vertical, Is.GreaterThan(time));
                    Assert.That(packed.PassiveWanderSequence[0], Is.EqualTo(expectedWander), $"wander {age}/{step}");
                    Assert.That(packed.PassiveMovementSequence[0], Is.EqualTo(expectedVertical), $"vertical {age}/{step}");
                    Assert.That(packed.PassiveTargetWanderRate[0], Is.EqualTo(expectedTarget));
                }
                if (!precise && age >= 1048576d) Assert.That(MovementClock(false), Is.EqualTo(age));
                if (precise) Assert.That(MovementClock(true), Is.GreaterThan(age + 11.99d));
            }
            manager.enabled = true;
            ReturnToMenu();
            yield return null;
        }
        File.WriteAllLines(Path.Combine(output, "movement.csv"), rows);

        yield return StartWorld(GeodesicThermalModel.ApproximateEcologicalProfiles, GeodesicSchedulingMode.FixedDemand, true, 2);
        Assert.That(packed.PreciseDeadlines, Is.True, "Regeneration owns fresh precise deadline buffers");
        StageBiology(true);
        double high = LongAgeSamples.Last();
        Call(biology, "SetPassiveMovementOrigin", high);
        for (int i = 0; i < packed.Count; i++)
            Call(biology, "InitializeCurrentPassiveSchedules", packed, i);
        DriveClockDirectly();
        int startCount = packed.Count;
        manager.SetSimulationTiming(20);
        for (int i = 0; i < 5; i++) clock.RunFrame(ClockStep);
        Assert.That(manager.GeodesicPerformanceWork.Births, Is.GreaterThan(0));
        Assert.That(packed.Count, Is.GreaterThan(startCount));
        int unscheduled = Enumerable.Range(0, packed.Count).Count(i =>
            packed.Locomotion[i] == LocomotionType.PassiveDrift &&
            !(packed.PrecisePassiveWanderDeadline[i] > high && packed.PrecisePassiveVerticalDeadline[i] > high));
        Assert.That(unscheduled, Is.Zero, "Newborn passive schedules use the precise world clock");
        Assert.That(Read<long>(biology, "emergenceSuccesses"), Is.GreaterThan(0));
        TestContext.WriteLine(FormattableString.Invariant($"age={high:R} count={packed.Count} births={manager.GeodesicPerformanceWork.Births} founders={Read<long>(biology, "emergenceSuccesses")}"));
        manager.enabled = true;
    }

    private double MovementClock(bool precise) => precise
        ? Read<double>(biology, "precisePassiveMovementTime")
        : Read<float>(biology, "passiveMovementTime");

    [UnityTest, Timeout(180000)]
    public IEnumerator IntegratedLongAgeSolar()
    {
        RequireIntegratedValidation();
        yield return LoadScene();
        yield return StartWorld(GeodesicThermalModel.ApproximateEcologicalProfiles, GeodesicSchedulingMode.FixedDemand, true, 2);
        StageBiology(true);
        DriveClockDirectly();
        sun.enabled = false;
        sun.CurrentDirectionalLight.enabled = false;
        if (sun.VisibleSunTransform != null) sun.VisibleSunTransform.gameObject.SetActive(false);
        Set(sun, "yearLengthInDays", 7.25f); // Four seasonal periods equal twenty-nine day periods.
        Set(sun, "seasonalPhaseOffset", .71f);
        Set(sun, "axisTiltDegrees", 23.5f);
        Set(sun, "orbitAngleOffsetDegrees", -25.125d);
        Set(sun, "northernSummerAtPhaseZero", false);
        const double period = 29d * 480d;
        var grid = resource.SourceGrid;
        Vector3 equatorialNormal = planet.transform.TransformDirection(grid.SourceTopology.CellDirections[lightCell]).normalized;
        Vector3 offEquator = new Vector3(.9f, .30f, .32f).normalized;
        var legacyDirection = (Func<double, bool, Vector3>)sun.GetType().GetMethod("GetTimeIndexedDirection", Fields)
            .CreateDelegate(typeof(Func<double, bool, Vector3>), sun);
        var rows = new List<string> { "age,seasonal_model,equatorial_orbit,latitude,crossing,sample,reference_time,absolute_time,reference_dot,legacy_dot,reduced_dot,legacy_error,reduced_error,legacy_phase,reduced_phase" };
        foreach (bool seasons in new[] { false, true })
        foreach (bool equatorial in new[] { false, true })
        {
            Set(sun, "enableSeasons", seasons);
            sun.keepOrbitOnEquator = equatorial;
            foreach (Vector3 normal in new[] { equatorialNormal, offEquator })
            foreach (bool dawn in new[] { true, false })
            {
                foreach (double origin in LongAgeSamples)
                {
                    double lowAge = origin % period;
                    double horizon = FindSolarHorizon(lowAge, normal, dawn);
                    for (int sample = -3; sample <= 3; sample++)
                    {
                        double low = horizon + sample * (double)ClockStep;
                        double high = low + (origin - lowAge);
                        Vector3 lowDirection = sun.GetPlanetToSunDirectionWorldAtSimulationTime(low);
                        float lowDot = Vector3.Dot(normal, lowDirection);
                        float phase = sun.GetDayPhase01AtSimulationTime(high);
                        Vector3 reduced = sun.GetPlanetToSunDirectionWorldAtSimulationTime(high);
                        float reducedDot = Vector3.Dot(normal, reduced);
                        Vector3 old = legacyDirection(high, false);
                        float oldPhase = Mathf.Repeat((float)(sun.GetOrbitAngleDegreesAtSimulationTime(high) / 360d), 1f);
                        Assert.That(VectorBits(reduced), Is.EqualTo(VectorBits(lowDirection)), "Period-shifted physical solar vector");
                        Assert.That(phase, Is.EqualTo(sun.GetDayPhase01AtSimulationTime(low)));
                        if (sample != 0) Assert.That(Math.Sign(reducedDot), Is.EqualTo((dawn ? 1 : -1) * Math.Sign(sample)));
                        rows.Add(FormattableString.Invariant($"{origin:R},{seasons},{equatorial},{normal.y:R},{(dawn ? "dawn" : "dusk")},{sample},{low:R},{high:R},{lowDot:R},{Vector3.Dot(normal, old):R},{reducedDot:R},{Vector3.Distance(lowDirection, old):R},{Vector3.Distance(lowDirection, reduced):R},{oldPhase:R},{phase:R}"));
                    }
                }
            }
        }
        File.WriteAllLines(Path.Combine(output, "solar.csv"), rows);

        // Align environment cursors with the injected authority. This is a bounded fixture,
        // with ordinary epoch integration once stepping resumes.
        double start = LongAgeSamples.Last();
        double dawnAtAge = FindSolarHorizon(start % period, equatorialNormal, true);
        double age = start - start % period + dawnAtAge + 60.375d;
        clock.ApplyClockSnapshot(new SimulationClockSnapshot { simulationTimeSeconds = age, simulationStepsPerFrame = 100 });
        Set(thermal, "thermalIntegrationCursorTime", age);
        Set(resource, "transportIntegrationCursorTime", age);
        clock.RunFrame(40f);
        Assert.That(manager.SimulationStepCount, Is.Zero);
        double midpoint = age + thermal.ActiveUpdateIntervalSeconds * .5d;
        Vector3 expectedMidpoint = sun.GetPlanetToSunDirectionWorldAtSimulationTime(midpoint);
        int sampledSteps = 0;
        double photoAward = 0d;
        stepObserver = _ =>
        {
            if (!Read<bool>(biology, "sampledStepSun")) return;
            sampledSteps++;
            Vector3 expected = sun.GetPlanetToSunDirectionWorldAtSimulationTime(manager.SimulationTimeSeconds);
            Assert.That(VectorBits(Read<Vector3>(biology, "stepSun")), Is.EqualTo(VectorBits(expected)));
            photoAward += Read<Array>(biology, "requests").Cast<object>()
                .Where(r => Read<MetabolismType>(r, "Metabolism") == MetabolismType.Photosynthesis)
                .Sum(r => Read<double>(r, "Actual"));
        };
        clock.GeodesicStepCompleted += stepObserver;
        clock.RunFrame(ClockStep);
        Assert.That(thermal.SurfaceTemperatureTickSequence, Is.EqualTo(1));
        Assert.That(Read<double>(thermal, "lastThermalTickRepresentativeSimulationTime"), Is.EqualTo(midpoint));
        Assert.That(thermal.TryGetSimulationTimeSun(midpoint, out Vector3 sampled), Is.True);
        Assert.That(VectorBits(sampled), Is.EqualTo(VectorBits(expectedMidpoint)));
        Assert.That(thermal.TryGetSimulationTimeSun(manager.SimulationTimeSeconds, out _), Is.True);
        Assert.That(sampledSteps, Is.GreaterThan(0));
        Assert.That(photoAward, Is.GreaterThan(0d), "Sunlit photosynthetic award with presentation off");
        TestContext.WriteLine(FormattableString.Invariant($"longAgePhotosyntheticAward={photoAward:R}"));
        var snapshots = clock.CaptureClockSnapshot();
        Vector3 before = sun.GetPlanetToSunDirectionWorldAtSimulationTime(snapshots.simulationTimeSeconds);
        Call(sun, "Update");
        var save = JsonUtility.FromJson<SunSkySnapshot>(JsonUtility.ToJson(sun.CaptureSnapshot()));
        Assert.That(save.preciseOrbitOffsetAvailable, Is.True);
        double checkTime = snapshots.simulationTimeSeconds + 480d * 4.375d;
        string expectedAtFutureSeason = VectorBits(sun.GetPlanetToSunDirectionWorldAtSimulationTime(checkTime));
        Set(sun, "orbitAngleOffsetDegrees", 120d);
        Assert.That(sun.ApplySnapshot(save, snapshots), Is.True);
        Vector3 preciseRestore = sun.GetPlanetToSunDirectionWorldAtSimulationTime(snapshots.simulationTimeSeconds);
        Assert.That(VectorBits(preciseRestore), Is.EqualTo(VectorBits(before)));
        Assert.That(VectorBits(sun.GetPlanetToSunDirectionWorldAtSimulationTime(checkTime)), Is.EqualTo(expectedAtFutureSeason));
        save.preciseOrbitOffsetAvailable = false;
        Assert.That(sun.ApplySnapshot(save, snapshots), Is.True);
        Vector3 restored = sun.GetPlanetToSunDirectionWorldAtSimulationTime(snapshots.simulationTimeSeconds);
        float restoreError = Vector3.Distance(before, restored);
        Assert.That(restoreError, Is.GreaterThan(0f), "Legacy snapshot rounds the accumulated angle before restore");
        using (var snapshot = Find<SimulationSaveLoadService>().CaptureGeodesic())
            Assert.That(snapshot.Length, Is.Positive);
        sun.scaleRotationWithSimulationSpeed = false;
        Assert.That(thermal.HasSimulationTimeSun, Is.False);
        File.WriteAllLines(Path.Combine(output, "solar-restore.csv"), new[]
        {
            "authority_age,angle_float,midpoint,midpoint_bits,original_bits,precise_restore_bits,legacy_restore_bits,legacy_restore_vector_error",
            FormattableString.Invariant($"{snapshots.simulationTimeSeconds:R},{save.accumulatedOrbitAngle:R},{midpoint:R},{VectorBits(expectedMidpoint)},{VectorBits(before)},{VectorBits(preciseRestore)},{VectorBits(restored)},{restoreError:R}")
        });
        manager.enabled = true;
    }

    private double FindSolarHorizon(double start, Vector3 normal, bool dawn)
    {
        float previous = Vector3.Dot(normal, sun.GetPlanetToSunDirectionWorldAtSimulationTime(start));
        for (int i = 1; i <= 480; i++)
        {
            double hi = start + i;
            float next = Vector3.Dot(normal, sun.GetPlanetToSunDirectionWorldAtSimulationTime(hi));
            if (dawn ? previous <= 0f && next > 0f : previous >= 0f && next < 0f)
            {
                double lo = hi - 1d;
                for (int refinement = 0; refinement < 25; refinement++)
                {
                    double mid = (lo + hi) / 2d;
                    float dot = Vector3.Dot(normal, sun.GetPlanetToSunDirectionWorldAtSimulationTime(mid));
                    if (dawn ? dot <= 0f : dot >= 0f) lo = mid; else hi = mid;
                }
                return (lo + hi) / 2d;
            }
            previous = next;
        }
        Assert.Fail($"No horizon crossing: start={start:R}, normal={normal}, seasons={Read<bool>(sun, "enableSeasons")}, equatorialOrbit={sun.keepOrbitOnEquator}, dawn={dawn}");
        return 0d;
    }
    [UnityTest, Timeout(360000)]
    public IEnumerator IntegratedMatchedWorkAndResponsiveness()
    {
        RequireIntegratedValidation();
        yield return LoadScene();
        using var frames = new StreamWriter(Path.Combine(output, "responsiveness-frames.csv"));
        using var costs = new StreamWriter(Path.Combine(output, "responsiveness-costs.csv"));
        frames.WriteLine("population,mode,window,frame,requested,input_delta,actual_wall,steps,age,frame_call_ms,allocated,residual,abandoned,resource_backlog,thermal_backlog,resource_ticks,thermal_ticks");
        costs.WriteLine("population,mode,window,steps,age,resource_ticks,thermal_ticks,sim_ns,transport_ns,thermal_ns,whole_frame_allocated,living,births,deaths,senses,passive_inputs,active_steps,hash");
        foreach (int size in new[] { 128, 2000, 10000, 30000 })
        {
            string fixedWorkReference = null;
            foreach (string arm in new[] { "reference-override", "override-a", "demand-a", "demand-b", "override-b" })
            {
                bool reference = arm == "reference-override";
                bool useOverride = !arm.StartsWith("demand", StringComparison.Ordinal);
                yield return StartScreenWorld(size, reference ? GeodesicSchedulingMode.AuthoritativeStep : GeodesicSchedulingMode.FixedDemand);
                clock.UseBenchmarkFixedStep = useOverride;
                yield return ScreenWindow(frames, costs, size, arm, "matched", 180, 1, ClockStep);
                Assert.That(manager.SimulationStepCount, Is.EqualTo(180));
                Assert.That(thermal.SurfaceTemperatureTickSequence, Is.EqualTo(3));
                Assert.That(resource.CompletedTransportTicks, Is.EqualTo(1));
                if (!reference)
                {
                    string hash = AuthorityHash(false);
                    if (fixedWorkReference == null) fixedWorkReference = hash;
                    else Assert.That(hash, Is.EqualTo(fixedWorkReference), "Identical fixed-work science across demand and override");
                }
                manager.enabled = true;
                ReturnToMenu();
                yield return null;
            }
            foreach (double budget in new[] { 0d, 8d, 12d })
            {
                yield return StartScreenWorld(size, GeodesicSchedulingMode.FixedDemand);
                clock.FixedStepBudgetOverrideMilliseconds = budget == 8d ? null : budget;
                string arm = FormattableString.Invariant($"budget-{budget}");
                yield return ScreenWindow(frames, costs, size, arm, "normal-live", HasGraphics ? 60 : 8, 1, null);
                yield return ScreenWindow(frames, costs, size, arm, "high-live", 5, 100, null);
                yield return ScreenWindow(frames, costs, size, arm, "overload", 3, 100, ClockStep * 2.5f);
                yield return ScreenWindow(frames, costs, size, arm, "recovery-live", HasGraphics ? 30 : 8, 1, null);
                manager.enabled = true;
                ReturnToMenu();
                yield return null;
            }
        }
        if (HasGraphics)
        {
            // Include the saved profile's simulation subdivision in the rendered stress screen.
            // A clock injection places one ordinary resource/thermal tie in the short window.
            yield return StartScreenWorld(30000, GeodesicSchedulingMode.FixedDemand, 6);
            clock.FixedStepBudgetOverrideMilliseconds = null;
            yield return ScreenWindow(frames, costs, 30000, "budget-8-subdivision-6", "normal-live", 24, 1, null);
            clock.ApplyClockSnapshot(new SimulationClockSnapshot { simulationTimeSeconds = 10d - (double)ClockStep });
            Set(resource, "transportIntegrationCursorTime", 5d);
            Set(thermal, "thermalIntegrationCursorTime", 8d);
            manager.SetSimulationTiming(100);
            clock.RunFrame(ClockStep);
            Assert.That(manager.SimulationStepCount, Is.Zero);
            yield return ScreenWindow(frames, costs, 30000, "budget-8-subdivision-6", "coincident-tick", 1, 100, ClockStep);
            Assert.That(resource.ResourceIntegrationCursorTime, Is.EqualTo(10d));
            Assert.That(thermal.ThermalIntegrationCursorTime, Is.EqualTo(10d));
            yield return ScreenWindow(frames, costs, 30000, "budget-8-subdivision-6", "high-live", 15, 100, null);
            yield return ScreenWindow(frames, costs, 30000, "budget-8-subdivision-6", "recovery-live", 15, 1, null);
            manager.enabled = true;
            ReturnToMenu();
            yield return null;
        }
        if (HasGraphics && !Application.isEditor) Assert.That(cameraFrames, Is.GreaterThan(0));
        TestContext.WriteLine($"graphics={SystemInfo.graphicsDeviceType} player={!Application.isEditor} cameraFrames={cameraFrames}");
        yield return StartWorld(GeodesicThermalModel.ApproximateEcologicalProfiles, GeodesicSchedulingMode.FixedDemand, false, 2);
        MeasureSolarEvaluation();
    }

    private void MeasureSolarEvaluation()
    {
        var direction = (Func<double, bool, Vector3>)sun.GetType().GetMethod("GetTimeIndexedDirection", Fields)
            .CreateDelegate(typeof(Func<double, bool, Vector3>), sun);
        const int evaluations = 8192;
        using var csv = new StreamWriter(Path.Combine(output, "solar-evaluation-cost.csv"));
        csv.WriteLine("precise,evaluations,elapsed_ms,checksum");
        foreach (bool precise in new[] { false, true, true, false })
        {
            for (int i = 0; i < 256; i++) direction(i * (double)ClockStep, precise);
            float checksum = 0f;
            long started = Stopwatch.GetTimestamp();
            for (int i = 0; i < evaluations; i++)
                checksum += direction(i * (double)ClockStep, precise).x;
            long stopped = Stopwatch.GetTimestamp();
            csv.WriteLine(FormattableString.Invariant($"{precise},{evaluations},{(stopped - started) * 1000d / Stopwatch.Frequency:R},{checksum:R}"));
        }
    }

    private IEnumerator StartScreenWorld(int size, GeodesicSchedulingMode mode, int subdivision = 3, float biologicalStep = ClockStep)
    {
        yield return StartWorld(GeodesicThermalModel.ApproximateEcologicalProfiles, mode, false, subdivision,
            biologicalStep: biologicalStep);
        DriveClockDirectly();
        manager.enableRendering = HasGraphics;
        sun.orbitDegreesPerSecond = 0f;
        sun.ResetOrbitPhase();
        sun.SynchronizePhysicalLight(false);
        var grid = resource.SourceGrid;
        int[] cells = Enumerable.Range(0, grid.CellCount).Where(cell => grid.IsNodeActive(cell, 0)).ToArray();
        for (int i = 0; i < size; i++)
            AddAgent(cells[i % cells.Length], 0, i % 10 == 0 ? LocomotionType.Amoeboid : LocomotionType.PassiveDrift,
                MetabolismType.Hydrogenotrophy, (i + 1f) / (size + 1f), .5f, .001f);
        yield return null;
        yield return null;
    }

    private IEnumerator ScreenWindow(StreamWriter frames, StreamWriter costs, int population, string arm,
        string label, int count, int speed, float? suppliedDelta)
    {
        manager.SetSimulationTiming(speed);
        long stepStart = manager.SimulationStepCount;
        long resourceStart = resource.CompletedTransportTicks;
        long thermalStart = thermal.SurfaceTemperatureTickSequence;
        double ageStart = manager.SimulationTimeSeconds;
        string[] lines = new string[count];
        using var simulation = CreateRecorder(ProfilerCategory.Scripts, "ReplicatorManager.Simulation", count);
        using var transport = CreateRecorder(ProfilerCategory.Scripts, "GeodesicOceanResource.Transport", count);
        using var temperature = CreateRecorder(ProfilerCategory.Scripts, "GeodesicTemperature.SurfaceTick", count);
        using var allocation = CreateRecorder(ProfilerCategory.Memory, "GC Allocated In Frame", count);
        for (int frame = 0; frame < count; frame++)
        {
            float delta = suppliedDelta ?? Time.unscaledDeltaTime;
            double frameStart = Time.realtimeSinceStartupAsDouble;
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            long started = Stopwatch.GetTimestamp();
            clock.RunFrame(delta);
            long stopped = Stopwatch.GetTimestamp();
            allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
            yield return null;
            double actualWall = Time.realtimeSinceStartupAsDouble - frameStart;
            lines[frame] = FormattableString.Invariant(
                $"{population},{arm},{label},{frame},{speed},{delta:R},{actualWall:R},{clock.SimulationStepsExecutedThisFrame},{manager.SimulationTimeSeconds:R},{(stopped - started) * 1000d / Stopwatch.Frequency:R},{allocated},{clock.ResidualWallDemandSeconds:R},{clock.AbandonedWallDemandSeconds:R},{resource.UnconsumedTransportRemainderSeconds:R},{thermal.UnconsumedThermalRemainderSeconds:R},{resource.CompletedTransportTicks},{thermal.SurfaceTemperatureTickSequence}");
        }
        simulation.Stop();
        transport.Stop();
        temperature.Stop();
        allocation.Stop();
        foreach (string line in lines) frames.WriteLine(line);
        frames.Flush();
        var work = manager.GeodesicPerformanceWork;
        var motion = manager.GeodesicMovementPerformance;
        // Hash once, after stopping all recorders. Interactive windows measure different scientific work.
        string hash = label == "matched" ? AuthorityHash(false) : "";
        costs.WriteLine(FormattableString.Invariant(
            $"{population},{arm},{label},{manager.SimulationStepCount - stepStart},{manager.SimulationTimeSeconds - ageStart:R},{resource.CompletedTransportTicks - resourceStart},{thermal.SurfaceTemperatureTickSequence - thermalStart},{ReadWindow(simulation)},{ReadWindow(transport)},{ReadWindow(temperature)},{ReadWindow(allocation)},{packed.Count},{work.Births},{work.Deaths},{motion.Senses},{motion.PassiveHorizontal.ProcessedInputs},{motion.ActiveSteps},{hash}"));
        costs.Flush();
    }

    private static long ReadWindow(ProfilerRecorder recorder) => recorder.Valid ? SumRecorder(recorder) : -1;

    [UnityTest, Timeout(120000)]
    public IEnumerator IntegratedOwnerAndSupportedLegacyRestore()
    {
        RequireIntegratedValidation();
        yield return OwnershipAndClockRestore(GeodesicSchedulingMode.FixedDemand);
        Assert.That(packed.PreciseDeadlines, Is.False);
    }

    private void RecordClockOperands(StreamWriter writer, Vector3 direction, float light)
    {
        var requests = Read<Array>(biology, "requests");
        var sampled = new List<string>();
        for (int i = 0; i < Math.Min(64, Math.Min(packed.Count, requests.Length)); i++)
        {
            object request = requests.GetValue(i);
            sampled.Add($"{Read<int>(request, "Node")}/{(int)Read<MetabolismType>(request, "Metabolism")}/{FloatBits(Read<float>(request, "Temperature"))}/{DoubleBits(Read<double>(request, "Desired"))}/{DoubleBits(Read<double>(request, "Actual"))}/{FloatBits(packed.Energy[i])}/{FloatBits(packed.OrganicCStore[i])}/{FloatBits(packed.HeatTemperatureExposureSeconds[i])}");
        }
        double time = manager.SimulationTimeSeconds;
        double midpoint = thermal.ThermalIntegrationCursorTime - thermal.ActiveUpdateIntervalSeconds * .5d;
        Vector3 midpointDirection = sun.GetPlanetToSunDirectionWorldAtSimulationTime(midpoint);
        writer.WriteLine(FormattableString.Invariant($"{manager.SimulationStepCount},{time:R},{DoubleBits(sun.GetOrbitAngleDegreesAtSimulationTime(time))},{VectorBits(direction)},{FloatBits(light)},{resource.ResourceIntegrationCursorTime:R},{thermal.ThermalIntegrationCursorTime:R},{VectorBits(midpointDirection)},{string.Join(";", sampled)}"));
    }

}
