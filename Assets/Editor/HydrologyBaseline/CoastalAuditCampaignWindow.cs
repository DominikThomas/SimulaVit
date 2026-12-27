using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

internal sealed class CoastalAuditCampaignWindow : EditorWindow
{
    [SerializeField] private string seeds = CoastalAuditCampaign.DefaultSeeds, outputRoot, directory, profile;
    [SerializeField] private string variants = CoastalAuditCampaign.DefaultVariants, variantDefinitions;
    [SerializeField] private bool showDefinitions;
    [SerializeField] private int replayFloor = -1;
    [SerializeField] private GeodesicCoastalOverlay replayOverlays = GeodesicCoastalOverlay.Isolated |
        GeodesicCoastalOverlay.Unresolved | GeodesicCoastalOverlay.MissingContact | GeodesicCoastalOverlay.Corridors |
        GeodesicCoastalOverlay.CoastalFill | GeodesicCoastalOverlay.CoastalCut;
    private CoastalAuditCampaign.Manifest manifest;
    private CoastalAuditCampaignReports.Thresholds thresholds;
    private string[] profiles = Array.Empty<string>();
    private string message, profileWarning;
    private int selected;
    private bool wasRunning;
    private Vector2 scroll;

    [MenuItem("Tools/Hydrology/Coastal Audit Campaign")]
    private static void Open() => GetWindow<CoastalAuditCampaignWindow>("Coastal Audit Campaign");

    private void OnEnable()
    {
        if (string.IsNullOrEmpty(outputRoot)) outputRoot = CoastalAuditCampaign.DefaultOutput;
        Try(RefreshProfiles);
        if (!string.IsNullOrEmpty(directory)) Try(() => Load(directory));
    }

    private void OnInspectorUpdate()
    {
        bool running = CoastalAuditCampaign.Active != null;
        if (wasRunning && !running && !string.IsNullOrEmpty(directory)) Try(() => Load(directory));
        if (running || wasRunning) Repaint();
        wasRunning = running;
    }

    private void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);
        var active = CoastalAuditCampaign.Active;
        if (active != null)
        {
            EditorGUI.ProgressBar(EditorGUILayout.GetControlRect(), Mathf.Clamp01(active.Fraction), active.Progress);
            if (GUILayout.Button("Cancel")) active.RequestCancel();
            EditorGUILayout.HelpBox("The current synchronous generation stage finishes before cancellation takes effect.", MessageType.Info);
        }
        bool busy = active != null || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling;
        using (new EditorGUI.DisabledScope(busy))
        {
            EditorGUILayout.LabelField("New campaign", EditorStyles.boldLabel);
            if (profiles.Length == 0) EditorGUILayout.HelpBox("Save a named startup profile in New Game → Profiles, then refresh.", MessageType.Info);
            else
            {
                int index = Math.Max(0, Array.IndexOf(profiles, profile));
                string picked = profiles[EditorGUILayout.Popup("Baseline profile", index, profiles)];
                if (picked != profile) Try(() => SelectProfile(picked));
            }
            if (GUILayout.Button("Refresh profiles")) Try(RefreshProfiles);
            if (!string.IsNullOrEmpty(profileWarning)) EditorGUILayout.HelpBox(profileWarning, MessageType.Warning);
            seeds = EditorGUILayout.TextField("Fixed seeds", seeds);
            if (GUILayout.Button("Use seeds 123456 and 283")) seeds = "123456, 283";
            variants = EditorGUILayout.TextField("Variants", variants);
            EditorGUILayout.HelpBox("A is the control, B/C use geological infill, D fills only, and E is the hybrid reference. Sensitivity presets: " +
                CoastalAuditCampaign.SensitivityNames + ". Hybrid selections include a fresh A control.", MessageType.Info);
            if (GUILayout.Button("Use first sensitivity selection"))
            {
                variants = CoastalAuditCampaign.FirstSensitivityVariants;
                seeds = "123456, 283";
            }
            if (GUILayout.Button("Use global terrain fine-detail comparison"))
            {
                variants = CoastalAuditCampaign.FineDetailVariants;
                seeds = "123456, 283";
            }
            if (GUILayout.Button("Use mountain spectrum and elevation contrast comparison"))
            {
                variants = CoastalAuditCampaign.MountainSpectrumVariants;
                seeds = "123456, 283";
            }
            showDefinitions = EditorGUILayout.Foldout(showDefinitions, "Custom sensitivity definitions");
            if (showDefinitions)
            {
                EditorGUILayout.HelpBox("One definition per line, for example XYZ: grade=12 route=10. Keys are grade, barrier, cut (percent), and route, blend (edges). All inherit E.", MessageType.Info);
                variantDefinitions = EditorGUILayout.TextArea(variantDefinitions ?? "", GUILayout.MinHeight(55));
            }
            outputRoot = EditorGUILayout.TextField("Output parent directory", outputRoot);
            if (GUILayout.Button("Choose output parent")) ChooseFolder("Choose output parent", outputRoot, value => outputRoot = value);
            using (new EditorGUI.DisabledScope(profiles.Length == 0))
                if (GUILayout.Button("Start campaign")) Try(Start);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Existing campaign", EditorStyles.boldLabel);
            EditorGUILayout.SelectableLabel(directory ?? "", EditorStyles.textField, GUILayout.Height(EditorGUIUtility.singleLineHeight));
            if (GUILayout.Button("Open campaign folder")) ChooseFolder("Open campaign folder", directory ?? outputRoot, value => Try(() => Load(value)));
            if (manifest != null)
            {
                int complete = manifest.experiments.Count(job => job.status == "complete");
                EditorGUILayout.LabelField($"{manifest.profile} · {complete}/{manifest.experiments.Length} recorded complete");
                if (GUILayout.Button("Resume incomplete campaign")) Try(() => CoastalAuditCampaign.Resume(directory));
                selected = EditorGUILayout.Popup("Experiment", selected,
                    manifest.experiments.Select(job => job.Key + " · " + job.status).ToArray());
                replayOverlays = (GeodesicCoastalOverlay)EditorGUILayout.EnumFlagsField("Replay overlays", replayOverlays);
                replayFloor = Math.Max(-1, EditorGUILayout.IntField("Replay floor vertex (−1 for automatic)", replayFloor));
                if (GUILayout.Button("Replay selected experiment"))
                    Try(() => CoastalAuditCampaign.Replay(directory, manifest.experiments[selected], replayOverlays & GeodesicCoastalOverlay.All, replayFloor));
                if (StageUtility.GetCurrentStage() is CoastalAuditReplayStage && GUILayout.Button("Close replay"))
                    StageUtility.GoToMainStage();
                if (GUILayout.Button("Show output in Explorer")) EditorUtility.RevealInFinder(directory);
                DrawAnalysis();
            }
        }
        if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.Info);
        EditorGUILayout.EndScrollView();
    }

    private void DrawAnalysis()
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Post-processing", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("Zero leaves a limit unset. Coastal counts require a maximum diameter and a distance or edge limit. Inland counts use both inland limits.", MessageType.Info);
        thresholds.maxDiameterPercentOfRadius = NonnegativeField("Maximum coastal diameter (% radius)", thresholds.maxDiameterPercentOfRadius);
        thresholds.maxPrimaryDistance = NonnegativeField("Maximum coast distance (planet units)", thresholds.maxPrimaryDistance);
        thresholds.maxPrimaryEdges = Math.Max(0, EditorGUILayout.IntField("Maximum edges to primary ocean", thresholds.maxPrimaryEdges));
        thresholds.maxDepth = NonnegativeField("Maximum coastal depth (planet units)", thresholds.maxDepth);
        thresholds.maxBarrier = NonnegativeField("Maximum coastal barrier (planet units)", thresholds.maxBarrier);
        thresholds.minInlandDiameterPercentOfRadius = NonnegativeField("Minimum inland diameter (% radius)", thresholds.minInlandDiameterPercentOfRadius);
        thresholds.minInlandPrimaryEdges = Math.Max(0, EditorGUILayout.IntField("Minimum inland edges to primary ocean", thresholds.minInlandPrimaryEdges));
        if (GUILayout.Button("Save limits and rebuild reports")) Try(() =>
        {
            using var guard = File.Open(Path.Combine(directory, "campaign.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            CoastalAuditCampaign.WriteJson(CoastalAuditCampaignReports.ThresholdPath(directory), thresholds);
            CoastalAuditCampaignReports.Build(directory);
            message = "Reports rebuilt from stored experiments.";
        });
    }

    private static float NonnegativeField(string name, float previous)
    {
        float value = EditorGUILayout.FloatField(name, previous);
        return float.IsFinite(value) ? Mathf.Max(0f, value) : previous;
    }

    private static void ChooseFolder(string title, string initial, Action<string> accept)
    {
        string value = EditorUtility.OpenFolderPanel(title, initial ?? "", "");
        if (!string.IsNullOrEmpty(value)) accept(value);
    }

    private void Start()
    {
        string created = CoastalAuditCampaign.Create(profile, outputRoot, CoastalAuditCampaign.ParseSeeds(seeds),
            CoastalAuditCampaign.ParseVariants(variants), variantDefinitions);
        Load(created);
        CoastalAuditCampaign.Resume(directory);
    }

    private void Load(string path)
    {
        var loaded = CoastalAuditCampaign.LoadManifest(path);
        var savedLimits = CoastalAuditCampaignReports.Settings(path);
        directory = Path.GetFullPath(path);
        manifest = loaded;
        thresholds = savedLimits;
        selected = Mathf.Clamp(selected, 0, loaded.experiments.Length - 1);
    }

    private void RefreshProfiles()
    {
        profiles = CoastalAuditCampaign.Profiles.List();
        SelectProfile(profiles.Contains(profile) ? profile : profiles.FirstOrDefault());
    }

    private void SelectProfile(string name)
    {
        profile = name;
        profileWarning = CoastalAuditCampaign.ProfileWarning(name);
    }

    private void Try(Action action)
    {
        try { message = null; action(); }
        catch (Exception ex) { message = ex.Message; Debug.LogException(ex); }
    }
}
