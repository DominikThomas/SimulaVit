using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

public static class CoastalAuditCampaign
{
    internal const string ScenePath = "Assets/PlanetScene.unity";
    internal const string DefaultSeeds = "123456, 42, 283, 987654, 20261209";
    internal const string DefaultVariants = "ADE";
    internal const string FirstSensitivityVariants = "A,E,G15,R12,M";
    internal const string FineDetailVariants = "T0,T_FINE_HALF,T_FINE_OFF";
    internal const string MountainSpectrumVariants = "T0,T_OCTAVES_5,T_OCTAVES_3,T_CONTRAST_2,T_CONTRAST_115";
    private static readonly HashSet<string> TerrainVariants = new(StringComparer.Ordinal)
    {
        "T0", "T_FINE_HALF", "T_FINE_OFF", "T_CONTINENT_OFF", "T_RIDGE_OFF", "T_WARP_OFF",
        "T_BATHY_OFF", "T_UPLIFT_OFF", "T_SIM_DOWN", "T_RENDER_DOWN",
        "T_OCTAVES_5", "T_OCTAVES_3", "T_CONTRAST_2", "T_CONTRAST_115", "T_H4_C", "T_H4_D"
    };
    private static readonly Dictionary<string, string> SensitivityPresets = new(StringComparer.Ordinal)
    {
        ["G15"] = "grade=15", ["G25"] = "grade=25", ["R12"] = "route=12", ["R16"] = "route=16",
        ["W3"] = "blend=3", ["B03"] = "barrier=0.3", ["C01"] = "cut=0.1",
        ["M"] = "grade=15 route=12", ["H"] = "grade=25 route=16 blend=3 barrier=0.3 cut=0.1"
    };
    internal static string SensitivityNames => string.Join(", ", SensitivityPresets.Keys);
    internal static readonly string DefaultOutput = Path.GetFullPath("Artifacts/CoastalAuditCampaign");
    internal static Runner Active { get; private set; }

    [Serializable]
    internal sealed class Manifest
    {
        public int version = 1;
        public string profile, startedUtc, updatedUtc, revision, sourceFingerprint, unityVersion, sceneHash;
        public string cachePolicy = "Persistent geodesic snapshots bypassed; immutable geometry caches reusable";
        public string warning;
        public bool captureNativeHydrology;
        public bool originalRiverPresentation;
        public Experiment[] experiments;
    }

    [Serializable]
    internal sealed class Experiment
    {
        public int seed, attempts;
        public bool globalTerrain;
        public string variant, configurationHash, status = "pending", error, stage;
        internal string Key => seed.ToString(CultureInfo.InvariantCulture) + "-" + variant;
    }

    [Serializable]
    internal sealed class Measurement
    {
        public string configurationHash, sourceFingerprint, completedUtc;
        public double generationMs, generationIncludingAuditMs;
        public long managedBeforeBytes, managedAfterBytes, unityAllocatedBeforeBytes, unityAllocatedAfterBytes, sampledPeakUnityBytes;
        public GeodesicMultiresolutionTerrain.Measurement refinement;
        public GeodesicCoastalAuditResult audit;
    }

    internal static SimulationStartupProfiles Profiles => new SimulationStartupProfiles(Application.persistentDataPath);

    internal static int[] ParseSeeds(string text)
    {
        var seeds = (text ?? "").Split(new[] { ',', ' ', '\r', '\n', '\t', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => int.Parse(s, NumberStyles.Integer, CultureInfo.InvariantCulture)).Distinct().ToArray();
        if (seeds.Length == 0) throw new ArgumentException("Enter at least one fixed seed.");
        return seeds;
    }

    internal static string[] ParseVariants(string text)
    {
        var names = (text ?? "").ToUpperInvariant().Split(new[] { ',', ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        if (names.Length == 1 && names[0].All(c => c is >= 'A' and <= 'E'))
            names = names[0].Select(c => c.ToString()).ToArray(); // Legacy compact selection.
        if (names.Length == 0 || names.Any(v => !ValidVariantName(v)))
            throw new ArgumentException("Enter comma-separated variant names starting with a letter, using A–Z, digits and underscores (up to 24 characters).");
        return names.Distinct().OrderBy(v => v, StringComparer.Ordinal).ToArray();
    }

    private static bool ValidVariantName(string variant) => variant != null && variant.Length is > 0 and <= 24 &&
        variant[0] is >= 'A' and <= 'Z' &&
        variant.All(c => c is (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_');

    private static bool LegacyVariant(string variant) => variant.Length == 1 && variant[0] is >= 'A' and <= 'E';

    private static Dictionary<string, GeodesicCoastalCorrectionSettings> ResolveSensitivityVariants(string definitions)
    {
        var overrides = new Dictionary<string, GeodesicCoastalCorrectionSettings>(StringComparer.Ordinal)
        {
            ["E"] = Hybrid("")
        };
        foreach (var preset in SensitivityPresets) overrides.Add(preset.Key, Hybrid(preset.Value));
        foreach (string line in (definitions ?? "").Split('\n').Select(l => l.Trim()))
        {
            if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
            int colon = line.IndexOf(':');
            string name = colon >= 0 ? line.Substring(0, colon).Trim().ToUpperInvariant() : "";
            if (!ValidVariantName(name) || name.All(c => c is >= 'A' and <= 'E') || overrides.ContainsKey(name) || TerrainVariants.Contains(name))
                throw new ArgumentException("Choose a unique, non-preset variant name followed by a colon. Invalid definition: " + line);
            overrides.Add(name, Hybrid(line.Substring(colon + 1)));
        }
        return overrides;

        static GeodesicCoastalCorrectionSettings Hybrid(string parameters)
        {
            var settings = new GeodesicCoastalCorrectionSettings
            {
                mode = GeodesicCoastalCorrectionMode.FillAndLimitedBreach,
                diameter = .02f, oceanEdges = 4, depth = .001f, lift = .002f, area = .002f,
                grade = .08f, routeEdges = 8, blendEdges = 2, barrier = .001f, cut = .0005f
            };
            var seen = new HashSet<string>();
            foreach (var parameter in parameters.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = parameter.Split('=');
                string key = parts[0].ToLowerInvariant();
                if (parts.Length != 2 || !seen.Add(key) ||
                    !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float value) || !float.IsFinite(value))
                    throw new ArgumentException("Expected a unique key=value override: " + parameter);
                switch (key)
                {
                    case "grade" when value >= 0f && value <= 25f: settings.grade = value * .01f; break;
                    case "barrier" when value >= 0f && value <= .5f: settings.barrier = value * .01f; break;
                    case "cut" when value >= 0f && value <= .2f: settings.cut = value * .01f; break;
                    case "route" when value >= 1 && value <= GeodesicCoastalCorrectionSettings.MaximumRouteEdges && (int)value == value:
                        settings.routeEdges = (int)value; break;
                    case "blend" when value >= 1 && value <= 3 && (int)value == value: settings.blendEdges = (int)value; break;
                    default: throw new ArgumentException("Override out of range or unknown. Use grade 0–25, barrier 0–0.5, cut 0–0.2 (percent), route 1–16 and blend 1–3 (integer edges): " + parameter);
                }
            }
            return settings;
        }
    }

    internal static string Create(string profile, string outputRoot, int[] seeds, string[] variants, string definitions = null,
        bool captureNativeHydrology = false, bool originalRiverPresentation = false)
    {
        RequireIdleEditor();
        var sensitivity = ResolveSensitivityVariants(definitions);
        bool terrainCampaign = variants.Any(TerrainVariants.Contains);
        if (terrainCampaign && variants.Any(v => !TerrainVariants.Contains(v)))
            throw new ArgumentException("Run terrain variants together with T0 in a separate campaign.");
        foreach (string variant in variants)
            if (!LegacyVariant(variant) && !sensitivity.ContainsKey(variant) && !TerrainVariants.Contains(variant))
                throw new ArgumentException("No definition for variant " + variant + ".");
        if (terrainCampaign && !variants.Contains("T0"))
            variants = new[] { "T0" }.Concat(variants).ToArray();
        if (variants.Any(sensitivity.ContainsKey) && !variants.Contains("A"))
            variants = new[] { "A" }.Concat(variants).ToArray();
        using var world = new World();
        var baseline = Profiles.Load(profile, world.Defaults, out _, out string originalProfile);
        baseline = world.Startup.ResolveBenchmarkConfiguration(baseline);
        if (baseline.gridType != PlanetGridType.GeodesicIcosphere)
            throw new InvalidOperationException("The selected profile must use Geodesic Icosphere.");
        var identity = SourceIdentity.Read();
        var manifest = new Manifest
        {
            profile = profile, revision = identity.Revision, sourceFingerprint = identity.Fingerprint,
            unityVersion = Application.unityVersion, sceneHash = identity.SceneHash, startedUtc = Utc(),
            captureNativeHydrology = captureNativeHydrology,
            originalRiverPresentation = originalRiverPresentation,
            experiments = (from seed in seeds from variant in variants
                select new Experiment { seed = seed, variant = variant, globalTerrain = terrainCampaign }).ToArray(),
            warning = BaselineWarning(baseline, world.Planet)
        };
        string directory = Path.Combine(Path.GetFullPath(outputRoot),
            DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(directory);
        Write(Path.Combine(directory, "baseline-profile.json"), originalProfile);
        if (variants.Any(sensitivity.ContainsKey))
            Write(Path.Combine(directory, "sensitivity-definitions.txt"), string.Join("\n", SensitivityPresets.Select(p => "# " + p.Key + ": " + p.Value)) +
                "\n\n# E is the fixed reference. Custom definitions follow.\n" + (definitions ?? ""));
        Write(Path.Combine(directory, "baseline.json"), SimulationStartupController.SerializeSavedConfig(baseline, true));
        Write(Path.Combine(directory, "scene-generator.json"), EditorJsonUtility.ToJson(world.Planet, true));
        var riverSettings = world.Planet.GetComponent<GeodesicRiverSystem>();
        if (riverSettings != null)
            Write(Path.Combine(directory, "scene-rivers.json"), EditorJsonUtility.ToJson(riverSettings, true));
        foreach (var experiment in manifest.experiments)
        {
            var configuration = baseline.Clone();
            configuration.useRandomSeed = false;
            configuration.planetSeed = experiment.seed;
            configuration.coastalAudit = new GeodesicCoastalAuditSettings { enabled = true };
            if (!terrainCampaign)
            {
                configuration.infillExcludedInlandBasins = experiment.variant == "B" || experiment.variant == "C";
                if (configuration.infillExcludedInlandBasins)
                    configuration.basinInfillLimits = new GeodesicBasinInfillLimits
                    {
                        totalArea = .08f, liftFraction = experiment.variant == "B" ? .20f : .05f, transitionGrade = .35f
                    };
                if (sensitivity.TryGetValue(experiment.variant, out var settings)) configuration.coastalCorrection = settings;
                else configuration.coastalCorrection.mode = experiment.variant == "D"
                    ? GeodesicCoastalCorrectionMode.FillOnly : GeodesicCoastalCorrectionMode.Off;
            }
            string json = SimulationStartupController.SerializeSavedConfig(configuration, true);
            experiment.configurationHash = ConfigurationHash(json, experiment);
            Write(ConfigPath(directory, experiment), json);
        }
        SaveManifest(directory, manifest);
        if (!string.IsNullOrEmpty(manifest.warning)) Debug.LogWarning("[CoastalAuditCampaign] " + manifest.warning);
        return directory;
    }

    private static string ConfigurationHash(string json, Experiment job) =>
        job.globalTerrain ? Hash(job.variant + "\n" + json) : Hash(json);

    private static void ConfigureTerrainVariant(string variant, SimulationStartupConfig config, PlanetGenerator planet)
    {
        planet.CaptureGlobalTerrainAudit = true;
        switch (variant)
        {
            case "T_H4_C":
            case "T_H4_D":
                if (config.geodesicSubdivisionLevel != 6 || planet.geodesicRenderSubdivisionLevel != 7 ||
                    config.hydrologyTerrainMode != HydrologyTerrainMode.Visible || config.infillExcludedInlandBasins ||
                    config.coastalCorrection.mode != GeodesicCoastalCorrectionMode.Off ||
                    (planet.GetComponent<GeodesicRiverSystem>()?.tinFilterStrength ?? 0f) != 0f)
                    throw new InvalidOperationException("H4.1 requires the matched 6/7 visible, unfiltered, unconditioned profile.");
                planet.AuditMultiresolution = variant == "T_H4_C" ?
                    GeodesicMultiresolutionMode.Interpolated : GeodesicMultiresolutionMode.Refined;
                break;
            case "T_FINE_HALF": planet.geodesicFineDetailAmplitude *= .5f; break;
            case "T_FINE_OFF": planet.geodesicFineDetailAmplitude = 0f; break;
            case "T_OCTAVES_5": planet.geodesicTerrainOctaves = 5; break;
            case "T_OCTAVES_3": planet.geodesicTerrainOctaves = 3; break;
            case "T_CONTRAST_2": planet.geodesicTerrainHeightContrast = 2f; break;
            case "T_CONTRAST_115": planet.geodesicTerrainHeightContrast = 1.15f; break;
            case "T_CONTINENT_OFF": planet.geodesicContinentAmplitude = 0f; break;
            case "T_RIDGE_OFF": planet.geodesicMountainAmplitude = 0f; break;
            case "T_WARP_OFF": planet.geodesicDomainWarpStrength = 0f; break;
            case "T_BATHY_OFF": planet.geodesicBathymetryStrength = 0f; break;
            case "T_UPLIFT_OFF": config.inlandElevationMagnitude = 0f; break;
            case "T_SIM_DOWN":
                if (config.geodesicSubdivisionLevel == 0)
                    throw new InvalidOperationException("Simulation subdivision is already zero.");
                if (planet.geodesicRenderSubdivisionLevel < config.geodesicSubdivisionLevel)
                    throw new InvalidOperationException("Use a profile whose simulation subdivision does not clamp render subdivision.");
                config.geodesicSubdivisionLevel--;
                break;
            case "T_RENDER_DOWN":
                if (planet.geodesicRenderSubdivisionLevel <= config.geodesicSubdivisionLevel)
                {
                    throw new InvalidOperationException("The render subdivision must be above the simulation subdivision for this variant.");
                }
                planet.geodesicRenderSubdivisionLevel--;
                break;
        }
    }

    internal static string ProfileWarning(string profile)
    {
        if (string.IsNullOrEmpty(profile)) return "";
        var configuration = Profiles.Load(profile, new SimulationStartupConfig(), out _);
        return BaselineWarning(configuration, null);
    }

    private static string BaselineWarning(SimulationStartupConfig configuration, PlanetGenerator planet)
    {
        var warnings = new List<string>();
        if (!configuration.excludeSmallDisconnectedSeas) warnings.Add("Inland-sea exclusion is disabled, so geological infill has no excluded basins to process. Coastal correction remains independent.");
        if (configuration.hydrologyTerrainMode != HydrologyTerrainMode.Visible) warnings.Add("Coastal correction variants require Visible hydrology with zero TIN filtering. The profile will be preserved and correction skipped if incompatible.");
        if (!configuration.enableGeodesicRivers) warnings.Add("Rivers are disabled, so rendered-contact evidence will be unavailable.");
        if (!configuration.generateHydrologicalLakes) warnings.Add("Lakes are disabled, so the existing sediment corridor path will not run.");
        if (planet != null && !planet.enableOcean) warnings.Add("Ocean rendering is disabled in the scene.");
        return string.Join(" ", warnings);
    }

    internal static void Resume(string directory, Action<bool> batchCompletion = null, NativeHydrologyViews views = null) =>
        Start(new Runner(Path.GetFullPath(directory), null, GeodesicCoastalOverlay.None, -1, batchCompletion, views));

    internal static void Replay(string directory, Experiment experiment, GeodesicCoastalOverlay overlays, int floor) =>
        Start(new Runner(Path.GetFullPath(directory), experiment.Key, overlays, floor, null));

    private static void Start(Runner runner)
    {
        Active = runner;
        EditorApplication.update += runner.Tick;
        EditorApplication.quitting += runner.Interrupt;
        AssemblyReloadEvents.beforeAssemblyReload += runner.Interrupt;
        EditorApplication.playModeStateChanged += runner.OnPlayMode;
    }

    private static void RequireIdleEditor()
    {
        if (Active != null || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            throw new InvalidOperationException("Wait for the current campaign or compilation to finish and stay in Edit Mode.");
    }

    // Omit -quit. The update-driven runner exits after its final checkpoint.
    public static void RunBatch()
    {
        try
        {
            var args = Environment.GetCommandLineArgs();
            string Get(string flag)
            {
                int index = Array.IndexOf(args, flag);
                return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
            }
            if (!Application.isBatchMode) throw new InvalidOperationException("RunBatch requires -batchmode.");
            if (args.Contains("-quit")) throw new ArgumentException("Omit -quit. RunBatch exits the Editor on completion.");
            if (Get("-coastalReportOnly") is string reportDirectory)
            {
                string path = Path.GetFullPath(reportDirectory);
                LoadManifest(path);
                using (File.Open(Path.Combine(path, "campaign.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                    CoastalAuditCampaignReports.Build(path);
                EditorApplication.Exit(0);
                return;
            }
            var views = Get("-coastalViewSites") is string viewsPath ? NativeHydrologyViews.Load(viewsPath) : null;
            string directory = Get("-coastalResume") ?? Create(
                Get("-coastalProfile") ?? throw new ArgumentException("Supply -coastalProfile or -coastalResume."),
                Get("-coastalOutput") ?? DefaultOutput, ParseSeeds(Get("-coastalSeeds") ?? DefaultSeeds),
                ParseVariants(Get("-coastalVariants") ?? DefaultVariants),
                Get("-coastalVariantFile") is string definitionFile ? File.ReadAllText(definitionFile) : null,
                args.Contains("-coastalNativeHydrology"), args.Contains("-coastalOriginalRiverPresentation"));
            Debug.Log("[CoastalAuditCampaign] Output " + Path.GetFullPath(directory));
            Resume(directory, success => EditorApplication.Exit(success ? 0 : 1), views);
        }
        catch (Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); }
    }

    internal static Manifest LoadManifest(string directory)
    {
        var value = Read<Manifest>(Path.Combine(directory, "campaign.json"));
        if (value == null || value.version != 1 || value.experiments == null || value.experiments.Length == 0 ||
            value.experiments.Any(j => j == null || !ValidVariantName(j.variant) || j.globalTerrain && !TerrainVariants.Contains(j.variant)) ||
            value.experiments.Select(j => j.Key).Distinct().Count() != value.experiments.Length)
            throw new InvalidDataException("Invalid or incompatible coastal campaign manifest.");
        return value;
    }

    internal static Measurement ReadComplete(string directory, Manifest manifest, Experiment experiment)
    {
        string path = ResultPath(directory, experiment);
        if (!File.Exists(path)) return null;
        var value = Read<Measurement>(path);
        return (value?.audit?.stages?.Length is 5 or 6) && value.audit.terminals != null && value.audit.seed == experiment.seed &&
            !string.IsNullOrEmpty(value.audit.displacedHash) && value.configurationHash == experiment.configurationHash &&
            value.sourceFingerprint == manifest.sourceFingerprint && (!experiment.globalTerrain ||
                value.audit.globalTerrain?.version == GeodesicGlobalTerrainAudit.Version) ? value : null;
    }

    internal static string ConfigPath(string directory, Experiment experiment) =>
        Path.Combine(directory, "experiments", experiment.Key, "configuration.json");
    internal static string ResultPath(string directory, Experiment experiment) =>
        Path.Combine(directory, "experiments", experiment.Key, "audit.json");
    private static void SaveManifest(string directory, Manifest manifest)
    {
        manifest.updatedUtc = Utc();
        WriteJson(Path.Combine(directory, "campaign.json"), manifest);
    }

    internal static T Read<T>(string path) => JsonUtility.FromJson<T>(File.ReadAllText(path));
    internal static void WriteJson(string path, object value) => Write(path, JsonUtility.ToJson(value, true));
    internal static void Write(string path, string value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, value, new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal static string Utc() => DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);

    private static string Hash(string value)
    {
        using var sha = SHA256.Create();
        return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(value)));
    }

    private readonly struct SourceIdentity
    {
        internal readonly string Revision, Fingerprint, SceneHash;
        private SourceIdentity(string revision, string fingerprint, string sceneHash)
        { Revision = revision; Fingerprint = fingerprint; SceneHash = sceneHash; }

        internal static SourceIdentity Read()
        {
            string sceneHash = AssetDatabase.GetAssetDependencyHash(ScenePath).ToString();
            string inputs = Application.unityVersion + "\n" + sceneHash + "\n" + EditorUserBuildSettings.activeBuildTarget;
            try
            {
                string revision = Git("rev-parse HEAD").Trim();
                string diff = Git("-c core.safecrlf=false diff --no-ext-diff --no-textconv --binary HEAD -- Assets Packages ProjectSettings");
                var untracked = Git("ls-files -z --others --exclude-standard -- Assets Packages ProjectSettings")
                    .Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries).OrderBy(p => p, StringComparer.Ordinal);
                using var sha = SHA256.Create();
                var hashes = new StringBuilder(inputs).Append('\n').Append(revision).Append('\n').Append(Hash(diff));
                foreach (string path in untracked)
                {
                    using var file = File.OpenRead(path);
                    hashes.Append('\n').Append(path).Append(' ').Append(Convert.ToBase64String(sha.ComputeHash(file)));
                }
                return new SourceIdentity(revision, Hash(hashes.ToString()), sceneHash);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[CoastalAuditCampaign] Git provenance unavailable. Using scene and loaded assembly identities. " + ex.Message);
                return new SourceIdentity("unavailable", Hash(inputs + typeof(PlanetGenerator).Module.ModuleVersionId +
                    typeof(CoastalAuditCampaign).Module.ModuleVersionId), sceneHash);
            }
        }

        private static string Git(string arguments)
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = "git", Arguments = "--no-optional-locks " + arguments, WorkingDirectory = Path.GetFullPath("."),
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            });
            if (process == null) throw new IOException("Unable to start git.");
            var stderr = process.StandardError.ReadToEndAsync();
            string stdout = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0) throw new IOException(stderr.GetAwaiter().GetResult().Trim());
            return stdout;
        }
    }

    private sealed class World : IDisposable
    {
        internal readonly Scene Scene;
        internal readonly PlanetGenerator Planet;
        internal readonly SimulationStartupController Startup;
        internal readonly SimulationStartupConfig Defaults;
        internal bool Transferred;

        internal World()
        {
            Scene = EditorSceneManager.OpenPreviewScene(ScenePath);
            try
            {
                var roots = Scene.GetRootGameObjects();
                Planet = roots.SelectMany(r => r.GetComponentsInChildren<PlanetGenerator>(true)).Single();
                Startup = roots.SelectMany(r => r.GetComponentsInChildren<SimulationStartupController>(true)).Single();
                Defaults = Startup.CoastalCampaignDefaults(Planet);
            }
            catch { Dispose(); throw; }
        }

        public void Dispose()
        {
            try
            {
                if (Planet == null) return;
                Planet.CaptureCoastalAuditResult = null;
                Planet.ObserveAuditMouthFit = null;
                if (!Transferred) Planet.ReleaseCoastalCampaignPreview();
            }
            finally { if (!Transferred && Scene.IsValid()) EditorSceneManager.ClosePreviewScene(Scene); }
        }
    }

    internal sealed class Runner
    {
        private readonly string directory, replay;
        private readonly GeodesicCoastalOverlay overlays;
        private readonly int replayFloor;
        private readonly Action<bool> batchCompletion;
        private readonly NativeHydrologyViews views;
        private readonly FileStream campaignLock;
        private readonly Manifest manifest;
        private readonly Stopwatch work = new Stopwatch();
        private readonly Queue<Experiment> pending;
        private World world;
        private Experiment current;
        private IEnumerator<PlanetGenerationProgress> stages;
        private GeodesicCoastalAuditResult result;
        private NativeHydrologyCapture nativeHydrology;
        private long managedBefore, unityBefore, unityPeak;
        private UnityEngine.Random.State previewRandom;
        private bool cancel;
        internal string DirectoryPath => directory;
        internal string Progress => current == null ? "Preparing campaign" : current.Key + " · " + current.stage;
        internal float Fraction => replay != null ? .5f :
            (float)(manifest.experiments.Length - pending.Count - (current == null ? 0 : 1)) / manifest.experiments.Length;

        internal Runner(string directory, string replay, GeodesicCoastalOverlay overlays, int replayFloor, Action<bool> batchCompletion,
            NativeHydrologyViews views = null)
        {
            RequireIdleEditor();
            this.directory = directory; this.replay = replay; this.overlays = overlays; this.batchCompletion = batchCompletion;
            this.replayFloor = replayFloor;
            this.views = views;
            manifest = LoadManifest(directory);
            var identity = SourceIdentity.Read();
            if (identity.Fingerprint != manifest.sourceFingerprint || Application.unityVersion != manifest.unityVersion)
                throw new InvalidOperationException("This campaign was created with different source, scene, or Unity inputs. Restore those inputs to resume or replay. Stored results can still be analyzed.");
            campaignLock = File.Open(Path.Combine(directory, "campaign.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            try
            {
                if (replay != null)
                    pending = new Queue<Experiment>(new[] { manifest.experiments.Single(j => j.Key == replay) });
                else
                {
                    foreach (var job in manifest.experiments)
                    {
                        try
                        {
                            if (ReadComplete(directory, manifest, job) != null) job.status = "complete";
                            else if (job.status == "complete" || job.status == "running") job.status = "incomplete";
                        }
                        catch (Exception ex) when (ex is IOException || ex is ArgumentException)
                        {
                            job.status = "incomplete";
                            job.error = "Unreadable saved result: " + ex.Message;
                        }
                    }
                    pending = new Queue<Experiment>(manifest.experiments.Where(j => j.status != "complete"));
                }
            }
            catch { campaignLock.Dispose(); throw; }
        }

        internal void RequestCancel() => cancel = true;
        internal void OnPlayMode(PlayModeStateChange change) { if (change == PlayModeStateChange.ExitingEditMode) Interrupt(); }
        internal void Interrupt()
        {
            if (Active != this) return;
            if (current != null && replay == null) current.status = "incomplete";
            Finish(false, buildReports: false);
        }

        internal void Tick()
        {
            if (Active != this) return;
            try
            {
                if (cancel)
                {
                    if (current != null && replay == null) current.status = "cancelled";
                    Finish(false, buildReports: replay == null);
                    return;
                }
                if (current == null)
                {
                    if (pending.Count == 0)
                    {
                        Finish(manifest.experiments.All(j => j.status == "complete"), buildReports: replay == null);
                        return;
                    }
                    Begin(pending.Dequeue());
                    return;
                }
                work.Start();
                bool more;
                var previousRandom = UnityEngine.Random.state;
                try
                {
                    UnityEngine.Random.state = previewRandom;
                    more = stages.MoveNext();
                    unityPeak = Math.Max(unityPeak, UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong());
                    previewRandom = UnityEngine.Random.state;
                }
                finally
                {
                    UnityEngine.Random.state = previousRandom;
                    work.Stop();
                }
                if (more)
                {
                    var progress = stages.Current;
                    current.stage = progress.PassCount > 0 ? $"{progress.Stage} {progress.Pass}/{progress.PassCount}" : progress.Stage.ToString();
                    return;
                }
                if (result == null || result.seed != current.seed)
                    throw new InvalidOperationException("Production generation did not return a structured coastal audit for this seed.");
                if (current.globalTerrain && result.globalTerrain == null)
                    throw new InvalidOperationException("The terrain variant did not return a global audit.");
                if (replay != null)
                {
                    var previous = ReadComplete(directory, manifest, current);
                    if (previous != null && (previous.audit.displacedHash != result.displacedHash ||
                        previous.audit.topologyHash != result.topologyHash || previous.audit.oceanMaskHash != result.oceanMaskHash))
                        throw new InvalidOperationException("Replay initial terrain, topology or ocean mask differs from the recorded experiment.");
                    ShowReplay();
                    Finish(true, buildReports: false);
                    return;
                }
                // Check same-seed initial inputs as experiments finish. Reports also
                // enforce this gate when rebuilt independently of the runner.
                foreach (var other in manifest.experiments.Where(j => !current.globalTerrain &&
                    j.seed == current.seed && j.variant != current.variant && j.status == "complete"))
                {
                    var recorded = ReadComplete(directory, manifest, other);
                    if (recorded != null && (result.displacedHash != recorded.audit.displacedHash ||
                        result.topologyHash != recorded.audit.topologyHash || result.oceanMaskHash != recorded.audit.oceanMaskHash))
                        Debug.LogWarning($"[CoastalAuditCampaign] Initial fingerprints differ for {other.Key} and {current.Key}. Results will be stored and the spatial pair withheld.");
                }
                if (nativeHydrology != null)
                {
                    long managedAfter = GC.GetTotalMemory(false);
                    long unityAfter = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
                    nativeHydrology.Write(Path.Combine(Path.GetDirectoryName(ResultPath(directory, current)), "native-hydrology.json"), result);
                    WriteMeasurement(managedAfter, unityAfter);
                }
                else WriteMeasurement(GC.GetTotalMemory(false), UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong());
                current.status = "complete";
                current.error = null;
                SaveManifest(directory, manifest);
                CloseWorld();
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                try
                {
                    if (current == null || replay != null) { Finish(false, buildReports: false); return; }
                    current.status = "failed";
                    current.error = ex.Message;
                    Write(Path.Combine(Path.GetDirectoryName(ConfigPath(directory, current)), $"error-{current.attempts}.txt"),
                        Utc() + "\n" + current.stage + "\n" + ex);
                    SaveManifest(directory, manifest);
                    CloseWorld();
                }
                catch (Exception failure) { Debug.LogException(failure); Finish(false, buildReports: false); }
            }
        }

        private void WriteMeasurement(long managedAfter, long unityAfter)
        {
            string path = ResultPath(directory, current);
            views?.Capture(current.Key, world.Planet, world.Scene, result, Path.GetDirectoryName(path));
            WriteJson(path, new Measurement
            {
                audit = result, completedUtc = Utc(), configurationHash = current.configurationHash,
                sourceFingerprint = manifest.sourceFingerprint, generationIncludingAuditMs = work.Elapsed.TotalMilliseconds,
                generationMs = Math.Max(0d, work.Elapsed.TotalMilliseconds - result.auditMs),
                managedBeforeBytes = managedBefore, managedAfterBytes = managedAfter,
                unityAllocatedBeforeBytes = unityBefore, unityAllocatedAfterBytes = unityAfter,
                sampledPeakUnityBytes = unityPeak, refinement = world.Planet.AuditRefinement
            });
        }

        private void Begin(Experiment job)
        {
            current = job;
            job.stage = "Opening preview scene";
            if (replay == null)
            {
                job.attempts++;
                job.status = "running";
                SaveManifest(directory, manifest);
            }
            string json = File.ReadAllText(ConfigPath(directory, job));
            if (ConfigurationHash(json, job) != job.configurationHash) throw new InvalidDataException("Stored experiment configuration was changed.");
            world = new World();
            var config = SimulationStartupController.DeserializeSavedConfig(json, world.Defaults);
            if (job.globalTerrain) ConfigureTerrainVariant(job.variant, config, world.Planet);
            world.Planet.AuditOriginalRiverPresentation = manifest.originalRiverPresentation;
            if (replay != null) config.coastalAudit.overlays = overlays;
            else if (views != null) config.coastalAudit.overlays = NativeHydrologyViews.Overlays;
            if (manifest.captureNativeHydrology && replay == null)
                nativeHydrology = new NativeHydrologyCapture(world.Planet);
            world.Planet.CaptureCoastalAuditResult = value => result = value;
            stages = world.Startup.GenerateCoastalCampaignPlanet(config).GetEnumerator();
            var previousRandom = UnityEngine.Random.state;
            UnityEngine.Random.InitState(job.seed);
            previewRandom = UnityEngine.Random.state;
            UnityEngine.Random.state = previousRandom;
            work.Reset();
            managedBefore = GC.GetTotalMemory(false);
            unityPeak = unityBefore = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
        }

        private void ShowReplay()
        {
            var geometry = IcosphereRenderGeometryCache.GetOrBuild(result.renderSubdivision);
            if (replayFloor >= geometry.VertexCount)
                throw new ArgumentOutOfRangeException(nameof(replayFloor), "The selected floor vertex is outside this render topology.");
            Vector3 direction = replayFloor >= 0 ? geometry.UnitVertices[replayFloor] :
                CoastalAuditCampaignReports.Representative(result, CoastalAuditCampaignReports.Settings(directory))?.direction ?? Vector3.zero;
            var replayStage = ScriptableObject.CreateInstance<CoastalAuditReplayStage>();
            replayStage.title = "Coastal replay " + current.Key;
            replayStage.preparedScene = world.Scene;
            replayStage.planet = world.Planet;
            StageUtility.GoToStage(replayStage, false);
            if (StageUtility.GetCurrentStage() != replayStage)
                throw new InvalidOperationException("Unity could not open the coastal replay stage.");
            world.Transferred = true;
            if (direction == Vector3.zero || SceneView.lastActiveSceneView == null) return;
            var planet = world.Planet;
            Vector3 outward = planet.transform.TransformDirection(direction);
            Vector3 up = Mathf.Abs(Vector3.Dot(outward, Vector3.up)) < .95f ? Vector3.up : Vector3.forward;
            SceneView.lastActiveSceneView.LookAt(planet.transform.TransformPoint(direction * result.sea),
                Quaternion.LookRotation(-outward, up), result.radius * .3f);
        }

        private void CloseWorld()
        {
            try { stages?.Dispose(); }
            finally
            {
                stages = null;
                result = null;
                nativeHydrology = null;
                current = null;
                world?.Dispose();
                world = null;
            }
        }

        private void Finish(bool success, bool buildReports)
        {
            EditorApplication.update -= Tick;
            EditorApplication.quitting -= Interrupt;
            AssemblyReloadEvents.beforeAssemblyReload -= Interrupt;
            EditorApplication.playModeStateChanged -= OnPlayMode;
            Active = null;
            try
            {
                CloseWorld();
                if (replay == null)
                {
                    SaveManifest(directory, manifest);
                    if (buildReports) CoastalAuditCampaignReports.Build(directory);
                }
            }
            catch (Exception ex) { Debug.LogException(ex); success = false; }
            finally { campaignLock.Dispose(); }
            Debug.Log($"[CoastalAuditCampaign] {(success ? "Finished" : "Incomplete")} {directory}");
            batchCompletion?.Invoke(success);
        }
    }
}
