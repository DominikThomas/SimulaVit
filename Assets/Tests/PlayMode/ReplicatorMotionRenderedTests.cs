using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;

public sealed partial class GeodesicStepSchedulingTests
{
    [UnityTest, Timeout(180000)]
    public IEnumerator ReplicatorMotionRenderedWindow()
    {
        if (Environment.GetEnvironmentVariable("SIMULAVIT_REPLICATOR_MOTION_SCREEN") != "1")
            Assert.Ignore("Enable SIMULAVIT_REPLICATOR_MOTION_SCREEN for the rendered Windows Player screen.");
        Assert.That(!Application.isEditor && HasGraphics && SystemInfo.supportsInstancing, Is.True);
        yield return LoadScene();
        yield return StartScreenWorld(30000, GeodesicSchedulingMode.FixedDemand, 3, .5f);
        UnityEngine.Profiling.Profiler.enabled = false;
        clock.FixedStepBudgetOverrideMilliseconds = null;
        Assert.That(clock.FixedBiologicalStepSeconds, Is.EqualTo(.5d));
        Assert.That(packed.Count, Is.EqualTo(30000));
        // Keep the 27,000 passive and 3,000 active organisms alive across the
        // windows so frame cost is comparable even when throughput changes.
        for (int i = 0; i < packed.Count; i++)
        {
            packed.Energy[i] = 20f;
            packed.MaxLifespan[i] = 1000f;
        }

        TestContext.WriteLine($"SCREEN device={SystemInfo.graphicsDeviceType} gpu={SystemInfo.graphicsDeviceName} resolution={Screen.width}x{Screen.height}");
        foreach (int speed in new[] { 1, 2, 5, 100 })
        {
            manager.SetSimulationTiming(speed);
            for (double warmUntil = Time.realtimeSinceStartupAsDouble + 1.6d;
                Time.realtimeSinceStartupAsDouble < warmUntil;)
            {
                clock.RunFrame(Time.unscaledDeltaTime);
                yield return null;
            }

            var durations = new List<double>();
            var snapshotGaps = new List<double>();
            var renderSamples = new List<ProfilerRecorderSample>();
            using var render = CreateRecorder(ProfilerCategory.Scripts, "ReplicatorRenderSystem.RenderAgents", 4096);
            using var capture = CreateRecorder(ProfilerCategory.Scripts, "ReplicatorRenderSystem.CaptureMotionSnapshot", 4096);
            int submissions = 0, renders = cameraFrames, minPopulation = packed.Count;
            int movingBetweenSnapshots = 0, betweenSnapshots = 0, published = 0;
            Vector3 displayed = default, previousDisplayed = default, previousAuthority = default;
            var tracked = agents[1]; // The first passive agent emits one instance in the first batch.
            manager.SetVisibilityBatchObserver((_, matrices) =>
            {
                if (submissions++ == 0) displayed = matrices[1].GetColumn(3);
            });
            double startAge = clock.SimulationTimeSeconds;
            long started = Stopwatch.GetTimestamp(), previous = started, lastSnapshot = 0;
            try
            {
                double elapsed;
                do
                {
                    submissions = 0;
                    long steps = manager.SimulationStepCount;
                    clock.RunFrame(Time.unscaledDeltaTime);
                    bool advanced = manager.SimulationStepCount != steps;
                    Assert.That(submissions, Is.Positive);
                    long now = Stopwatch.GetTimestamp();
                    if (advanced)
                    {
                        published++;
                        if (lastSnapshot != 0) snapshotGaps.Add((now - lastSnapshot) * 1000d / Stopwatch.Frequency);
                        lastSnapshot = now;
                    }

                    if (speed < 100)
                    {
                        Assert.That(agents[1], Is.SameAs(tracked));
                        Vector3 authority = packed.Position[1];
                        if (durations.Count > 0 && !advanced)
                        {
                            Assert.That(authority, Is.EqualTo(previousAuthority));
                            betweenSnapshots++;
                            if ((displayed - previousDisplayed).sqrMagnitude > 1e-12f) movingBetweenSnapshots++;
                        }
                        previousAuthority = authority;
                        previousDisplayed = displayed;
                    }
                    minPopulation = Math.Min(minPopulation, packed.Count);
                    yield return null;
                    now = Stopwatch.GetTimestamp();
                    durations.Add((now - previous) * 1000d / Stopwatch.Frequency);
                    previous = now;
                    elapsed = (now - started) / (double)Stopwatch.Frequency;
                } while (speed == 100 ? durations.Count < 120 : elapsed < 6d);

                Assert.That(cameraFrames - renders, Is.EqualTo(durations.Count));
                Assert.That(minPopulation, Is.GreaterThanOrEqualTo(29700));
                Assert.That(published, Is.GreaterThan(2));
                render.Stop();
                render.CopyTo(renderSamples);
                Assert.That(renderSamples.Sum(sample => sample.Count), Is.GreaterThan(0));
                var captureSamples = new List<ProfilerRecorderSample>();
                if (capture.Valid)
                {
                    capture.Stop();
                    capture.CopyTo(captureSamples);
                }
                durations.Sort();
                snapshotGaps.Sort();
                int frames = durations.Count;
                double renderMs = renderSamples.Sum(sample => sample.Value) * 1e-6 / frames;
                double captureMs = captureSamples.Sum(sample => sample.Value) * 1e-6 / frames;
                TestContext.WriteLine(FormattableString.Invariant(
                    $"MOTION speed={speed} frames={frames} renders={cameraFrames-renders} minPopulation={minPopulation} age={startAge:F2} actual={(clock.SimulationTimeSeconds-startAge)/elapsed:F3} fps={frames/elapsed:F3} snapshotFrames={published} snapshotP50ms={MotionPercentile(snapshotGaps,.5):F3} renderMs={renderMs:F3} captureMs={captureMs:F3} captureCalls={captureSamples.Sum(sample => sample.Count)} frameP50ms={MotionPercentile(durations,.5):F3} frameP95ms={MotionPercentile(durations,.95):F3} frameP99ms={MotionPercentile(durations,.99):F3} movingBetweenSnapshots={movingBetweenSnapshots}/{betweenSnapshots}"));
                if (speed < 100)
                {
                    Assert.That(betweenSnapshots, Is.GreaterThan(10));
                    Assert.That(movingBetweenSnapshots, Is.GreaterThanOrEqualTo(.85d * betweenSnapshots));

                    manager.SetSimulationTiming(0);
                    Vector3 pausedPosition = displayed;
                    double pausedAge = clock.SimulationTimeSeconds;
                    for (int i = 0; i < 3; i++)
                    {
                        submissions = 0;
                        clock.RunFrame(Time.unscaledDeltaTime);
                        Assert.That(submissions, Is.Positive);
                        Assert.That(clock.SimulationTimeSeconds, Is.EqualTo(pausedAge));
                        Assert.That(displayed, Is.EqualTo(pausedPosition));
                        yield return null;
                    }
                }
                else
                {
                    Assert.That(captureSamples.Sum(sample => sample.Count), Is.Zero);
                }
            }
            finally
            {
                manager.SetVisibilityBatchObserver(null);
            }
        }
    }

    private static double MotionPercentile(List<double> sorted, double p) =>
        sorted[(int)Math.Ceiling(sorted.Count * p) - 1];
}
