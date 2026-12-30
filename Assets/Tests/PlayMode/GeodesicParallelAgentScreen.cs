using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;

public sealed partial class GeodesicStepSchedulingTests
{
    // Use this same fixture on each revision. Never save the clone.
    [UnityTest, Explicit, Timeout(720000)]
    public IEnumerator ParallelAgentRenderedWindow()
    {
        Assert.That(HasGraphics && !Application.isEditor && SystemInfo.supportsInstancing, Is.True);
        yield return LoadScene();
        var config = menuConfiguration.Clone();
        config.enablePerformanceRecording = false;
        config.simulationSpeedMultiplier = 100;
        config.geodesicBiologicalStepSeconds = .5f;
        config.useRandomSeed = false;
        Assert.That(config.planetSeed, Is.EqualTo(123456));
        UnityEngine.Random.InitState(config.planetSeed);
        DiagnosticId.SetValue(null, 0L);
        manager.SelectGeodesicScheduling(GeodesicSchedulingMode.FixedDemand);
        Set(startup, "saveStartupConfigOnStart", false);
        Call(startup, "ApplyLoadedStartupConfig", config);
        UnityEngine.Profiling.Profiler.enabled = false;
        startup.StartSimulation();
        var timer = Stopwatch.StartNew();
        while (!startup.StartupComplete)
        {
            if (startup.GenerationFailed || timer.Elapsed.TotalSeconds > 180) Assert.Fail("Startup failed");
            yield return null;
        }
        Assert.That(manager.enableRendering && clock.OwnsGeodesicEnvironment && !clock.UseBenchmarkFixedStep, Is.True);
        Assert.That(manager.GeodesicScheduling, Is.EqualTo(GeodesicSchedulingMode.FixedDemand));
        Assert.That(clock.FixedBiologicalStepSeconds, Is.EqualTo(.5));
        Assert.That(manager.hydrogenToFermentationMutationChance, Is.EqualTo(.02f));
        Assert.That(manager.maxPopulation, Is.EqualTo(30000));
        packed = Read<ReplicatorPopulationState>(manager, "populationState");
        string settings = SimulationStartupController.SerializeSavedConfig(config);
        TestContext.WriteLine($"SCREEN device={SystemInfo.graphicsDeviceType} gpu={SystemInfo.graphicsDeviceName} resolution={Screen.width}x{Screen.height} vsync={QualitySettings.vSyncCount} fpsLimit={Application.targetFrameRate} seed={config.planetSeed} config={Hash128.Compute(settings)}");
        // The automated Player may start unfocused. Resume the scheduler once,
        // keeping the ordinary Update, unscaled frame delta and 8 ms budget.
        TestContext.WriteLine($"RESUME focused={Application.isFocused} lost={Read<bool>(clock, "focusLost")} paused={Read<bool>(clock, "_runtimePaused")}");
        Call(clock, "OnApplicationFocus", true);
        Call(clock, "OnApplicationPause", false);
        Assert.That(manager.isActiveAndEnabled && clock.SimulationStepsPerFrame == 100, Is.True);
        for (int i = 0; i < 120 && manager.SimulationTimeSeconds == 0; i++) yield return null;
        Assert.That(manager.SimulationTimeSeconds, Is.Positive, "FixedDemand did not start");
        while (packed.Count < 29900 || manager.MetabolismCounts.Photosynthesis < 28000)
        {
            if (timer.Elapsed.TotalSeconds > 640 || manager.SimulationTimeSeconds > 7000)
                Assert.Fail($"No qualifying window through {manager.SimulationTimeSeconds} s");
            yield return null;
        }
        double warm = manager.SimulationTimeSeconds + 5;
        while (manager.SimulationTimeSeconds < warm) yield return null;
        const string lifecycle = "GeodesicBiology.ReactionEvaluation.MaintenanceAndLifecycle";
        const string movement = "GeodesicBiology.Movement";
        string[] labels = { lifecycle, movement, lifecycle + ".InputStaging", lifecycle + ".JobSchedule",
            lifecycle + ".JobComplete", lifecycle + ".OrderedApplication", movement + ".Setup", movement + ".Slots",
            movement + ".Apply", movement + ".ActivePrepare", movement + ".ActiveSlots",
            "GeodesicBiology.PassiveMovement.KinematicsAndBoundary", "GeodesicBiology.PassiveMovement.VerticalEvents",
            "GeodesicBiology.PassiveMovement.VisualTarget", "GeodesicBiology.ActiveMovement",
            movement + ".InputStaging", movement + ".OrderedApplication", movement + ".Accumulate" };
        foreach (bool capture in new[] { false, true })
        {
            int frames = capture ? 36 : 96;
            var durations = new double[frames];
            var recorders = new List<ProfilerRecorder>();
            yield return null;
            Assert.That(UnityEngine.Profiling.Profiler.enabled, Is.False);
            Assert.That(clock.SimulationStepsPerFrame, Is.EqualTo(100));
            if (capture)
                foreach (string label in labels) recorders.Add(CreateRecorder(ProfilerCategory.Scripts, label, frames));
            int cameraStart = cameraFrames, minCount = int.MaxValue, minPhoto = int.MaxValue;
            long total = 0, photo = 0;
            var initial = manager.GeodesicPerformanceWork;
            var motion = manager.GeodesicMovementPerformance;
            double begin = manager.SimulationTimeSeconds;
            long started = Stopwatch.GetTimestamp(), previous = started;
            for (int i = 0; i < frames; i++)
            {
                yield return null;
                long end = Stopwatch.GetTimestamp();
                durations[i] = (end - previous) * 1000d / Stopwatch.Frequency;
                previous = end;
                int count = packed.Count, photosynthetic = (int)manager.MetabolismCounts.Photosynthesis;
                total += count;
                photo += photosynthetic;
                minCount = Math.Min(minCount, count);
                minPhoto = Math.Min(minPhoto, photosynthetic);
            }
            double seconds = (previous - started) / (double)Stopwatch.Frequency;
            double finish = manager.SimulationTimeSeconds;
            var final = manager.GeodesicPerformanceWork;
            var moved = manager.GeodesicMovementPerformance;
            int rendered = cameraFrames - cameraStart;
            foreach (var recorder in recorders) if (recorder.Valid) recorder.Stop();
            Array.Sort(durations);
            double Tail(double p) => durations[(int)Math.Ceiling(p * frames) - 1];
            TestContext.WriteLine(FormattableString.Invariant($"WINDOW capture={capture} frames={frames} rendered={rendered} start={begin} end={finish} wall={seconds:F6} actual={(finish-begin)/seconds:F4} fps={frames/seconds:F3} p50={Tail(.5):F3} p95={Tail(.95):F3} p99={Tail(.99):F3} max={durations.Last():F3} pop={total/(double)frames:F2} photo={photo/(double)frames:F2} minPop={minCount} minPhoto={minPhoto} births={final.Births-initial.Births} deaths={final.Deaths-initial.Deaths} active={moved.ActiveSteps-motion.ActiveSteps} passive={moved.PassiveSteps-motion.PassiveSteps} burst={moved.PassiveHorizontal.BurstParallelBatches-motion.PassiveHorizontal.BurstParallelBatches}"));
            for (int k = 0; k < recorders.Count; k++)
            {
                using var recorder = recorders[k];
                if (!recorder.Valid) continue;
                var samples = new List<ProfilerRecorderSample>();
                recorder.CopyTo(samples);
                long calls = samples.Sum(x => x.Count);
                if (calls > 0) TestContext.WriteLine(FormattableString.Invariant($"MARKER {labels[k]} calls={calls} ms={samples.Sum(x => x.Value)*1e-6:F4}"));
            }
            Assert.That(rendered, Is.EqualTo(frames));
            Assert.That(finish - begin, Is.EqualTo(frames * .5));
            Assert.That(minCount, Is.GreaterThanOrEqualTo(28500));
            Assert.That(minPhoto, Is.GreaterThanOrEqualTo(24000));
        }
    }
}
