using System;
using System.IO;
using UnityEngine;

internal sealed class GeodesicBenchmarkWorkload
{
    public static readonly GeodesicBenchmarkWorkload A10000Basic = new("A10000_Basic", "A_10000_Basic", 10000, 10);
    public static readonly GeodesicBenchmarkWorkload A10000Detailed = new("A10000_Detailed", "A_10000_Basic", 10000, 10, detailed: true);
    public static readonly GeodesicBenchmarkWorkload A1000 = new("A1000_Basic", "A_1000_Basic", 1000, 10);
    public static readonly GeodesicBenchmarkWorkload D2Mixed = new("D2_11000", "D2_10000_Mixed", 11000, 10, mixed: true);
    public static readonly GeodesicBenchmarkWorkload D2Transport = new("D2_1100", "D2_1000_Mixed", 1100, 10, mixed: true);
    public static readonly GeodesicBenchmarkWorkload D2Stress = new("D2_33000", "D2_30000_Mixed", 33000, 1, mixed: true);
    public static readonly GeodesicBenchmarkWorkload D2StressDetailed =
        new("D2_33000_Detailed", D2Stress.Profile, D2Stress.TargetPopulation, D2Stress.Speed, detailed: true, mixed: true);
    public static readonly GeodesicBenchmarkWorkload C10000 = new("C10000_Active", "C_10000_Active_Chemotaxis", 10000, 10, activeHeavy: true);
    public static readonly GeodesicBenchmarkWorkload C10000Detailed =
        new("C10000_Active_Detailed", C10000.Profile, 10000, 10, detailed: true, activeHeavy: true);
    public static readonly GeodesicBenchmarkWorkload[] Matrix =
    {
        A10000Basic, A10000Detailed, A1000, D2Mixed, D2Stress, C10000
    };

    public readonly string Id, Profile;
    public readonly int TargetPopulation, Speed;
    public readonly bool Detailed, Mixed, ActiveHeavy;

    private GeodesicBenchmarkWorkload(string id, string profile, int targetPopulation, int speed,
        bool detailed = false, bool mixed = false, bool activeHeavy = false)
    {
        Id = id;
        Profile = profile;
        TargetPopulation = targetPopulation;
        Speed = speed;
        Detailed = detailed;
        Mixed = mixed;
        ActiveHeavy = activeHeavy;
    }
}

[Serializable]
internal sealed class GeodesicBenchmarkSettings
{
    public int seed = 283;
    public double warmupSimulatedAge = 40;
    public double warmupRealSeconds = 5;
    public double targetSimulatedAge = 350;
    public double minimumMeasuredSimulatedSeconds;
    public double minimumMeasuredRealSeconds = 60;
    public double maximumCaptureRealSeconds = 3600;
    public int repetitions = 1;
    public bool includeBurstSequential;
    public float cameraPitch = 15f;
    public float cameraYaw;
    public float cameraDistance = 24f;
    public double guardRegressionPercent = 5;
    public string revision = "";
    public WorkloadOverride[] workloads = Array.Empty<WorkloadOverride>();

    [Serializable]
    public sealed class WorkloadOverride
    {
        public string id;
        public string profile;
        public int speedMultiplier;
    }

    public static GeodesicBenchmarkSettings Load(string directory, bool smoke, bool headlessScreen = false, bool useOverrides = true)
    {
        var settings = new GeodesicBenchmarkSettings();
        if (headlessScreen) settings.minimumMeasuredRealSeconds = 20;
        string path = Path.Combine(directory, "benchmark-settings.json");
        if (useOverrides && File.Exists(path)) JsonUtility.FromJsonOverwrite(File.ReadAllText(path), settings);
        if (smoke)
        {
            settings.warmupSimulatedAge = 32;
            settings.warmupRealSeconds = 1;
            settings.targetSimulatedAge = 35;
            settings.minimumMeasuredSimulatedSeconds = 1;
            settings.minimumMeasuredRealSeconds = 2;
            settings.maximumCaptureRealSeconds = Math.Min(600, settings.maximumCaptureRealSeconds);
            settings.repetitions = 1;
            settings.includeBurstSequential = false;
        }

        foreach (double value in new[] { settings.warmupSimulatedAge, settings.warmupRealSeconds, settings.targetSimulatedAge,
            settings.minimumMeasuredSimulatedSeconds, settings.minimumMeasuredRealSeconds, settings.maximumCaptureRealSeconds,
            settings.guardRegressionPercent })
        {
            if (!double.IsFinite(value) || value < 0)
                throw new InvalidDataException("Benchmark ages, durations and regression limit must be finite and nonnegative.");
        }
        if (settings.minimumMeasuredRealSeconds < (smoke ? 2 : headlessScreen ? 20 : 60) || (!smoke && settings.targetSimulatedAge < 350) ||
            settings.maximumCaptureRealSeconds <= settings.warmupRealSeconds + settings.minimumMeasuredRealSeconds ||
            settings.repetitions < 1)
            throw new InvalidDataException("Benchmark measurement minima, timeout or repetition count are invalid.");
        if (!float.IsFinite(settings.cameraPitch) || Mathf.Abs(settings.cameraPitch) > 80f ||
            !float.IsFinite(settings.cameraYaw) || !float.IsFinite(settings.cameraDistance) || settings.cameraDistance <= 0f)
            throw new InvalidDataException("Benchmark camera requires finite angles, pitch within ±80°, and positive distance.");

        settings.workloads ??= Array.Empty<WorkloadOverride>();
        var ids = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        foreach (var workload in settings.workloads)
        {
            if (workload == null || !Array.Exists(GeodesicBenchmarkWorkload.Matrix, item => item.Id == workload.id) || !ids.Add(workload.id))
                throw new InvalidDataException("Each workload override must name a unique benchmark workload ID.");
            if (SimulationSpeedController.NormalizeStartupMultiplier(workload.speedMultiplier) != workload.speedMultiplier)
                throw new InvalidDataException($"Unsupported speed for {workload.id}.");
        }
        return settings;
    }

    public WorkloadOverride For(GeodesicBenchmarkWorkload workload) => Array.Find(workloads, item => item.id == workload.Id);
}
