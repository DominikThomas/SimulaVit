using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed partial class GeodesicStepSchedulingTests
{
    private static readonly float[] SolarSteps = { ClockStep, .2f, .5f, 1f };
    private static readonly int[] SolarSpeeds = { 1, 10, 100 };

    [UnityTest, Timeout(120000)]
    public IEnumerator SolarPresentationBetweenCompletedSteps()
    {
        yield return LoadScene();
        foreach (float preset in SolarSteps)
        {
            yield return StartWorld(GeodesicThermalModel.ApproximateEcologicalProfiles, GeodesicSchedulingMode.FixedDemand,
                false, 2, biologicalStep: preset);
            DriveClockDirectly();
            double h = clock.FixedBiologicalStepSeconds;
            Quaternion worldRotation = planet.transform.rotation;
            sun.enableSeasons = true;
            sun.yearLengthInDays = 1f;
            sun.keepOrbitOnEquator = true;
            // Put both wraps inside the short interpolation window without skipping environmental epochs.
            Set(sun, "orbitAngleOffsetDegrees", 360d - 2d * h * sun.orbitDegreesPerSecond);
            foreach (int speed in SolarSpeeds)
            {
                manager.SetSimulationTiming(speed);
                int betweenStepMoves = 0;
                for (int frame = 0; frame < 64; frame++)
                {
                    double before = clock.SolarPresentationTimeSeconds;
                    double age = clock.SimulationTimeSeconds;
                    clock.RunFrame((float)(h / (16d * speed)));
                    Call(sun, "LateUpdate");
                    double visualTime = clock.SolarPresentationTimeSeconds;
                    Assert.That(visualTime, Is.GreaterThanOrEqualTo(before));
                    Assert.That(visualTime, Is.LessThanOrEqualTo(clock.SimulationTimeSeconds));
                    Assert.That(visualTime - before, Is.LessThanOrEqualTo(h / 16d + 1e-6d),
                        "One render increment, including at the solar wrap and step boundary");
                    if (age == clock.SimulationTimeSeconds && visualTime > before)
                    {
                        betweenStepMoves++;
                        Assert.That(Vector3.Distance(SolarDiscDirection(),
                            sun.GetPlanetToSunDirectionWorldAtSimulationTime(before)), Is.GreaterThan(1e-6f));
                    }
                    AssertSolarAlignment(visualTime);
                }
                Assert.That(betweenStepMoves, Is.GreaterThan(30), $"h={h:R}, speed={speed}");
                double stopped = clock.SolarPresentationTimeSeconds;
                TestBiologicalDemandTransitionsWhilePresenting(stopped);
                yield return null;
            }

            // Admit several whole steps and discard the excess. Solar time cannot use the abandoned demand.
            manager.SetSimulationTiming(100);
            clock.RunFrame(3f);
            Assert.That(clock.SimulationStepsExecutedThisFrame, Is.EqualTo(100));
            Assert.That(clock.AbandonedWallDemandSeconds, Is.GreaterThan(0d));
            Assert.That(clock.SolarPresentationTimeSeconds,
                Is.InRange(clock.SimulationTimeSeconds - h - 1e-9, clock.SimulationTimeSeconds));
            Call(sun, "LateUpdate");
            AssertSolarAlignment(clock.SolarPresentationTimeSeconds);

            var savedClock = clock.CaptureClockSnapshot();
            var savedSun = sun.CaptureSnapshot();
            Assert.That(Vector3.Distance(savedSun.rotation.ToQuaternion() * Vector3.forward,
                -sun.GetPlanetToSunDirectionWorldAtSimulationTime(savedClock.simulationTimeSeconds)), Is.LessThan(1e-5f));
            var rewound = new SimulationClockSnapshot { simulationTimeSeconds = h / 4d, simulationStepsPerFrame = 1 };
            clock.ApplyClockSnapshot(rewound);
            Assert.That(clock.SolarPresentationTimeSeconds, Is.EqualTo(rewound.simulationTimeSeconds));
            Assert.That(sun.ApplySnapshot(savedSun, rewound), Is.True);
            Call(sun, "LateUpdate");
            AssertSolarAlignment(rewound.simulationTimeSeconds);
            Assert.That(planet.transform.rotation, Is.EqualTo(worldRotation));
            ReturnToMenu();
            Assert.That(clock.SolarPresentationTimeSeconds, Is.EqualTo(clock.SimulationTimeSeconds));
            manager.enabled = true;
            yield return null;
        }
    }

    private Vector3 SolarDiscDirection() =>
        (sun.VisibleSunTransform.position - sun.planetCenter.position).normalized;

    private void AssertSolarAlignment(double presentationTime)
    {
        Vector3 visual = sun.GetPlanetToSunDirectionWorldAtSimulationTime(presentationTime);
        Vector3 authority = sun.GetPlanetToSunDirectionWorldAtSimulationTime(clock.SimulationTimeSeconds);
        Assert.That(Vector3.Distance(SolarDiscDirection(), visual), Is.LessThan(1e-5f));
        Assert.That(Vector3.Distance(-sun.CurrentDirectionalLight.transform.forward, visual), Is.LessThan(1e-5f));
        Assert.That(VectorBits(sun.PlanetToSunDirectionWorld), Is.EqualTo(VectorBits(authority)),
            "Public scientific direction must never expose the rendered direction");
        Assert.That(thermal.GetCellInsolationCosine(0),
            Is.EqualTo(thermal.GetCellInsolationCosineInDirection(0, authority)).Within(1e-6f));
        Material skybox = Read<Material>(sun, "runtimeSkybox");
        if (sun.rotateSkybox && skybox != null && skybox.HasFloat("_Rotation"))
        {
            double angle = Read<double>(sun, "fixedSkyboxPhaseOffset")
                + sun.GetOrbitAngleDegreesAtSimulationTime(presentationTime) * sun.skyboxRotationMultiplier;
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(skybox.GetFloat("_Rotation"), (float)(angle % 360d))),
                Is.LessThan(1e-4f));
        }
    }

    private void TestBiologicalDemandTransitionsWhilePresenting(double stopped)
    {
        manager.SetSimulationTiming(0);
        clock.RunFrame(1f);
        Assert.That(clock.SolarPresentationTimeSeconds, Is.EqualTo(stopped));
        manager.SetSimulationTiming(100);
        Call(clock, "OnApplicationFocus", false);
        clock.RunFrame(1f);
        Call(clock, "OnApplicationFocus", true);
        clock.RunFrame(1f);
        Assert.That(clock.SolarPresentationTimeSeconds, Is.EqualTo(stopped));
        Call(clock, "OnApplicationPause", true);
        clock.RunFrame(1f);
        Call(clock, "OnApplicationPause", false);
        clock.RunFrame(1f);
        Assert.That(clock.SolarPresentationTimeSeconds, Is.EqualTo(stopped));
    }

    [UnityTest, Timeout(540000)]
    public IEnumerator SolarPresentationNativeTiming()
    {
        if (Environment.GetEnvironmentVariable("SIMULAVIT_SOLAR_TIMING") != "1" || !HasGraphics)
            Assert.Ignore("Enable SIMULAVIT_SOLAR_TIMING with a graphical Unity test runner.");
        yield return LoadScene();
        using var csv = new StreamWriter(Path.Combine(BiologicalTimestepEvidenceDirectory(), "solar-frame-timing.csv"));
        csv.WriteLine("device,editor,h,speed,solar_enabled,frame,frame_ms,simulation_call_ms,steps,age,presented_age,discarded_sim_seconds,sun_direction_delta");
        foreach (float preset in SolarSteps)
        {
            foreach (int speed in SolarSpeeds)
            {
                foreach (bool present in new[] { false, true })
                {
                    yield return StartScreenWorld(1000, GeodesicSchedulingMode.FixedDemand, 3, preset);
                    sun.ApplyStartupTiming(23.5f, 480f, 100f);
                    sun.enabled = present;
                    clock.FixedStepBudgetOverrideMilliseconds = null;
                    manager.SetSimulationTiming(speed);
                    int renders = cameraFrames;
                    double started = Time.realtimeSinceStartupAsDouble;
                    for (int frame = 0; Time.realtimeSinceStartupAsDouble - started < 3d; frame++)
                    {
                        double frameStart = Time.realtimeSinceStartupAsDouble;
                        Vector3 priorDirection = SolarDiscDirection();
                        long cpuStart = Stopwatch.GetTimestamp();
                        clock.RunFrame(Time.unscaledDeltaTime);
                        double cpuMs = (Stopwatch.GetTimestamp() - cpuStart) * 1000d / Stopwatch.Frequency;
                        yield return null;
                        double frameMs = (Time.realtimeSinceStartupAsDouble - frameStart) * 1000d;
                        float chord = Vector3.Distance(priorDirection, SolarDiscDirection());
                        csv.WriteLine(FormattableString.Invariant(
                            $"{SystemInfo.graphicsDeviceType},{Application.isEditor},{clock.FixedBiologicalStepSeconds:R},{speed},{present},{frame},{frameMs:R},{cpuMs:R},{clock.SimulationStepsExecutedThisFrame},{clock.SimulationTimeSeconds:R},{clock.SolarPresentationTimeSeconds:R},{clock.AbandonedWallDemandSeconds:R},{chord:R}"));
                    }
                    Assert.That(cameraFrames, Is.GreaterThan(renders), "Actual camera rendering required");
                    csv.Flush();
                    sun.enabled = true;
                    ReturnToMenu();
                    manager.enabled = true;
                    yield return null;
                }
            }
        }
    }
}
