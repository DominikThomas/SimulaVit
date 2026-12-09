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
    internal static readonly string DefaultOutput = Path.GetFullPath("Artifacts/CoastalAuditCampaign");
    internal static Runner Active { get; private set; }

    [Serializable]
    internal sealed class Manifest
    {
        public int version = 1;
        public string profile, startedUtc, updatedUtc, revision, sourceFingerprint, unityVersion, sceneHash;
        public string cachePolicy = "Persistent geodesic snapshots bypassed; immutable geometry caches reusable";
        public string warning;
        public Experiment[] experiments;
    }

    [Serializable]
    internal sealed class Experiment
    {
        public int seed, attempts;
        public string variant, configurationHash, status = "pending", error, stage;
        internal string Key => seed.ToString(CultureInfo.InvariantCulture) + "-" + variant;
    }

    [Serializable]
    internal sealed class Measurement
    {
        public string configurationHash, sourceFingerprint, completedUtc;
        public double generationMs, generationIncludingAuditMs;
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
        var variants = (text ?? "").Where(c => !char.IsWhiteSpace(c) && c != ',')
            .Select(c => char.ToUpperInvariant(c).ToString()).Distinct().OrderBy(c => c, StringComparer.Ordinal).ToArray();
        if (variants.Length == 0 || variants.Any(v => v != "A" && v != "B" && v != "C"))
            throw new ArgumentException("Select one or more variants from A, B and C.");
        return variants;
    }

    internal static string Create(string profile, string outputRoot, int[] seeds, string[] variants)
    {
        RequireIdleEditor();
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
            experiments = (from seed in seeds from variant in variants select new Experiment { seed = seed, variant = variant }).ToArray(),
            warning = BaselineWarning(baseline, world.Planet)
        };
        string directory = Path.Combine(Path.GetFullPath(outputRoot),
            DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(directory);
        Write(Path.Combine(directory, "baseline-profile.json"), originalProfile);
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
            configuration.infillExcludedInlandBasins = experiment.variant != "A";
            if (configuration.infillExcludedInlandBasins)
                configuration.basinInfillLimits = new GeodesicBasinInfillLimits
                {
                    totalArea = .08f, liftFraction = experiment.variant == "B" ? .20f : .05f, transitionGrade = .35f
                };
            configuration.coastalAudit = new GeodesicCoastalAuditSettings { enabled = true };
            string json = SimulationStartupController.SerializeSavedConfig(configuration, true);
            experiment.configurationHash = Hash(json);
            Write(ConfigPath(directory, experiment), json);
        }
        SaveManifest(directory, manifest);
        if (!string.IsNullOrEmpty(manifest.warning)) Debug.LogWarning("[CoastalAuditCampaign] " + manifest.warning);
        return directory;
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
        if (!configuration.excludeSmallDisconnectedSeas) warnings.Add("Inland-sea exclusion is disabled, so existing infill has no excluded basins to process.");
        if (!configuration.enableGeodesicRivers) warnings.Add("Rivers are disabled, so rendered-contact evidence will be unavailable.");
        if (!configuration.generateHydrologicalLakes) warnings.Add("Lakes are disabled, so the existing sediment corridor path will not run.");
        if (planet != null && !planet.enableOcean) warnings.Add("Ocean rendering is disabled in the scene.");
        return string.Join(" ", warnings);
    }

    internal static void Resume(string directory, Action<bool> batchCompletion = null) =>
        Start(new Runner(Path.GetFullPath(directory), null, GeodesicCoastalOverlay.None, batchCompletion));

    internal static void Replay(string directory, Experiment experiment, GeodesicCoastalOverlay overlays) =>
        Start(new Runner(Path.GetFullPath(directory), experiment.Key, overlays, null));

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
            string directory = Get("-coastalResume") ?? Create(
                Get("-coastalProfile") ?? throw new ArgumentException("Supply -coastalProfile or -coastalResume."),
                Get("-coastalOutput") ?? DefaultOutput, ParseSeeds(Get("-coastalSeeds") ?? DefaultSeeds),
                ParseVariants(Get("-coastalVariants") ?? "ABC"));
            Debug.Log("[CoastalAuditCampaign] Output " + Path.GetFullPath(directory));
            Resume(directory, success => EditorApplication.Exit(success ? 0 : 1));
        }
        catch (Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); }
    }

    internal static Manifest LoadManifest(string directory)
    {
        var value = Read<Manifest>(Path.Combine(directory, "campaign.json"));
        if (value == null || value.version != 1 || value.experiments == null || value.experiments.Length == 0 ||
            value.experiments.Any(j => j == null || (j.variant != "A" && j.variant != "B" && j.variant != "C")) ||
            value.experiments.Select(j => j.Key).Distinct().Count() != value.experiments.Length)
            throw new InvalidDataException("Invalid or incompatible coastal campaign manifest.");
        return value;
    }

    internal static Measurement ReadComplete(string directory, Manifest manifest, Experiment experiment)
    {
        string path = ResultPath(directory, experiment);
        if (!File.Exists(path)) return null;
        var value = Read<Measurement>(path);
        return value?.audit?.stages?.Length == 5 && value.audit.terminals != null && value.audit.seed == experiment.seed &&
            !string.IsNullOrEmpty(value.audit.displacedHash) && value.configurationHash == experiment.configurationHash &&
            value.sourceFingerprint == manifest.sourceFingerprint ? value : null;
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
                if (!Transferred) Planet.ReleaseCoastalCampaignPreview();
            }
            finally { if (!Transferred && Scene.IsValid()) EditorSceneManager.ClosePreviewScene(Scene); }
        }
    }

    internal sealed class Runner
    {
        private readonly string directory, replay;
        private readonly GeodesicCoastalOverlay overlays;
        private readonly Action<bool> batchCompletion;
        private readonly FileStream campaignLock;
        private readonly Manifest manifest;
        private readonly Stopwatch work = new Stopwatch();
        private readonly Queue<Experiment> pending;
        private World world;
        private Experiment current;
        private IEnumerator<PlanetGenerationProgress> stages;
        private GeodesicCoastalAuditResult result;
        private UnityEngine.Random.State previewRandom;
        private bool cancel;
        internal string DirectoryPath => directory;
        internal string Progress => current == null ? "Preparing campaign" : current.Key + " · " + current.stage;
        internal float Fraction => replay != null ? .5f :
            (float)(manifest.experiments.Length - pending.Count - (current == null ? 0 : 1)) / manifest.experiments.Length;

        internal Runner(string directory, string replay, GeodesicCoastalOverlay overlays, Action<bool> batchCompletion)
        {
            RequireIdleEditor();
            this.directory = directory; this.replay = replay; this.overlays = overlays; this.batchCompletion = batchCompletion;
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
                if (replay != null)
                {
                    var previous = ReadComplete(directory, manifest, current);
                    if (previous != null && previous.audit.displacedHash != result.displacedHash)
                        throw new InvalidOperationException("Replay displaced terrain differs from the recorded experiment.");
                    ShowReplay();
                    Finish(true, buildReports: false);
                    return;
                }
                // Check same-seed initial inputs as experiments finish. Reports also
                // enforce this gate when rebuilt independently of the runner.
                foreach (var other in manifest.experiments.Where(j => j.seed == current.seed && j.variant != current.variant && j.status == "complete"))
                {
                    var recorded = ReadComplete(directory, manifest, other);
                    if (recorded != null && (result.displacedHash != recorded.audit.displacedHash ||
                        result.topologyHash != recorded.audit.topologyHash || result.oceanMaskHash != recorded.audit.oceanMaskHash))
                        Debug.LogWarning($"[CoastalAuditCampaign] Initial fingerprints differ for {other.Key} and {current.Key}. Results will be stored and the spatial pair withheld.");
                }
                WriteJson(ResultPath(directory, current), new Measurement
                {
                    audit = result, completedUtc = Utc(), configurationHash = current.configurationHash,
                    sourceFingerprint = manifest.sourceFingerprint, generationIncludingAuditMs = work.Elapsed.TotalMilliseconds,
                    generationMs = Math.Max(0d, work.Elapsed.TotalMilliseconds - result.auditMs)
                });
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
            if (Hash(json) != job.configurationHash) throw new InvalidDataException("Stored experiment configuration was changed.");
            world = new World();
            var config = SimulationStartupController.DeserializeSavedConfig(json, world.Defaults);
            if (replay != null) config.coastalAudit.overlays = overlays;
            world.Planet.CaptureCoastalAuditResult = value => result = value;
            stages = world.Startup.GenerateCoastalCampaignPlanet(config).GetEnumerator();
            var previousRandom = UnityEngine.Random.state;
            UnityEngine.Random.InitState(job.seed);
            previewRandom = UnityEngine.Random.state;
            UnityEngine.Random.state = previousRandom;
            work.Reset();
        }

        private void ShowReplay()
        {
            var replayStage = ScriptableObject.CreateInstance<CoastalAuditReplayStage>();
            replayStage.title = "Coastal replay " + current.Key;
            replayStage.preparedScene = world.Scene;
            replayStage.planet = world.Planet;
            StageUtility.GoToStage(replayStage, false);
            if (StageUtility.GetCurrentStage() != replayStage)
                throw new InvalidOperationException("Unity could not open the coastal replay stage.");
            world.Transferred = true;
            var site = CoastalAuditCampaignReports.Representative(result, CoastalAuditCampaignReports.Settings(directory));
            if (site == null || SceneView.lastActiveSceneView == null) return;
            var planet = world.Planet;
            Vector3 outward = planet.transform.TransformDirection(site.direction);
            Vector3 up = Mathf.Abs(Vector3.Dot(outward, Vector3.up)) < .95f ? Vector3.up : Vector3.forward;
            SceneView.lastActiveSceneView.LookAt(planet.transform.TransformPoint(site.direction * result.sea),
                Quaternion.LookRotation(-outward, up), result.radius * .3f);
        }

        private void CloseWorld()
        {
            try { stages?.Dispose(); }
            finally
            {
                stages = null;
                result = null;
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
