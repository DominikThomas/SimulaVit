using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

[DefaultExecutionOrder(-2000)]
public partial class SimulationStartupController : MonoBehaviour
{
    private const float AxisTiltMinDegrees = 0f;
    private const float AxisTiltMaxDegrees = 90f;
    private const float DayLengthMinSeconds = 10f;
    private const float DayLengthMaxSeconds = 2000f;
    private const float YearLengthMinDays = 1f;
    private const float YearLengthMaxDays = 500f;
    private const float BaseTempMinKelvin = 200f;
    private const float BaseTempMaxKelvin = 330f;
    private const float InsolationGainMin = 0f;
    private const float InsolationGainMax = 120f;
    private const float InitialAtmosphereMin = 0f;
    private const float InitialCO2Max = 20f;
    private const float InitialO2Max = 10f;
    private const float InitialCH4Max = 10f;
    private const float InitialFe2Min = 0f;
    private const float InitialFe2Max = 20f;
    private const float VentPerTickMin = 0f;
    private const float VentH2MaxPerTick = 0.25f;
    private const float VentH2SMaxPerTick = 0.25f;
    private const float VentCO2MaxPerTick = 1f;
    public const float GeodesicVentPhysicalMaxPerSecond = 1000f;
    private const int InitialSpawnMin = 0;
    private const int InitialSpawnMax = 10000;
    private const int SavedStartupConfigVersion = 25;
    public const float NormalAtmospherePressureMaxBar = 5f;
    public const float DenseAtmospherePressureMaxBar = 600f;
    public const float DefaultApproximateThermalIntervalSeconds = 2f;
    public const float DefaultResourceTransportIntervalSeconds = 5f;
    public const float DefaultChemistryTelemetryIntervalSimSeconds = 0f;
    internal static readonly float[] BiologicalStepPresets = { ReplicatorSimulationPipeline.BenchmarkStepSeconds, 0.1f, 0.2f, 0.5f, 1f };
    public static readonly float[] ApproximateThermalIntervalPresets = { 0.5f, 1f, 2f, 5f };
    public static readonly float[] ResourceTransportIntervalPresets = { 1f, 2f, 5f, 10f };

    [Header("Startup Config")]
    [SerializeField] private SimulationStartupConfig defaults = new SimulationStartupConfig();
    [SerializeField] private SimulationStartupConfig currentConfig = new SimulationStartupConfig();

    [Header("Startup Config Persistence")]
    [SerializeField] private bool loadSavedStartupConfig = true;
    [SerializeField] private bool saveStartupConfigOnStart = true;
    [SerializeField] private bool logAppliedStartupConfig = true;
    [SerializeField] private string savedConfigFileName = "startup_config.json";

    [Header("References")]
    [SerializeField] private PlanetGenerator planetGenerator;
    [SerializeField] private PlanetResourceMap planetResourceMap;
    [SerializeField] private VentVisualizer ventVisualizer;
    [SerializeField] private ReplicatorManager replicatorManager;
    [SerializeField] private SunSkyRotator sunSkyRotator;
    [SerializeField] private ReplicatorSimulationPipeline simulationPipeline;
    [SerializeField] private SimulationPerformanceAnalyzer performanceAnalyzer;
    [SerializeField] private SimulationSaveLoadService saveLoadService;
    [Tooltip("Overlay used as the persistent setup curtain. If empty, the loading overlay is reused when possible.")]
    [SerializeField] private StartupFadeOverlay setupCurtainOrOverlay;
    [Tooltip("Overlay shown while applying startup config/regenerating and faded out when the world is ready.")]
    [SerializeField] private StartupFadeOverlay loadingOverlay;

    [Header("Screen Roots")]
    [Tooltip("Optional prefab/UI root to show while editing startup settings. If empty, the built-in IMGUI setup panel is used.")]
    [SerializeField] private GameObject startupScreenRoot;
    [Tooltip("Hide assigned runtime HUD roots during setup, then restore their exact previous active states after startup.")]
    [SerializeField] private bool hideRuntimeHudDuringSetup = true;
    [Tooltip("Optional runtime HUD objects that should be hidden during setup and restored after startup. Leave empty to auto-detect common HUD roots and rely on the global setup state for OnGUI HUDs.")]
    [SerializeField] private GameObject[] runtimeHudRoots;
    [Tooltip("Keep a full-screen curtain/overlay visible during setup so the world is covered while controls remain interactive.")]
    [SerializeField] private bool coverWorldDuringSetup = true;
    [Tooltip("Optional world/planet visual roots to disable during setup and restore exactly after startup. Prefer the overlay curtain unless a camera/background still leaks through.")]
    [SerializeField] private GameObject[] worldRootsToHideDuringSetup;
    [Tooltip("Disable assigned worldRootsToHideDuringSetup during setup. Usually unnecessary when coverWorldDuringSetup is enabled.")]
    [SerializeField] private bool hideWorldRootsDuringSetup;

    [Header("Built-in Start Screen UI")]
    [SerializeField] private bool useBuiltInSetupGui = true;
    [SerializeField] private float setupGuiWidth = 960f;
    [SerializeField] private float setupGuiTopPadding = 70f;

    private enum StartupUiState { MainMenu, ConfigScreen, SavePicker }

    private readonly Dictionary<string, SetupNumericEdit> numericFieldEdits = new();
    private Vector2 savePickerScrollPosition;
    private StartupUiState startupUiState;
    private IReadOnlyList<SimulationSaveLoadService.SaveFileInfo> cachedSaveFiles = Array.Empty<SimulationSaveLoadService.SaveFileInfo>();
    private string startScreenStatusMessage;
    private bool startupComplete;
    private bool applyingConfig;
    private bool generationFailed;
    private Coroutine startupRoutine;
    private IEnumerator<PlanetGenerationProgress> startupStages;
    private bool startupSunSuspended;
    private bool startupSunWasEnabled;
    private GUIStyle titleStyle;
    private GUIStyle labelStyle;
    private GUIStyle boxStyle;
    private GUIStyle buttonStyle;
    private readonly Dictionary<GameObject, bool> runtimeHudRootStates = new Dictionary<GameObject, bool>();
    private readonly Dictionary<GameObject, bool> worldRootStates = new Dictionary<GameObject, bool>();
    private bool warnedAboutHudRoots;
    private bool warnedAboutMissingOverlay;
    private bool returningToMainMenu;
    private bool deferredStartupPrepared;

    public static bool IsSetupActive { get; private set; }
    public static bool IsStartupBlockingHud => IsSetupActive;

    public SimulationStartupConfig CurrentConfig => currentConfig;
    public bool StartupComplete => startupComplete;

    private void Awake()
    {
        ResolveReferences();
        CaptureSceneDefaults();
        ResetAllToDefaults();
        if (EcologyPlayerStorage.IsIsolated) saveStartupConfigOnStart = false;
        else LoadSavedStartupConfigIfEnabled();
        ApplyVentVisualSettings();
        PrepareDeferredStartup();
    }

    private IEnumerator Start()
    {
        ResolveReferences();
        PrepareDeferredStartup();
        ShowMainMenu();

        if (coverWorldDuringSetup && setupCurtainOrOverlay == null)
        {
            LogMissingSetupOverlayWarning();
        }

        yield return null;
    }

    private void OnDisable()
    {
        StopPerformanceCapture();
        CancelStartupLoading();
        RestoreBenchmarkSettings();
        RestoreWorldRoots();
        RestoreRuntimeHud();

        if (!startupComplete)
        {
            IsSetupActive = false;
        }
    }

    private void ResolveReferences()
    {
        planetGenerator ??= FindFirstObjectByType<PlanetGenerator>();
        planetResourceMap ??= FindFirstObjectByType<PlanetResourceMap>();
        ventVisualizer ??= FindFirstObjectByType<VentVisualizer>();
        replicatorManager ??= FindFirstObjectByType<ReplicatorManager>();
        sunSkyRotator ??= FindFirstObjectByType<SunSkyRotator>();
        simulationPipeline ??= FindFirstObjectByType<ReplicatorSimulationPipeline>();
        if (performanceAnalyzer == null)
            performanceAnalyzer = FindFirstObjectByType<SimulationPerformanceAnalyzer>();
        saveLoadService ??= FindFirstObjectByType<SimulationSaveLoadService>();
        loadingOverlay ??= FindFirstObjectByType<StartupFadeOverlay>();
        if (loadingOverlay == null && setupCurtainOrOverlay == null)
            loadingOverlay = gameObject.AddComponent<StartupFadeOverlay>();
        setupCurtainOrOverlay ??= loadingOverlay;
        loadingOverlay ??= setupCurtainOrOverlay;
    }

    private void CaptureSceneDefaults()
    {
        if (planetGenerator != null)
        {
            defaults.planetSeed = planetGenerator.randomSeed;
            defaults.useRandomSeed = planetGenerator.useRandomSeed;
            defaults.gridType = planetGenerator.CurrentGridType;
            defaults.cubeSphereResolution = planetGenerator.resolution;
            defaults.geodesicSubdivisionLevel = planetGenerator.geodesicSubdivisionLevel;
        }

        if (sunSkyRotator != null)
        {
            defaults.axisTiltDegrees = sunSkyRotator.axisTiltDegrees;
            defaults.dayLengthSeconds = sunSkyRotator.orbitDegreesPerSecond > 0f
                ? 360f / sunSkyRotator.orbitDegreesPerSecond
                : defaults.dayLengthSeconds;
            defaults.yearLengthInDays = sunSkyRotator.yearLengthInDays;
        }

        if (planetResourceMap != null)
        {
            defaults.baseTempKelvin = planetResourceMap.baseTempKelvin;
            defaults.insolationTempGain = planetResourceMap.insolationTempGain;
            defaults.initialCO2 = planetResourceMap.baselineCO2;
            defaults.initialO2 = planetResourceMap.baselineO2;
            defaults.initialCH4 = planetResourceMap.baselineCH4;
            defaults.initialDissolvedFe2Plus = planetResourceMap.initialDissolvedFe2PlusPerOceanCell;
            defaults.ventH2PerTick = planetResourceMap.ventH2PerTick;
            defaults.ventH2SPerTick = planetResourceMap.ventH2SPerTick;
            defaults.ventCO2PerTick = planetResourceMap.ventCO2PerTick;
            defaults.ventFe2PerTick = planetResourceMap.ventDissolvedFe2PlusPerTick;
        }

        if (replicatorManager != null)
        {
            defaults.initialSpawnCount = replicatorManager.initialSpawnCount;
            defaults.geodesicBiologySpawnDelaySeconds = replicatorManager.geodesicBiologySpawnDelaySeconds;
            defaults.geodesicFounderEmergenceMode = replicatorManager.geodesicFounderEmergenceMode;
            defaults.geodesicFounderMeanIntervalSeconds = replicatorManager.geodesicFounderMeanIntervalSeconds;
            defaults.geodesicFounderOngoingEmergence = replicatorManager.geodesicFounderOngoingEmergence;
            defaults.geodesicFounderOngoingMeanIntervalSeconds = replicatorManager.geodesicFounderOngoingMeanIntervalSeconds;
            defaults.biology ??= new SimulationStartupBiologyConfig();
            defaults.biology.Capture(replicatorManager);
            defaults.simulationSpeedMultiplier = Mathf.Max(1, replicatorManager.ConfiguredSimulationStepsPerFrame);
        }
        if (ventVisualizer != null) defaults.ventVisuals = ventVisualizer.CaptureVisualSettings().Normalized();
        CaptureAdditionalSceneDefaults();
    }

    private void LoadSavedStartupConfigIfEnabled()
    {
        if (!loadSavedStartupConfig)
        {
            return;
        }

        LoadSavedStartupConfig();
    }

    private void PrepareDeferredStartup()
    {
        if (deferredStartupPrepared)
        {
            return;
        }

        deferredStartupPrepared = true;
        Time.timeScale = 1f;

        if (replicatorManager != null)
        {
            replicatorManager.autoStartOnSceneLoad = false;
            replicatorManager.SetSimulationTiming(0);
        }

        if (simulationPipeline != null)
        {
            simulationPipeline.SetSimulationStepsPerFrame(0);
        }

        ClearRuntimePlanetState("startup menu entered");
        Debug.Log("[StartupLifecycle] Startup menu entered; planet not initialized.", this);
    }

    private void ClearRuntimePlanetState(string reason)
    {
        StopPerformanceCapture();
        replicatorManager?.DeinitializeForStartupMenu();
        ventVisualizer?.ClearRuntimeVisuals(reason);
        planetResourceMap?.DeinitializeForStartupMenu(reason);
        planetGenerator?.ClearGeneratedPlanetRuntime();
    }



    public void ShowConfigScreenFromMainMenu()
    {
        startupUiState = StartupUiState.ConfigScreen;
        startScreenStatusMessage = null;
        ShowSetupScreen(true);
        RefreshStartupPanels();
        if (startupScreenRoot == null && selectedSetupTab == SetupTab.Profiles) EnterProfilesTab();
    }

    private void ShowMainMenu()
    {
        startupUiState = StartupUiState.MainMenu;
        hasEnteredStartupMenu = true;
        startScreenStatusMessage = null;
        IsSetupActive = !startupComplete || returningToMainMenu;

        if (startupScreenRoot != null)
        {
            startupScreenRoot.SetActive(false);
        }

        if (IsSetupActive)
        {
            HideRuntimeHudForSetup();
            HideWorldForSetup();

            if (coverWorldDuringSetup)
            {
                if (setupCurtainOrOverlay != null)
                {
                    setupCurtainOrOverlay.ShowSetupCurtain("SimulaVit");
                }
                else
                {
                    LogMissingSetupOverlayWarning();
                }
            }
        }
    }

    public void ExitToMainMenu()
    {
        CancelStartupLoading();
        ResolveReferences();
        returningToMainMenu = true;
        startupComplete = false;
        applyingConfig = false;
        startScreenStatusMessage = null;

        Time.timeScale = 1f;
        replicatorManager?.SetSimulationTiming(0);
        simulationPipeline?.SetSimulationStepsPerFrame(0);
        FindFirstObjectByType<SimulationSpeedController>()?.RefreshFromSimulationTiming();
        FindFirstObjectByType<PlanetCellInspectorController>()?.ClearSelection();
        ClearRuntimePlanetState("returning to main menu");

        ShowMainMenu();
        RestoreBenchmarkSettings();
    }

    public void QuickLoadFromStartScreen()
    {
        ResolveReferences();
        if (saveLoadService != null && saveLoadService.LoadLatestSave())
        {
            CompleteStartupAfterLoadedGame();
        }
        else
        {
            startScreenStatusMessage = "No save files found or latest save failed to load.";
        }
    }

    public void ShowSavePicker()
    {
        startupUiState = StartupUiState.SavePicker;
        IsSetupActive = !startupComplete;
        if (startupScreenRoot != null)
        {
            startupScreenRoot.SetActive(false);
        }
        RefreshSavePicker();
    }

    public void RefreshSavePicker()
    {
        ResolveReferences();
        cachedSaveFiles = saveLoadService != null
            ? saveLoadService.ListSaveFiles()
            : Array.Empty<SimulationSaveLoadService.SaveFileInfo>();
        startScreenStatusMessage = cachedSaveFiles.Count == 0 ? "No save files found." : null;
    }

    public void BackToStartMenu()
    {
        SaveSetupDraft();
        ShowMainMenu();
    }

    public void LoadSaveFromStartScreen(string path)
    {
        ResolveReferences();
        if (saveLoadService != null && saveLoadService.LoadSnapshotFromPath(path))
        {
            CompleteStartupAfterLoadedGame();
        }
        else
        {
            startScreenStatusMessage = $"Failed to load save: {System.IO.Path.GetFileName(path)}";
            Debug.LogError($"[SimulationStartupController] Failed to load selected save: {path}", this);
        }
    }

    public void ExitApplication()
    {
#if UNITY_EDITOR
        EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void CompleteStartupAfterLoadedGame()
    {
        startupUiState = StartupUiState.MainMenu;
        startupComplete = true;
        returningToMainMenu = false;
        applyingConfig = false;
        RestoreWorldRoots();
        RestoreRuntimeHud();
        IsSetupActive = false;
        loadingOverlay?.FadeOut(0.25f);
        BeginPerformanceCapture();
        Debug.Log("[StartupLifecycle] Simulation started.", this);
        replicatorManager?.SetSimulationTiming(1);
        simulationPipeline?.SetSimulationStepsPerFrame(1);
        FindFirstObjectByType<SimulationSpeedController>()?.RefreshFromSimulationTiming();
        FindFirstObjectByType<PlanetCellInspectorController>()?.ClearSelection();
    }

    public void RandomizeSeed()
    {
        currentConfig.useRandomSeed = true;
        currentConfig.planetSeed = GenerateConcreteSeed();
    }

    public void ResetDefaults()
    {
        if (currentConfig == null) currentConfig = new SimulationStartupConfig();
        CopyNormalSettings(defaults ?? new SimulationStartupConfig(), currentConfig);
        visualPreparation = ReplicatorRenderSystem.DefaultPreparationMode;
        NormalizeAtmosphereComposition(currentConfig);
        numericFieldEdits.Clear();
        integerFieldEdits.Clear();
        RefreshStartupPanels();
        if (selectedSetupTab == SetupTab.Profiles) profileModified = HasProfileChanges(currentConfig);
    }

    public void ResetAdvancedToDefaults()
    {
        if (currentConfig == null) currentConfig = new SimulationStartupConfig();
        CopyAdvancedSettings(defaults ?? new SimulationStartupConfig(), currentConfig);
        ResetExperimentSettings();
        ApplyVentVisualSettings();
        numericFieldEdits.Clear();
        integerFieldEdits.Clear();
        RefreshStartupPanels();
    }

    private void ResetAllToDefaults()
    {
        currentConfig = (defaults ?? new SimulationStartupConfig()).Clone();
        NormalizeAtmosphereComposition(currentConfig);
        ResetExperimentSettings();
    }

    private void ResetExperimentSettings() =>
        activeMovement = ResolveProfileExperiments(false, null, ref detailedGeodesicProfiling, ref lifecycleThermalSampling,
            ref lifecycleThermalExecution, ref passiveMovement, ref passiveRadialPose, ref visualPreparation).GetValueOrDefault();

    public static void CopyNormalSettings(SimulationStartupConfig source, SimulationStartupConfig destination)
    {
        if (source == null || destination == null) return;
        destination.planetSeed = source.planetSeed;
        destination.useRandomSeed = source.useRandomSeed;
        destination.gridType = source.gridType;
        destination.simulationSpeedMultiplier = source.simulationSpeedMultiplier;
        destination.cubeSphereResolution = source.cubeSphereResolution;
        destination.axisTiltDegrees = source.axisTiltDegrees;
        destination.dayLengthSeconds = source.dayLengthSeconds;
        destination.yearLengthInDays = source.yearLengthInDays;
        destination.insolationTempGain = source.insolationTempGain;
        destination.initialCO2 = source.initialCO2;
        destination.initialO2 = source.initialO2;
        destination.initialCH4 = source.initialCH4;
        destination.initialAtmospherePressureBar = source.initialAtmospherePressureBar;
        destination.atmosphericCO2Fraction = source.atmosphericCO2Fraction;
        destination.atmosphericO2Fraction = source.atmosphericO2Fraction;
        destination.atmosphericCH4Fraction = source.atmosphericCH4Fraction;
        destination.atmosphericH2Fraction = source.atmosphericH2Fraction;
        destination.atmosphericH2SFraction = source.atmosphericH2SFraction;
        destination.atmosphericN2Bar = source.atmosphericN2Bar;
        destination.atmosphericCO2Bar = source.atmosphericCO2Bar;
        destination.atmosphericO2Bar = source.atmosphericO2Bar;
        destination.atmosphericCH4Bar = source.atmosphericCH4Bar;
        destination.atmosphericH2Bar = source.atmosphericH2Bar;
        destination.atmosphericH2SBar = source.atmosphericH2SBar;
        destination.initialDissolvedFe2Plus = source.initialDissolvedFe2Plus;
        destination.ventClustering = source.ventClustering;
        destination.ventH2PerTick = source.ventH2PerTick;
        destination.ventH2SPerTick = source.ventH2SPerTick;
        destination.ventCO2PerTick = source.ventCO2PerTick;
        destination.ventFe2PerTick = source.ventFe2PerTick;
        destination.geodesicVentProductionMultiplier = source.geodesicVentProductionMultiplier;
        destination.geodesicVentH2PhysicalPerSecond = source.geodesicVentH2PhysicalPerSecond;
        destination.geodesicVentH2SPhysicalPerSecond = source.geodesicVentH2SPhysicalPerSecond;
        destination.geodesicVentCO2PhysicalPerSecond = source.geodesicVentCO2PhysicalPerSecond;
        destination.geodesicVentFe2PhysicalPerSecond = source.geodesicVentFe2PhysicalPerSecond;
        destination.initialSpawnCount = source.initialSpawnCount;
        destination.geodesicTargetOceanCoveragePercent = source.geodesicTargetOceanCoveragePercent;
        destination.enableGeodesicRivers = source.enableGeodesicRivers;
        var previousBiology = destination.biology;
        destination.biology = (source.biology ?? new SimulationStartupBiologyConfig()).Clone();
        if (previousBiology != null)
        {
            destination.biology.enableGeodesicChemotacticSteering = previousBiology.enableGeodesicChemotacticSteering;
            destination.biology.enableGeodesicChemotaxisABDiagnostics = previousBiology.enableGeodesicChemotaxisABDiagnostics;
        }
    }

    public static void CopyAdvancedSettings(SimulationStartupConfig source, SimulationStartupConfig destination)
    {
        if (source == null || destination == null) return;
        destination.geodesicSubdivisionLevel = source.geodesicSubdivisionLevel;
        destination.geodesicSeaLevelControlMode = source.geodesicSeaLevelControlMode;
        destination.geodesicSeaLevelOffset = source.geodesicSeaLevelOffset;
        destination.geodesicOceanWorldMinimumDepth = source.geodesicOceanWorldMinimumDepth;
        destination.excludeSmallDisconnectedSeas = source.excludeSmallDisconnectedSeas;
        destination.minimumOceanComponentAreaFraction = source.minimumOceanComponentAreaFraction;
        destination.hydrologyTerrainMode = source.hydrologyTerrainMode;
        destination.infillExcludedInlandBasins = source.infillExcludedInlandBasins;
        destination.basinInfillLimits = source.basinInfillLimits;
        destination.inlandElevationMagnitude = source.inlandElevationMagnitude;
        destination.enableTerminationValleyCarving = source.enableTerminationValleyCarving;
        destination.valleyCarvingPasses = Mathf.Clamp(source.valleyCarvingPasses, 1, 5);
        destination.maximumValleyCarveDepth = source.maximumValleyCarveDepth;
        destination.minimumValleyCarveRunoff = source.minimumValleyCarveRunoff;
        destination.valleyCarveWidth = source.valleyCarveWidth;
        destination.showValleyCarvingDebug = source.showValleyCarvingDebug;
        destination.riverFlowThreshold = source.riverFlowThreshold;
        destination.majorRiverThreshold = source.majorRiverThreshold;
        destination.colourRiversByUltimateDestination = source.colourRiversByUltimateDestination;
        destination.coastalAudit = source.coastalAudit;
        destination.coastalCorrection = source.coastalCorrection;
        destination.generateHydrologicalLakes = source.generateHydrologicalLakes;
        destination.minimumLakeBasinAreaFraction = source.minimumLakeBasinAreaFraction;
        destination.minimumLakeDepth = source.minimumLakeDepth;
        destination.baseTempKelvin = source.baseTempKelvin;
        destination.terrestrialVentFraction = source.terrestrialVentFraction;
        destination.allowDenseAtmosphere = source.allowDenseAtmosphere;
        destination.atmosphereInventoryPerBar = source.atmosphereInventoryPerBar;
        destination.airSeaExchangeHalfLifeSeconds = source.airSeaExchangeHalfLifeSeconds;
        destination.geodesicBiologySpawnDelaySeconds = source.geodesicBiologySpawnDelaySeconds;
        destination.geodesicFounderEmergenceMode = source.geodesicFounderEmergenceMode;
        destination.geodesicFounderMeanIntervalSeconds = source.geodesicFounderMeanIntervalSeconds;
        destination.geodesicFounderOngoingEmergence = source.geodesicFounderOngoingEmergence;
        destination.geodesicFounderOngoingMeanIntervalSeconds = source.geodesicFounderOngoingMeanIntervalSeconds;
        destination.geodesicBiologicalStepSeconds = source.geodesicBiologicalStepSeconds;
        destination.approximateThermalIntervalSeconds = source.approximateThermalIntervalSeconds;
        destination.geodesicResourceTransportIntervalSeconds = source.geodesicResourceTransportIntervalSeconds;
        destination.chemistryTelemetryIntervalSimSeconds = source.chemistryTelemetryIntervalSimSeconds;
        destination.populationTelemetryIntervalSimSeconds = source.populationTelemetryIntervalSimSeconds;
        destination.ventVisuals = source.ventVisuals;
        destination.enablePerformanceRecording = source.enablePerformanceRecording;
        destination.performanceWriteCsv = source.performanceWriteCsv;
        destination.performanceLogSummaryToConsole = source.performanceLogSummaryToConsole;
        destination.performanceSummaryIntervalSeconds = SimulationPerformanceAnalyzer.NormalizeSummaryInterval(source.performanceSummaryIntervalSeconds);
        destination.performanceAppendTimestampToCsvFileName = source.performanceAppendTimestampToCsvFileName;
    }

    public void StartSimulation()
    {
        if (applyingConfig || generationFailed) return;
        currentConfig.startPaused = false;
        startupRoutine = StartCoroutine(ApplyAndStartRoutine(false));
    }

    public void StartSimulationPaused()
    {
        if (applyingConfig || generationFailed) return;
        currentConfig.startPaused = true;
        startupRoutine = StartCoroutine(ApplyAndStartRoutine(true));
    }

    private IEnumerator ApplyAndStartRoutine(bool keepPaused)
    {
        if (applyingConfig) yield break;
        var startupWatch = System.Diagnostics.Stopwatch.StartNew();
        applyingConfig = true;
        generationFailed = false;
        startupComplete = false;
        StopPerformanceCapture();
        replicatorManager?.SetSimulationTiming(0);
        simulationPipeline?.SetSimulationStepsPerFrame(0);
        if (sunSkyRotator != null)
        {
            startupSunWasEnabled = sunSkyRotator.enabled;
            startupSunSuspended = true;
            sunSkyRotator.enabled = false;
        }
        ShowSetupScreen(false);
        loadingOverlay.ShowLoading();

        // StartSimulation may run from OnGUI, after this frame's coroutine phase.
        // Two null yields guarantee a complete render opportunity before the first work.
        yield return null;
        yield return null;

        startupStages = ApplyStartupStages(keepPaused).GetEnumerator();
        try
        {
            while (true)
            {
                bool hasNext;
                try
                {
                    hasNext = startupStages.MoveNext();
                    if (hasNext) loadingOverlay.ShowGenerationProgress(startupStages.Current);
                }
                catch (Exception exception)
                {
                    ShowGenerationFailure(exception);
                    yield break;
                }
                if (!hasNext)
                {
                    Debug.Log(FormattableString.Invariant($"[StartupLifecycle] startupReadyElapsedMs={startupWatch.Elapsed.TotalMilliseconds:F2} scope=coroutine-start-through-ready-includes-frame-yields-and-publication"), this);
                    break;
                }
                // Report first, then repaint, then execute the next synchronous stage.
                yield return null;
            }
        }
        finally
        {
            startupStages?.Dispose();
            startupStages = null;
            startupRoutine = null;
            planetGenerator?.DiscardGeodesicSnapshot();
        }
    }

    private void CompleteGeneratedStartup(bool keepPaused, int configuredSeed, bool configuredUseRandomSeed, bool modifiedSinceProfile)
    {
        int targetSteps = InitialRequestedMultiplier(currentConfig, keepPaused, defaults.simulationSpeedMultiplier);
        replicatorManager?.SetSimulationTiming(targetSteps);
        simulationPipeline?.SetSimulationStepsPerFrame(targetSteps);
        FindFirstObjectByType<SimulationSpeedController>()?.RefreshFromSimulationTiming();
        startupComplete = true;
        returningToMainMenu = false;
        applyingConfig = false;
        RestoreStartupSun();
        IsSetupActive = false;
        setupCurtainOrOverlay?.HideImmediate();
        loadingOverlay.HideImmediate();
        BeginPerformanceCapture();
        string csvPath = currentConfig.enablePerformanceRecording ? performanceAnalyzer?.ActiveCsvOutputPath : null;
        if (!string.IsNullOrEmpty(csvPath))
        {
            var experiments = new SimulationStartupProfiles.ExperimentSettings(performanceAnalyzer.DetailedGeodesicProfilingActive,
                replicatorManager?.GeodesicLifecycleThermalMode, replicatorManager?.GeodesicLifecycleThermalExecutionMode,
                replicatorManager?.GeodesicPassiveMovementCapture?.Options, replicatorManager?.GeodesicPassiveRadialPoseMode,
                replicatorManager?.GeodesicActiveMovementMode, replicatorManager != null
                    ? replicatorManager.VisualPreparationMode : VisualPreparationExecutionMode.ReferenceManaged);
            try
            {
                WriteStartupCaptureSnapshot(csvPath, currentConfig, configuredSeed, configuredUseRandomSeed, sourceProfileName, modifiedSinceProfile,
                    experiments, planetGenerator, benchmarkEnvironment, benchmarkTimestepPolicy);
            }
            catch (Exception exception) when (IsProfileFileError(exception))
            {
                Debug.LogWarning($"[SimulationPerformanceAnalyzer] Could not write startup configuration snapshot. {exception.Message}", this);
            }
        }
        Debug.Log("[StartupLifecycle] Simulation started.", this);
    }

    private void BeginPerformanceCapture()
    {
        if (!currentConfig.enablePerformanceRecording || performanceAnalyzer == null) return;
        replicatorManager?.SetPerformanceAnalyzer(performanceAnalyzer);
        performanceAnalyzer.BeginCapture(currentConfig.performanceWriteCsv, currentConfig.performanceLogSummaryToConsole,
            currentConfig.performanceSummaryIntervalSeconds, currentConfig.performanceAppendTimestampToCsvFileName,
            detailedGeodesicProfiling && planetGenerator != null && planetGenerator.CurrentGridType == PlanetGridType.GeodesicIcosphere,
            captureOutputDirectory, captureOutputStem, benchmarkFramesPerWindow, benchmarkEnvironment, benchmarkTimestepPolicy,
            benchmarkVisualProfile, benchmarkIncludeWork);
    }

    private void StopPerformanceCapture()
    {
        if (performanceAnalyzer != null) performanceAnalyzer.enabled = false;
    }

    private IEnumerable<PlanetGenerationProgress> ApplyStartupStages(bool keepPaused)
    {
        ClampLoadedConfig(currentConfig);
        int configuredSeed = currentConfig.planetSeed;
        bool configuredUseRandomSeed = currentConfig.useRandomSeed;
        bool modifiedSinceProfile = HasProfileChanges(currentConfig);
        foreach (var progress in ApplyConfigStages(currentConfig)) yield return progress;

        SaveLastUsedStartupConfig();

        if (logAppliedStartupConfig)
        {
            LogStartupConfigApplied(currentConfig, keepPaused, modifiedSinceProfile);
        }

        yield return new PlanetGenerationProgress(PlanetGenerationStage.PreparingPrimordialWorld);
        var biologyWatch = System.Diagnostics.Stopwatch.StartNew();
        if (replicatorManager != null)
            replicatorManager.VisualPreparationMode = currentConfig.gridType == PlanetGridType.GeodesicIcosphere
                ? visualPreparation : VisualPreparationExecutionMode.ReferenceManaged;
        if (currentConfig.gridType == PlanetGridType.LegacyCubeSphere && replicatorManager != null)
        {
            if (replicatorManager.InitializeForSimulation(false))
            {
                replicatorManager.SpawnInitialPopulation();
            }
            else throw new InvalidOperationException("Legacy biology initialization failed.");
        }
        else if (currentConfig.gridType == PlanetGridType.GeodesicIcosphere)
        {
            if (replicatorManager != null && !replicatorManager.InitializeForSimulation(true, lifecycleThermalSampling,
                lifecycleThermalExecution, passiveMovement, passiveRadialPose, activeMovement, currentConfig.geodesicBiologicalStepSeconds))
            {
                throw new InvalidOperationException("Geodesic biology initialization failed.");
            }
        }
        Debug.Log(FormattableString.Invariant($"[StartupLifecycle] biologyInitializationMs={biologyWatch.Elapsed.TotalMilliseconds:F2}"), this);

        yield return new PlanetGenerationProgress(PlanetGenerationStage.AlmostReady);
        // Restore hidden roots under the opaque screen, then let their OnEnable/Start
        // and canvas layout settle for a rendered frame before revealing the simulation.
        RestoreWorldRoots();
        RestoreRuntimeHud();
        yield return new PlanetGenerationProgress(PlanetGenerationStage.AlmostReady);
        if (planetGenerator != null)
            foreach (var progress in planetGenerator.PublishGeodesicSnapshotStages()) yield return progress;
        CompleteGeneratedStartup(keepPaused, configuredSeed, configuredUseRandomSeed, modifiedSinceProfile);
    }

    private void ShowGenerationFailure(Exception exception)
    {
        // Keep the original exception and stack; the screen deliberately shows concise copy.
        Debug.LogException(exception, this);
        startupComplete = false;
        generationFailed = true;
        applyingConfig = false;
        IsSetupActive = true;
        replicatorManager?.SetSimulationTiming(0);
        simulationPipeline?.SetSimulationStepsPerFrame(0);
        HideRuntimeHudForSetup();
        loadingOverlay.ShowFailure(ReturnToConfigurationAfterFailure);
    }

    private void RestoreStartupSun()
    {
        if (!startupSunSuspended) return;
        if (sunSkyRotator != null) sunSkyRotator.enabled = startupSunWasEnabled;
        startupSunSuspended = false;
    }

    private void CancelStartupLoading()
    {
        if (startupRoutine != null) StopCoroutine(startupRoutine);
        startupRoutine = null;
        startupStages?.Dispose();
        startupStages = null;
        planetGenerator?.DiscardGeodesicSnapshot();
        applyingConfig = false;
        generationFailed = false;
        RestoreStartupSun();
        loadingOverlay?.HideImmediate();
    }

    private void ReturnToConfigurationAfterFailure()
    {
        // Reuse the normal menu teardown; never dispose shared terrain caches or assets.
        ExitToMainMenu();
        ShowConfigScreenFromMainMenu();
    }

    private IEnumerable<PlanetGenerationProgress> ApplyConfigStages(SimulationStartupConfig config)
    {
        if (config == null)
        {
            yield break;
        }

        bool requestedRandomSeed = config.useRandomSeed;
        int seed = requestedRandomSeed ? GenerateConcreteSeed() : config.planetSeed;
        config.planetSeed = seed;

        // Bind the selected visual settings before either rendering path creates its outlets.
        ApplyVentVisualSettings();

        simulationPipeline?.ResetClockForNewSimulation();
        replicatorManager?.ClearPopulation();

        foreach (var progress in GenerateConfiguredPlanetStages(config, seed, requestedRandomSeed, "New Game startup selection"))
            yield return progress;

        if (requestedRandomSeed)
        {
            config.useRandomSeed = false;
        }

        yield return new PlanetGenerationProgress(PlanetGenerationStage.PreparingPrimordialWorld);
        ApplyConfigAfterPlanetGeneration(config);
    }

    private IEnumerable<PlanetGenerationProgress> GenerateConfiguredPlanetStages(SimulationStartupConfig config,
        int seed, bool requestedRandomSeed, string reason)
    {
        if (sunSkyRotator != null)
        {
            sunSkyRotator.ApplyStartupTiming(config.axisTiltDegrees, config.dayLengthSeconds, config.yearLengthInDays);
        }

        if (planetGenerator != null)
        {
            planetGenerator.ApplyStartupSeed(seed, requestedRandomSeed);
            planetGenerator.ApplyStartupGrid(config.gridType, config.cubeSphereResolution, config.geodesicSubdivisionLevel);
            planetGenerator.geodesicSeaLevelControlMode = config.geodesicSeaLevelControlMode;
            planetGenerator.geodesicTargetOceanCoveragePercent = config.geodesicTargetOceanCoveragePercent;
            planetGenerator.geodesicSeaLevelOffset = config.geodesicSeaLevelOffset;
            planetGenerator.geodesicOceanWorldMinimumDepth = config.geodesicOceanWorldMinimumDepth;
            planetGenerator.enableGeodesicRivers = config.enableGeodesicRivers;
            if (config.gridType == PlanetGridType.GeodesicIcosphere)
            {
                planetGenerator.GetComponent<GeodesicSurfaceTemperatureField>()?.SetStartupTemperatureParameters(config.baseTempKelvin, config.insolationTempGain);
                planetGenerator.GetComponent<GeodesicSurfaceTemperatureField>()?.SetStartupApproximateUpdateInterval(config.approximateThermalIntervalSeconds);
                planetGenerator.GetComponent<GeodesicOceanResourceField>()?.SetStartupConcentrations(config.initialCO2, config.initialO2, config.initialCH4, config.initialDissolvedFe2Plus);
                planetGenerator.GetComponent<GeodesicOceanResourceField>()?.SetStartupPhysicalVentRates(
                    config.geodesicVentH2PhysicalPerSecond, config.geodesicVentH2SPhysicalPerSecond,
                    config.geodesicVentCO2PhysicalPerSecond, config.geodesicVentFe2PhysicalPerSecond,
                    config.geodesicVentProductionMultiplier);
                planetGenerator.GetComponent<GeodesicOceanResourceField>()?.SetStartupVentGeography(config.ventClustering, config.terrestrialVentFraction);
                planetGenerator.GetComponent<GeodesicOceanResourceField>()?.SetStartupTransportInterval(config.geodesicResourceTransportIntervalSeconds);
                planetGenerator.GetComponent<GeodesicOceanResourceField>()?.SetStartupChemistryTelemetryInterval(config.chemistryTelemetryIntervalSimSeconds);
                GeodesicAtmosphereField atmosphere = planetGenerator.GetComponent<GeodesicAtmosphereField>();
                atmosphere?.Configure(config.atmosphereInventoryPerBar, config.atmosphericN2Bar, config.atmosphericCO2Bar, config.atmosphericO2Bar, config.atmosphericCH4Bar, config.atmosphericH2Bar, config.atmosphericH2SBar);
                planetGenerator.GetComponent<GeodesicAirSeaGasExchange>()?.SetCommonHalfLife(config.airSeaExchangeHalfLifeSeconds);
            }
            planetGenerator.excludeSmallDisconnectedSeas = config.excludeSmallDisconnectedSeas;
            planetGenerator.minimumOceanComponentAreaFraction = GeodesicOceanConnectivity.NormalizeThreshold(config.minimumOceanComponentAreaFraction);
            planetGenerator.hydrologyTerrainMode = config.hydrologyTerrainMode;
            planetGenerator.infillExcludedInlandBasins = config.infillExcludedInlandBasins;
            planetGenerator.basinInfillLimits = config.basinInfillLimits.Normalized();
            planetGenerator.CoastalAuditSettings = config.coastalAudit.Normalized();
            planetGenerator.CoastalCorrection = config.coastalCorrection.Normalized();
            planetGenerator.inlandElevationMagnitude = GeodesicInlandUplift.NormalizeMagnitude(config.inlandElevationMagnitude);
            planetGenerator.enableTerminationValleyCarving = config.enableTerminationValleyCarving;
            planetGenerator.valleyCarvingPasses = Mathf.Clamp(config.valleyCarvingPasses, 1, 5);
            planetGenerator.maximumValleyCarveDepth = config.maximumValleyCarveDepth;
            planetGenerator.minimumValleyCarveRunoff = config.minimumValleyCarveRunoff;
            planetGenerator.valleyCarveWidth = config.valleyCarveWidth;
            planetGenerator.showValleyCarvingDebug = config.showValleyCarvingDebug;
            planetGenerator.generateHydrologicalLakes = config.generateHydrologicalLakes;
            planetGenerator.minimumLakeBasinAreaFraction = GeodesicLakeBasins.NormalizeArea(config.minimumLakeBasinAreaFraction);
            planetGenerator.minimumLakeDepth = GeodesicLakeBasins.NormalizeDepth(config.minimumLakeDepth);
            var riverDebug = planetGenerator.GetComponent<GeodesicRiverSystem>();
            if (riverDebug == null && config.gridType == PlanetGridType.GeodesicIcosphere)
                riverDebug = planetGenerator.gameObject.AddComponent<GeodesicRiverSystem>();
            if (riverDebug != null)
            {
                riverDebug.riverFlowThreshold = NormalizeRiverThreshold(config.riverFlowThreshold, GeodesicRiverSystem.DefaultRiverFlowThreshold);
                riverDebug.majorRiverThreshold = NormalizeRiverThreshold(config.majorRiverThreshold, GeodesicRiverSystem.DefaultMajorRiverThreshold);
                riverDebug.showRejectedUphillRiverSegments = config.showRejectedUphillRiverSegments;
                riverDebug.colourRenderedRiversByVisibleTerrainGrade = config.colourRenderedRiversByVisibleTerrainGrade;
                riverDebug.showRiverTerminationReasons = config.showRiverTerminationReasons;
                riverDebug.SetRiverDestinationColours(config.colourRiversByUltimateDestination);
            }
            foreach (var progress in planetGenerator.InitializeAuthoritativePlanetStages(reason, deferSnapshot: true))
                yield return progress;
        }

        if (planetGenerator == null || !planetGenerator.IsPlanetInitialized)
            throw new InvalidOperationException("Planet initialization did not complete.");
    }

    private void ApplyConfigAfterPlanetGeneration(SimulationStartupConfig config)
    {
        if (config.gridType == PlanetGridType.LegacyCubeSphere && planetResourceMap != null)
        {
            planetResourceMap.baseTempKelvin = config.baseTempKelvin;
            planetResourceMap.insolationTempGain = config.insolationTempGain;
            planetResourceMap.baselineCO2 = Mathf.Max(0f, config.initialCO2);
            planetResourceMap.baselineO2 = Mathf.Max(0f, config.initialO2);
            planetResourceMap.baselineCH4 = Mathf.Max(0f, config.initialCH4);
            planetResourceMap.initialDissolvedFe2PlusPerOceanCell = Mathf.Max(0f, config.initialDissolvedFe2Plus);
            planetResourceMap.ventH2PerTick = Mathf.Max(0f, config.ventH2PerTick);
            planetResourceMap.ventH2SPerTick = Mathf.Max(0f, config.ventH2SPerTick);
            planetResourceMap.ventCO2PerTick = Mathf.Max(0f, config.ventCO2PerTick);
            planetResourceMap.ventDissolvedFe2PlusPerTick = Mathf.Max(0f, config.ventFe2PerTick);
            planetResourceMap.ReinitializeResources();
            planetGenerator?.RefreshLegacyIceVisuals("resources initialized after legacy startup config");
        }
        else if (config.gridType == PlanetGridType.GeodesicIcosphere)
        {
            planetResourceMap?.DeinitializeForStartupMenu("geodesic prototype mode selected");
            Debug.Log("[StartupLifecycle] Geodesic mode: skipping legacy PlanetResourceMap resource initialization and vent/resource overlays; GeodesicOceanResourceField owns dissolved-ocean concentrations.", this);
            ventVisualizer?.ClearLegacyRuntimeVisuals("geodesic prototype mode selected");
            planetGenerator?.GetComponent<PlanetTemperatureIceVisuals>()?.ClearForGeodesicMode();
            if (planetResourceMap != null && planetResourceMap.IsInitialized)
            {
                Debug.LogError("[StartupLifecycle] Geodesic Legacy-isolation invariant failed: PlanetResourceMap remained initialized.", this);
            }
        }

        if (replicatorManager != null)
        {
            config.biology?.Apply(replicatorManager);
            replicatorManager.PopulationTelemetryIntervalSimSeconds = config.populationTelemetryIntervalSimSeconds;
            replicatorManager.initialSpawnCount = Mathf.Max(0, config.initialSpawnCount);
            replicatorManager.geodesicBiologySpawnDelaySeconds = Mathf.Max(0f, config.geodesicBiologySpawnDelaySeconds);
            replicatorManager.geodesicFounderEmergenceMode = config.geodesicFounderEmergenceMode;
            replicatorManager.geodesicFounderMeanIntervalSeconds = config.geodesicFounderMeanIntervalSeconds;
            replicatorManager.geodesicFounderOngoingEmergence = config.geodesicFounderOngoingEmergence;
            replicatorManager.geodesicFounderOngoingMeanIntervalSeconds = config.geodesicFounderOngoingMeanIntervalSeconds;
        }
    }


    private int GenerateConcreteSeed()
    {
        return Environment.TickCount ^ Guid.NewGuid().GetHashCode();
    }

    private string SavedStartupConfigPath => Path.Combine(EcologyPlayerStorage.DataPath, string.IsNullOrWhiteSpace(savedConfigFileName) ? "startup_config.json" : savedConfigFileName);

    [ContextMenu("Clear Saved Startup Config")]
    public void ClearSavedStartupConfig()
    {
        string path = SavedStartupConfigPath;
        try
        {
            RejectNamedProfilePath(path);
            if (File.Exists(path))
            {
                File.Delete(path);
                Debug.Log($"[SimulationStartupController] Cleared saved startup config: {path}");
            }
            else
            {
                Debug.Log($"[SimulationStartupController] No saved startup config to clear: {path}");
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[SimulationStartupController] Failed to clear saved startup config at {path}: {exception.Message}");
        }
    }

    [ContextMenu("Save Current Startup Config")]
    public void SaveCurrentStartupConfig()
    {
        SaveStartupConfig(currentConfig);
    }

    [ContextMenu("Load Saved Startup Config")]
    public void LoadSavedStartupConfigFromContextMenu()
    {
        if (LoadSavedStartupConfig())
        {
            RefreshStartupPanels();
        }
    }

    private bool LoadSavedStartupConfig()
    {
        string path = SavedStartupConfigPath;
        try
        {
            RejectNamedProfilePath(path);
            if (!File.Exists(path))
            {
                if (logAppliedStartupConfig)
                    Debug.Log($"[SimulationStartupController] No saved startup config found at: {path}");
                return false;
            }

            string json = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(json))
            {
                Debug.LogWarning($"[SimulationStartupController] Saved startup config is empty at {path}. Falling back to scene defaults.");
                return false;
            }

            ApplyLoadedStartupConfig(DeserializeSavedConfig(json, defaults));
            sourceProfileName = profileBaseline = null;
            profileModified = false;

            if (logAppliedStartupConfig)
            {
                Debug.Log($"[SimulationStartupController] Loaded saved startup config from: {path}");
            }

            return true;
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[SimulationStartupController] Failed to load saved startup config at {path}. Falling back to scene defaults. {exception.Message}");
            return false;
        }
    }

    private void ApplyLoadedStartupConfig(SimulationStartupConfig config)
    {
        currentConfig = config;
        ClampLoadedConfig(config);
        ApplyVentVisualSettings();
        numericFieldEdits.Clear();
        integerFieldEdits.Clear();
    }

    private void RejectNamedProfilePath(string path)
    {
        if (ProfileStore.OwnsPath(path)) throw new IOException("The ordinary startup file must be outside the named profiles folder.");
    }

    private void SaveStartupConfig(SimulationStartupConfig config)
    {
        if (config == null)
        {
            return;
        }

        string path = SavedStartupConfigPath;
        try
        {
            RejectNamedProfilePath(path);
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(path, SerializeSavedConfig(config, prettyPrint: true));

            if (logAppliedStartupConfig)
            {
                Debug.Log($"[SimulationStartupController] Saved startup config to: {path}");
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[SimulationStartupController] Failed to save startup config at {path}: {exception.Message}");
        }
    }

    private void ClampLoadedConfig(SimulationStartupConfig config)
    {
        if (config == null)
        {
            return;
        }

        NormalizeAdditionalSettings(config, defaults);
        config.axisTiltDegrees = Mathf.Clamp(config.axisTiltDegrees, AxisTiltMinDegrees, AxisTiltMaxDegrees);
        config.dayLengthSeconds = Mathf.Clamp(config.dayLengthSeconds, DayLengthMinSeconds, DayLengthMaxSeconds);
        config.yearLengthInDays = Mathf.Clamp(config.yearLengthInDays, YearLengthMinDays, YearLengthMaxDays);
        config.baseTempKelvin = Mathf.Clamp(config.baseTempKelvin, BaseTempMinKelvin, BaseTempMaxKelvin);
        config.insolationTempGain = Mathf.Clamp(config.insolationTempGain, InsolationGainMin, InsolationGainMax);
        config.initialCO2 = Mathf.Clamp(config.initialCO2, InitialAtmosphereMin, InitialCO2Max);
        config.initialO2 = Mathf.Clamp(config.initialO2, InitialAtmosphereMin, InitialO2Max);
        config.initialCH4 = Mathf.Clamp(config.initialCH4, InitialAtmosphereMin, InitialCH4Max);
        NormalizeAtmosphereComposition(config);
        config.atmosphereInventoryPerBar = Mathf.Max(1e-6f, config.atmosphereInventoryPerBar);
        config.airSeaExchangeHalfLifeSeconds = Mathf.Max(0f, config.airSeaExchangeHalfLifeSeconds);
        config.geodesicBiologySpawnDelaySeconds = float.IsFinite(config.geodesicBiologySpawnDelaySeconds) ? Mathf.Max(0f,config.geodesicBiologySpawnDelaySeconds) : 0f;
        config.geodesicFounderEmergenceMode = config.geodesicFounderEmergenceMode == GeodesicFounderEmergenceMode.Gradual
            ? GeodesicFounderEmergenceMode.Gradual : GeodesicFounderEmergenceMode.Batch;
        config.geodesicFounderMeanIntervalSeconds = GeodesicFounderEmergenceSchedule.NormalizeInterval(config.geodesicFounderMeanIntervalSeconds);
        config.geodesicFounderOngoingMeanIntervalSeconds = GeodesicFounderEmergenceSchedule.NormalizeInterval(config.geodesicFounderOngoingMeanIntervalSeconds,300f);
        config.initialDissolvedFe2Plus = Mathf.Clamp(config.initialDissolvedFe2Plus, InitialFe2Min, InitialFe2Max);
        config.ventH2PerTick = Mathf.Clamp(config.ventH2PerTick, VentPerTickMin, VentH2MaxPerTick);
        config.ventH2SPerTick = Mathf.Clamp(config.ventH2SPerTick, VentPerTickMin, VentH2SMaxPerTick);
        config.ventCO2PerTick = Mathf.Clamp(config.ventCO2PerTick, VentPerTickMin, VentCO2MaxPerTick);
        config.ventFe2PerTick = Mathf.Clamp(config.ventFe2PerTick, VentPerTickMin, VentCO2MaxPerTick);
        config.geodesicVentH2PhysicalPerSecond = Mathf.Clamp(config.geodesicVentH2PhysicalPerSecond, 0f, GeodesicVentPhysicalMaxPerSecond);
        config.geodesicVentH2SPhysicalPerSecond = Mathf.Clamp(config.geodesicVentH2SPhysicalPerSecond, 0f, GeodesicVentPhysicalMaxPerSecond);
        config.geodesicVentCO2PhysicalPerSecond = Mathf.Clamp(config.geodesicVentCO2PhysicalPerSecond, 0f, GeodesicVentPhysicalMaxPerSecond);
        config.geodesicVentFe2PhysicalPerSecond = Mathf.Clamp(config.geodesicVentFe2PhysicalPerSecond, 0f, GeodesicVentPhysicalMaxPerSecond);
        config.ventClustering = Mathf.Clamp01(config.ventClustering);
        config.terrestrialVentFraction = Mathf.Clamp01(config.terrestrialVentFraction);
        config.initialSpawnCount = Mathf.Clamp(config.initialSpawnCount, InitialSpawnMin, InitialSpawnMax);
        config.biology.geodesicPhotosyntheticFounderCount = Mathf.Clamp(config.biology.geodesicPhotosyntheticFounderCount, InitialSpawnMin, InitialSpawnMax);
        config.biology.geodesicSaprotrophFounderCount = Mathf.Clamp(config.biology.geodesicSaprotrophFounderCount, InitialSpawnMin, InitialSpawnMax);
        config.biology.geodesicPredation.founderCount = Mathf.Clamp(config.biology.geodesicPredation.founderCount, InitialSpawnMin, InitialSpawnMax);
        config.biology.geodesicMethanogenFounderCount = Mathf.Clamp(config.biology.geodesicMethanogenFounderCount, InitialSpawnMin, InitialSpawnMax);
        config.minimumOceanComponentAreaFraction = GeodesicOceanConnectivity.NormalizeThreshold(config.minimumOceanComponentAreaFraction);
        config.minimumLakeBasinAreaFraction = GeodesicLakeBasins.NormalizeArea(config.minimumLakeBasinAreaFraction);
        config.minimumLakeDepth = GeodesicLakeBasins.NormalizeDepth(config.minimumLakeDepth);
        config.riverFlowThreshold = NormalizeRiverThreshold(config.riverFlowThreshold, GeodesicRiverSystem.DefaultRiverFlowThreshold);
        config.basinInfillLimits = config.basinInfillLimits.Normalized();
        config.inlandElevationMagnitude = GeodesicInlandUplift.NormalizeMagnitude(config.inlandElevationMagnitude);
        config.maximumValleyCarveDepth = GeodesicValleyCarving.Normalize(config.maximumValleyCarveDepth, GeodesicValleyCarving.DefaultDepth, 1f);
        config.valleyCarvingPasses = Mathf.Clamp(config.valleyCarvingPasses, 1, 5);
        config.minimumValleyCarveRunoff = GeodesicValleyCarving.Normalize(config.minimumValleyCarveRunoff, GeodesicValleyCarving.DefaultRunoff, 1000000f);
        config.valleyCarveWidth = GeodesicValleyCarving.Normalize(config.valleyCarveWidth, GeodesicValleyCarving.DefaultWidth, 1f);
        config.majorRiverThreshold = NormalizeRiverThreshold(config.majorRiverThreshold, GeodesicRiverSystem.DefaultMajorRiverThreshold);
        config.cubeSphereResolution = Mathf.Clamp(config.cubeSphereResolution, 3, 240);
        config.geodesicSubdivisionLevel = Mathf.Clamp(config.geodesicSubdivisionLevel, 0, GeodesicGridTopology.MaxSupportedSubdivision);
        config.geodesicBiologicalStepSeconds = NormalizeBiologicalStep(config.geodesicBiologicalStepSeconds);
        config.approximateThermalIntervalSeconds = NormalizeToPreset(config.approximateThermalIntervalSeconds, ApproximateThermalIntervalPresets, DefaultApproximateThermalIntervalSeconds);
        config.geodesicResourceTransportIntervalSeconds = NormalizeToPreset(config.geodesicResourceTransportIntervalSeconds, ResourceTransportIntervalPresets, DefaultResourceTransportIntervalSeconds);
        if (float.IsNaN(config.chemistryTelemetryIntervalSimSeconds) || float.IsInfinity(config.chemistryTelemetryIntervalSimSeconds)) config.chemistryTelemetryIntervalSimSeconds = DefaultChemistryTelemetryIntervalSimSeconds;
    }

    internal static float NormalizeBiologicalStep(float seconds) =>
        Array.IndexOf(BiologicalStepPresets, seconds) >= 0 ? seconds : ReplicatorSimulationPipeline.BenchmarkStepSeconds;

    public static float NormalizeRiverThreshold(float value, float fallback)
    {
        return float.IsNaN(value) || float.IsInfinity(value) || value <= 0f
            ? fallback : Mathf.Max(0.01f, value);
    }

    public static float NormalizeToPreset(float value, float[] presets, float fallback)
    {
        if (presets == null || presets.Length == 0 || float.IsNaN(value) || float.IsInfinity(value) || value <= 0f) return fallback;
        float nearest = presets[0];
        float nearestDistance = Mathf.Abs(value - nearest);
        for (int i = 1; i < presets.Length; i++)
        {
            float distance = Mathf.Abs(value - presets[i]);
            if (distance < nearestDistance) { nearest = presets[i]; nearestDistance = distance; }
        }
        return nearest;
    }

    /// <summary>Normalizes trace-gas fractions, assigns N2 the remainder, and derives partial pressures.</summary>
    public static void NormalizeAtmosphereComposition(SimulationStartupConfig config)
    {
        if (config == null) return;
        float pressureMax = config.allowDenseAtmosphere ? DenseAtmospherePressureMaxBar : NormalAtmospherePressureMaxBar;
        config.initialAtmospherePressureBar = Mathf.Clamp(FiniteOrZero(config.initialAtmospherePressureBar), 0f, pressureMax);
        config.atmosphericCO2Fraction = Mathf.Clamp01(FiniteOrZero(config.atmosphericCO2Fraction));
        config.atmosphericO2Fraction = Mathf.Clamp01(FiniteOrZero(config.atmosphericO2Fraction));
        config.atmosphericCH4Fraction = Mathf.Clamp01(FiniteOrZero(config.atmosphericCH4Fraction));
        config.atmosphericH2Fraction = Mathf.Clamp01(FiniteOrZero(config.atmosphericH2Fraction));
        config.atmosphericH2SFraction = Mathf.Clamp01(FiniteOrZero(config.atmosphericH2SFraction));
        float traceSum = config.atmosphericCO2Fraction + config.atmosphericO2Fraction + config.atmosphericCH4Fraction + config.atmosphericH2Fraction + config.atmosphericH2SFraction;
        if (traceSum > 1f)
        {
            float scale = 1f / traceSum;
            config.atmosphericCO2Fraction *= scale; config.atmosphericO2Fraction *= scale; config.atmosphericCH4Fraction *= scale;
            config.atmosphericH2Fraction *= scale; config.atmosphericH2SFraction *= scale;
            traceSum = 1f;
        }
        float pressure = config.initialAtmospherePressureBar;
        config.atmosphericCO2Bar = pressure * config.atmosphericCO2Fraction;
        config.atmosphericO2Bar = pressure * config.atmosphericO2Fraction;
        config.atmosphericCH4Bar = pressure * config.atmosphericCH4Fraction;
        config.atmosphericH2Bar = pressure * config.atmosphericH2Fraction;
        config.atmosphericH2SBar = pressure * config.atmosphericH2SFraction;
        config.atmosphericN2Bar = pressure * Mathf.Max(0f, 1f - traceSum);
    }

    private static float FiniteOrZero(float value) => float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;

    public static void MigrateLegacyAtmospherePartials(SimulationStartupConfig config, float n2Bar, float co2Bar, float o2Bar, float ch4Bar, float h2Bar, float h2sBar)
    {
        if (config == null) return;
        n2Bar = Mathf.Max(0f, FiniteOrZero(n2Bar)); co2Bar = Mathf.Max(0f, FiniteOrZero(co2Bar));
        o2Bar = Mathf.Max(0f, FiniteOrZero(o2Bar)); ch4Bar = Mathf.Max(0f, FiniteOrZero(ch4Bar));
        h2Bar = Mathf.Max(0f, FiniteOrZero(h2Bar)); h2sBar = Mathf.Max(0f, FiniteOrZero(h2sBar));
        float total = n2Bar + co2Bar + o2Bar + ch4Bar + h2Bar + h2sBar;
        config.initialAtmospherePressureBar = total;
        config.atmosphericCO2Fraction = total > 0f ? co2Bar / total : 0f;
        config.atmosphericO2Fraction = total > 0f ? o2Bar / total : 0f;
        config.atmosphericCH4Fraction = total > 0f ? ch4Bar / total : 0f;
        config.atmosphericH2Fraction = total > 0f ? h2Bar / total : 0f;
        config.atmosphericH2SFraction = total > 0f ? h2sBar / total : 0f;
        config.allowDenseAtmosphere = total > NormalAtmospherePressureMaxBar;
        NormalizeAtmosphereComposition(config);
    }

    private void RefreshStartupPanels()
    {
        foreach (SimulationStartupPanel panel in FindObjectsByType<SimulationStartupPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            panel.RefreshFromConfig();
        }
    }

    private void LogStartupConfigApplied(SimulationStartupConfig config, bool startPaused, bool modifiedSinceProfile)
    {
        if (config == null)
        {
            return;
        }

        StringBuilder builder = new StringBuilder();
        builder.AppendLine("[Startup Config Applied]");
        builder.AppendLine($"Source Profile: {sourceProfileName ?? "(none)"}");
        if (sourceProfileName != null) builder.AppendLine($"Startup Settings Modified Since Profile: {modifiedSinceProfile}");
        builder.AppendLine($"Planet Seed: {config.planetSeed}");
        builder.AppendLine($"Use Random Seed: {config.useRandomSeed}");
        builder.AppendLine($"Planet Grid: {config.gridType}");
        builder.AppendLine($"Cube Sphere Resolution: {config.cubeSphereResolution}");
        builder.AppendLine($"Geodesic Subdivision Level: {config.geodesicSubdivisionLevel}");
        builder.AppendLine($"Approx Thermal Interval: {config.approximateThermalIntervalSeconds:0.###} s simulated time");
        builder.AppendLine($"Resource Transport Interval: {config.geodesicResourceTransportIntervalSeconds:0.###} s simulated time");
        builder.AppendLine($"Chemistry Telemetry Interval: {config.chemistryTelemetryIntervalSimSeconds:0.###} s simulated time (<=0 disabled)");
        builder.AppendLine($"Axis Tilt Degrees: {config.axisTiltDegrees:0.###}");
        builder.AppendLine($"Day Length Seconds: {config.dayLengthSeconds:0.###}");
        builder.AppendLine($"Year Length In Days: {config.yearLengthInDays:0.###}");
        builder.AppendLine($"Base Temp Kelvin: {config.baseTempKelvin:0.###}");
        builder.AppendLine($"Insolation Temp Gain: {config.insolationTempGain:0.###}");
        builder.AppendLine($"Initial CO2: {config.initialCO2:0.###}");
        builder.AppendLine($"Initial O2: {config.initialO2:0.###}");
        builder.AppendLine($"Initial CH4: {config.initialCH4:0.###}");
        float n2Fraction = config.initialAtmospherePressureBar > 0f ? config.atmosphericN2Bar / config.initialAtmospherePressureBar : 1f;
        string atmosphereAuthoringMode = config.allowDenseAtmosphere ? "Advanced dense (0-600 bar)" : "Normal (0-5 bar)";
        builder.AppendLine($"Atmosphere Authoring Mode: {atmosphereAuthoringMode}");
        builder.AppendLine($"Initial Atmosphere: {config.initialAtmospherePressureBar:0.###} bar total; composition N2/CO2/O2/CH4/H2/H2S={n2Fraction:P2}/{config.atmosphericCO2Fraction:P2}/{config.atmosphericO2Fraction:P2}/{config.atmosphericCH4Fraction:P2}/{config.atmosphericH2Fraction:P2}/{config.atmosphericH2SFraction:P2}");
        builder.AppendLine($"Atmosphere Partials (bar) N2/CO2/O2/CH4/H2/H2S={config.atmosphericN2Bar:0.######}/{config.atmosphericCO2Bar:0.######}/{config.atmosphericO2Bar:0.######}/{config.atmosphericCH4Bar:0.######}/{config.atmosphericH2Bar:0.######}/{config.atmosphericH2SBar:0.######}");
        builder.AppendLine($"Atmosphere Inventory / bar (authoring, pre-physical-scale): {config.atmosphereInventoryPerBar:0.###}");
        builder.AppendLine($"Air-Sea Exchange Half-Life: {config.airSeaExchangeHalfLifeSeconds:0.###} simulated s (0 disabled)");
        builder.AppendLine($"Geodesic Prebiotic Biology Delay: {config.geodesicBiologySpawnDelaySeconds:0.###} simulated s");
        builder.AppendLine($"Geodesic Founder Emergence: {config.geodesicFounderEmergenceMode}; initial event cap={config.initialSpawnCount}; mean interval={config.geodesicFounderMeanIntervalSeconds:G9}s; ongoing={config.geodesicFounderOngoingEmergence}; ongoing mean interval={config.geodesicFounderOngoingMeanIntervalSeconds:G9}s");
        builder.AppendLine($"Initial Dissolved Fe2+: {config.initialDissolvedFe2Plus:0.###}");
        builder.AppendLine($"Vent Clustering: {config.ventClustering:0.###}");
        if (config.gridType == PlanetGridType.GeodesicIcosphere)
            builder.AppendLine($"Geodesic Physical Vent Rates H2/H2S/CO2/Fe2: {config.geodesicVentH2PhysicalPerSecond:0.######}/{config.geodesicVentH2SPhysicalPerSecond:0.######}/{config.geodesicVentCO2PhysicalPerSecond:0.######}/{config.geodesicVentFe2PhysicalPerSecond:0.######} concentration*km3/s (conversion: none; already physical)");
        else
            builder.AppendLine($"Legacy Vent Rates H2/H2S/CO2/Fe2: {config.ventH2PerTick:0.####}/{config.ventH2SPerTick:0.####}/{config.ventCO2PerTick:0.####}/{config.ventFe2PerTick:0.####} per legacy tick semantics");
        builder.AppendLine($"Terrestrial Vent Fraction: {config.terrestrialVentFraction:0.###}");
        builder.AppendLine($"Exclude small inland seas: {config.excludeSmallDisconnectedSeas}; minimum ocean basin area: {config.minimumOceanComponentAreaFraction * 100f:0.###}% of planet surface");
        builder.AppendLine($"Hydrology terrain mode: {config.hydrologyTerrainMode}");
        builder.AppendLine($"Infill excluded inland basins: {config.infillExcludedInlandBasins}");
        builder.AppendLine($"Inland elevation magnitude: {config.inlandElevationMagnitude:G9}");
        builder.AppendLine($"Termination valley carving: {config.enableTerminationValleyCarving}; passes: {config.valleyCarvingPasses}; maximum cut per pass: {config.maximumValleyCarveDepth:G6}; minimum runoff: {config.minimumValleyCarveRunoff:G6}; width: {config.valleyCarveWidth:G6}; Scene debug: {config.showValleyCarvingDebug}");
        builder.AppendLine($"Hydrological lakes: {config.generateHydrologicalLakes}; minimum basin area: {config.minimumLakeBasinAreaFraction * 100f:0.####}% of planet; minimum depth: {config.minimumLakeDepth:0.####} planet units");
        builder.AppendLine($"Sea-level mode: {config.geodesicSeaLevelControlMode}; target ocean coverage: {config.geodesicTargetOceanCoveragePercent:G9}%; manual offset: {config.geodesicSeaLevelOffset:G9}; Ocean World minimum depth: {config.geodesicOceanWorldMinimumDepth:G9}");
        builder.AppendLine($"Generate geodesic rivers: {config.enableGeodesicRivers}");
        builder.AppendLine($"Biology startup parameters (mode={config.gridType}; legacy-only values remain inactive in geodesic): {JsonUtility.ToJson(config.biology)}");
        builder.AppendLine($"Initial Spawn Count: {config.initialSpawnCount}");
        builder.AppendLine($"Start Paused: {startPaused}");
        builder.AppendLine($"Simulation speed multiplier: {config.simulationSpeedMultiplier}x");
        builder.AppendLine($"Saved Config Path: {SavedStartupConfigPath}");
        Debug.Log(builder.ToString());
    }

    internal static string SerializeSavedConfig(SimulationStartupConfig config, bool prettyPrint = false) =>
        JsonUtility.ToJson(SavedStartupConfig.FromConfig(config), prettyPrint);

    internal static int InitialRequestedMultiplier(SimulationStartupConfig config, bool startPaused, float legacyMultiplier) =>
        startPaused ? 0 : SimulationSpeedController.NormalizeStartupMultiplier(config.simulationSpeedMultiplier, legacyMultiplier);

    [Serializable]
    private sealed class SavedStartupConfigHeader
    {
        public int version = 0;
    }

    internal static SimulationStartupConfig DeserializeProfileConfiguration(string json, SimulationStartupConfig fallback)
    {
        var header = JsonUtility.FromJson<SavedStartupConfigHeader>(json);
        if (header == null || header.version < 1)
            throw new InvalidDataException("This profile is missing a valid startup configuration version.");
        if (header.version > SavedStartupConfigVersion)
            throw new InvalidDataException("This profile contains a newer startup configuration version.");
        return DeserializeSavedConfig(json, fallback);
    }

    public static SimulationStartupConfig DeserializeSavedConfig(string json, SimulationStartupConfig fallback)
    {
        SimulationStartupConfig authoritativeFallback = fallback ?? new SimulationStartupConfig();
        SavedStartupConfig saved = SavedStartupConfig.FromDefaults(authoritativeFallback);
        // A missing speed follows the old unpaused scene startup speed.
        saved.simulationSpeedMultiplier = SimulationSpeedController.LegacyStartupMultiplier(authoritativeFallback.simulationSpeedMultiplier);
        // Startup files without availability fields retain the previously reachable biology.
        // JSON overwrite preserves explicit empty masks.
        saved.geodesicMetabolismMask = GeodesicBiologyAvailability.CoreMetabolisms;
        saved.geodesicLocomotionMask = GeodesicBiologyAvailability.AllLocomotions;
        saved.geodesicPhotosyntheticFounderCount = 0;
        saved.geodesicSaprotrophFounderCount = 0;
        saved.geodesicMethanogenFounderCount = 0;
        saved.geodesicMethanotrophFounderCount = 0;
        saved.geodesicPredation.founderCount = 0;
        saved.geodesicFounderEmergenceMode = GeodesicFounderEmergenceMode.Batch;
        saved.geodesicFounderOngoingEmergence = false;
        // Older startup files omit this field. An explicitly saved zero still disables production.
        saved.geodesicVentProductionMultiplier = SimulationStartupConfig.DefaultVentProductionMultiplier;
        // Missing fields use the historical river defaults even with customized scene defaults.
        saved.riverFlowThreshold = GeodesicRiverSystem.DefaultRiverFlowThreshold;
        saved.majorRiverThreshold = GeodesicRiverSystem.DefaultMajorRiverThreshold;
        saved.colourRiversByUltimateDestination = false;
        saved.infillExcludedInlandBasins = false;
        saved.basinInfillLimits = GeodesicBasinInfillLimits.Defaults;
        saved.coastalAudit = default;
        saved.coastalCorrection = GeodesicCoastalCorrectionSettings.Defaults;
        saved.inlandElevationMagnitude = 0f;
        saved.enableTerminationValleyCarving = false;
        saved.valleyCarvingPasses = 1;
        saved.showValleyCarvingDebug = false;
        saved.maximumValleyCarveDepth = GeodesicValleyCarving.DefaultDepth;
        saved.minimumValleyCarveRunoff = GeodesicValleyCarving.DefaultRunoff;
        saved.valleyCarveWidth = GeodesicValleyCarving.DefaultWidth;
        // A missing field keeps the historical 30 Hz clock even with a customized scene default.
        saved.geodesicBiologicalStepSeconds = ReplicatorSimulationPipeline.BenchmarkStepSeconds;
        if (!string.IsNullOrWhiteSpace(json)) JsonUtility.FromJsonOverwrite(json, saved);
        var config = saved.ToConfig(authoritativeFallback);
        NormalizeAdditionalSettings(config, authoritativeFallback);
        return config;
    }

    [Serializable]
    private partial class SavedStartupConfig
    {
        public int version = SavedStartupConfigVersion;
        public int planetSeed;
        public bool useRandomSeed;
        public PlanetGridType gridType;
        public int cubeSphereResolution;
        public int geodesicSubdivisionLevel;
        public bool excludeSmallDisconnectedSeas;
        public float minimumOceanComponentAreaFraction;
        public bool showRejectedUphillRiverSegments;
        public bool colourRenderedRiversByVisibleTerrainGrade, showRiverTerminationReasons;
        public GeodesicCoastalAuditSettings coastalAudit;
        public GeodesicCoastalCorrectionSettings coastalCorrection = GeodesicCoastalCorrectionSettings.Defaults;
        public bool useLowFrequencyTerrainForHydrology; // Schema 13 migration only.
        public HydrologyTerrainMode hydrologyTerrainMode;
        public bool infillExcludedInlandBasins;
        public GeodesicBasinInfillLimits basinInfillLimits;
        public float inlandElevationMagnitude;
        public bool enableTerminationValleyCarving, showValleyCarvingDebug;
        public int valleyCarvingPasses = 1;
        public float maximumValleyCarveDepth = GeodesicValleyCarving.DefaultDepth;
        public float minimumValleyCarveRunoff = GeodesicValleyCarving.DefaultRunoff;
        public float valleyCarveWidth = GeodesicValleyCarving.DefaultWidth;
        public float riverFlowThreshold = GeodesicRiverSystem.DefaultRiverFlowThreshold;
        public float majorRiverThreshold = GeodesicRiverSystem.DefaultMajorRiverThreshold;
        public bool colourRiversByUltimateDestination;
        public bool generateHydrologicalLakes;
        public float minimumLakeBasinAreaFraction, minimumLakeDepth;
        public float axisTiltDegrees;
        public float dayLengthSeconds;
        public float yearLengthInDays;
        public float baseTempKelvin;
        public float insolationTempGain;
        public float initialCO2;
        public float initialO2;
        public float initialCH4;
        public float atmosphericN2Bar, atmosphericCO2Bar, atmosphericO2Bar, atmosphericCH4Bar, atmosphericH2Bar, atmosphericH2SBar;
        public float initialAtmospherePressureBar, atmosphericCO2Fraction, atmosphericO2Fraction, atmosphericCH4Fraction, atmosphericH2Fraction, atmosphericH2SFraction;
        public bool allowDenseAtmosphere;
        public float atmosphereInventoryPerBar, airSeaExchangeHalfLifeSeconds, geodesicBiologySpawnDelaySeconds;
        public float initialDissolvedFe2Plus;
        public float ventH2PerTick;
        public float ventH2SPerTick;
        public float ventCO2PerTick;
        public float ventFe2PerTick;
        public float geodesicVentProductionMultiplier;
        public float geodesicVentH2PhysicalPerSecond;
        public float geodesicVentH2SPhysicalPerSecond;
        public float geodesicVentCO2PhysicalPerSecond;
        public float geodesicVentFe2PhysicalPerSecond;
        public float ventClustering;
        public float terrestrialVentFraction;
        public int initialSpawnCount;
        public int geodesicMetabolismMask;
        public int geodesicLocomotionMask;
        public int geodesicPhotosyntheticFounderCount;
        public int geodesicSaprotrophFounderCount;
        public int geodesicMethanogenFounderCount;
        public int geodesicMethanotrophFounderCount;
        public GeodesicPredationSettings geodesicPredation;
        public float mutationGateMinCH4;
        public float mutationGateMinO2ForAerobes;
        public bool startPaused;
        public float simulationSpeedMultiplier;
        public float geodesicBiologicalStepSeconds;
        public float approximateThermalIntervalSeconds;
        public float geodesicResourceTransportIntervalSeconds;
        public float chemistryTelemetryIntervalSimSeconds;
        public float populationTelemetryIntervalSimSeconds;
        public bool enablePerformanceRecording;
        public bool performanceWriteCsv;
        public bool performanceLogSummaryToConsole;
        public float performanceSummaryIntervalSeconds;
        public bool performanceAppendTimestampToCsvFileName;

        public static SavedStartupConfig FromDefaults(SimulationStartupConfig defaults)
        {
            return FromConfig(defaults ?? new SimulationStartupConfig());
        }

        public static SavedStartupConfig FromConfig(SimulationStartupConfig config)
        {
            config ??= new SimulationStartupConfig();
            var availability = (config.biology?.geodesicAvailability ?? GeodesicBiologyAvailability.Default).Normalized();
            var saved = new SavedStartupConfig
            {
                version = SavedStartupConfigVersion,
                planetSeed = config.planetSeed,
                useRandomSeed = config.useRandomSeed,
                gridType = config.gridType,
                cubeSphereResolution = config.cubeSphereResolution,
                geodesicSubdivisionLevel = config.geodesicSubdivisionLevel,
                excludeSmallDisconnectedSeas = config.excludeSmallDisconnectedSeas,
                minimumOceanComponentAreaFraction = config.minimumOceanComponentAreaFraction,
                showRejectedUphillRiverSegments = config.showRejectedUphillRiverSegments,
                colourRenderedRiversByVisibleTerrainGrade = config.colourRenderedRiversByVisibleTerrainGrade,
                showRiverTerminationReasons = config.showRiverTerminationReasons,
                coastalAudit = config.coastalAudit.Normalized(),
                coastalCorrection = config.coastalCorrection.Normalized(),
                useLowFrequencyTerrainForHydrology = config.useLowFrequencyTerrainForHydrology,
                hydrologyTerrainMode = config.hydrologyTerrainMode,
                infillExcludedInlandBasins = config.infillExcludedInlandBasins,
                basinInfillLimits = config.basinInfillLimits.Normalized(),
                inlandElevationMagnitude = config.inlandElevationMagnitude,
                enableTerminationValleyCarving = config.enableTerminationValleyCarving,
                valleyCarvingPasses = Mathf.Clamp(config.valleyCarvingPasses, 1, 5),
                showValleyCarvingDebug = config.showValleyCarvingDebug,
                maximumValleyCarveDepth = config.maximumValleyCarveDepth,
                minimumValleyCarveRunoff = config.minimumValleyCarveRunoff,
                valleyCarveWidth = config.valleyCarveWidth,
                riverFlowThreshold = config.riverFlowThreshold,
                majorRiverThreshold = config.majorRiverThreshold,
                colourRiversByUltimateDestination = config.colourRiversByUltimateDestination,
                generateHydrologicalLakes = config.generateHydrologicalLakes,
                minimumLakeBasinAreaFraction = config.minimumLakeBasinAreaFraction,
                minimumLakeDepth = config.minimumLakeDepth,
                axisTiltDegrees = config.axisTiltDegrees,
                dayLengthSeconds = config.dayLengthSeconds,
                yearLengthInDays = config.yearLengthInDays,
                baseTempKelvin = config.baseTempKelvin,
                insolationTempGain = config.insolationTempGain,
                initialCO2 = config.initialCO2,
                initialO2 = config.initialO2,
                initialCH4 = config.initialCH4,
                atmosphericN2Bar = config.atmosphericN2Bar, atmosphericCO2Bar = config.atmosphericCO2Bar, atmosphericO2Bar = config.atmosphericO2Bar,
                atmosphericCH4Bar = config.atmosphericCH4Bar, atmosphericH2Bar = config.atmosphericH2Bar, atmosphericH2SBar = config.atmosphericH2SBar,
                initialAtmospherePressureBar = config.initialAtmospherePressureBar, atmosphericCO2Fraction = config.atmosphericCO2Fraction,
                atmosphericO2Fraction = config.atmosphericO2Fraction, atmosphericCH4Fraction = config.atmosphericCH4Fraction,
                atmosphericH2Fraction = config.atmosphericH2Fraction, atmosphericH2SFraction = config.atmosphericH2SFraction,
                allowDenseAtmosphere = config.allowDenseAtmosphere,
                atmosphereInventoryPerBar = config.atmosphereInventoryPerBar, airSeaExchangeHalfLifeSeconds = config.airSeaExchangeHalfLifeSeconds,
                geodesicBiologySpawnDelaySeconds = config.geodesicBiologySpawnDelaySeconds,
                initialDissolvedFe2Plus = config.initialDissolvedFe2Plus,
                ventH2PerTick = config.ventH2PerTick,
                ventH2SPerTick = config.ventH2SPerTick,
                ventCO2PerTick = config.ventCO2PerTick,
                ventFe2PerTick = config.ventFe2PerTick,
                geodesicVentProductionMultiplier = SimulationStartupConfig.NormalizeVentProductionMultiplier(config.geodesicVentProductionMultiplier),
                geodesicVentH2PhysicalPerSecond = config.geodesicVentH2PhysicalPerSecond,
                geodesicVentH2SPhysicalPerSecond = config.geodesicVentH2SPhysicalPerSecond,
                geodesicVentCO2PhysicalPerSecond = config.geodesicVentCO2PhysicalPerSecond,
                geodesicVentFe2PhysicalPerSecond = config.geodesicVentFe2PhysicalPerSecond,
                ventClustering = config.ventClustering,
                terrestrialVentFraction = config.terrestrialVentFraction,
                initialSpawnCount = config.initialSpawnCount,
                geodesicMetabolismMask = availability.metabolismMask,
                geodesicLocomotionMask = availability.locomotionMask,
                geodesicPhotosyntheticFounderCount = config.biology?.geodesicPhotosyntheticFounderCount ?? 0,
                geodesicSaprotrophFounderCount = config.biology?.geodesicSaprotrophFounderCount ?? 0,
                geodesicMethanogenFounderCount = config.biology?.geodesicMethanogenFounderCount ?? 0,
                geodesicMethanotrophFounderCount = config.biology?.geodesicMethanotrophFounderCount ?? 0,
                geodesicPredation = config.biology?.geodesicPredation ?? GeodesicPredationSettings.Default,
                mutationGateMinCH4 = config.biology?.mutationGateMinCH4 ?? 0.001f,
                mutationGateMinO2ForAerobes = config.biology?.mutationGateMinO2ForAerobes ?? 0.01f,
                startPaused = config.startPaused,
                simulationSpeedMultiplier = config.simulationSpeedMultiplier,
                geodesicBiologicalStepSeconds = config.geodesicBiologicalStepSeconds,
                approximateThermalIntervalSeconds = config.approximateThermalIntervalSeconds,
                geodesicResourceTransportIntervalSeconds = config.geodesicResourceTransportIntervalSeconds,
                chemistryTelemetryIntervalSimSeconds = config.chemistryTelemetryIntervalSimSeconds,
                populationTelemetryIntervalSimSeconds = config.populationTelemetryIntervalSimSeconds,
                enablePerformanceRecording = config.enablePerformanceRecording,
                performanceWriteCsv = config.performanceWriteCsv,
                performanceLogSummaryToConsole = config.performanceLogSummaryToConsole,
                performanceSummaryIntervalSeconds = SimulationPerformanceAnalyzer.NormalizeSummaryInterval(config.performanceSummaryIntervalSeconds),
                performanceAppendTimestampToCsvFileName = config.performanceAppendTimestampToCsvFileName
            };
            saved.CaptureV23(config);
            saved.CaptureV24(config);
            saved.CaptureV25(config);
            return saved;
        }

        public SimulationStartupConfig ToConfig(SimulationStartupConfig fallback)
        {
            SimulationStartupConfig config = (fallback ?? new SimulationStartupConfig()).Clone();
            config.planetSeed = planetSeed;
            config.useRandomSeed = useRandomSeed;
            config.gridType = gridType;
            config.cubeSphereResolution = cubeSphereResolution > 0 ? cubeSphereResolution : config.cubeSphereResolution;
            config.geodesicSubdivisionLevel = geodesicSubdivisionLevel;
            config.riverFlowThreshold = NormalizeRiverThreshold(version >= 15 ? riverFlowThreshold : GeodesicRiverSystem.DefaultRiverFlowThreshold, GeodesicRiverSystem.DefaultRiverFlowThreshold);
            config.infillExcludedInlandBasins = version >= 20 && infillExcludedInlandBasins;
            config.basinInfillLimits = version >= 20 ? basinInfillLimits.Normalized() : GeodesicBasinInfillLimits.Defaults;
            config.inlandElevationMagnitude = version >= 16 ? GeodesicInlandUplift.NormalizeMagnitude(inlandElevationMagnitude) : 0f;
            config.enableTerminationValleyCarving = version >= 17 && enableTerminationValleyCarving;
            config.valleyCarvingPasses = version >= 18 ? Mathf.Clamp(valleyCarvingPasses, 1, 5) : 1;
            config.showValleyCarvingDebug = version >= 17 && showValleyCarvingDebug;
            config.maximumValleyCarveDepth = GeodesicValleyCarving.Normalize(version >= 17 ? maximumValleyCarveDepth : GeodesicValleyCarving.DefaultDepth, GeodesicValleyCarving.DefaultDepth, 1f);
            config.minimumValleyCarveRunoff = GeodesicValleyCarving.Normalize(version >= 17 ? minimumValleyCarveRunoff : GeodesicValleyCarving.DefaultRunoff, GeodesicValleyCarving.DefaultRunoff, 1000000f);
            config.valleyCarveWidth = GeodesicValleyCarving.Normalize(version >= 17 ? valleyCarveWidth : GeodesicValleyCarving.DefaultWidth, GeodesicValleyCarving.DefaultWidth, 1f);
            config.majorRiverThreshold = NormalizeRiverThreshold(version >= 15 ? majorRiverThreshold : GeodesicRiverSystem.DefaultMajorRiverThreshold, GeodesicRiverSystem.DefaultMajorRiverThreshold);
            config.showRejectedUphillRiverSegments = version >= 11 && showRejectedUphillRiverSegments;
            config.colourRenderedRiversByVisibleTerrainGrade = version >= 12 && colourRenderedRiversByVisibleTerrainGrade;
            config.showRiverTerminationReasons = version >= 12 && showRiverTerminationReasons;
            config.coastalAudit = coastalAudit.Normalized();
            config.coastalCorrection = coastalCorrection.Normalized();
            config.colourRiversByUltimateDestination = version >= 22 && colourRiversByUltimateDestination;
            config.hydrologyTerrainMode = version >= 14 && System.Enum.IsDefined(typeof(HydrologyTerrainMode), hydrologyTerrainMode)
                ? hydrologyTerrainMode : version == 13 && useLowFrequencyTerrainForHydrology
                    ? HydrologyTerrainMode.ReducedRidgeAndFineDetail : HydrologyTerrainMode.Visible;
            config.generateHydrologicalLakes = version >= 10 && generateHydrologicalLakes;
            config.minimumLakeBasinAreaFraction = GeodesicLakeBasins.NormalizeArea(version >= 10 ? minimumLakeBasinAreaFraction : GeodesicLakeBasins.DefaultMinimumAreaFraction);
            config.minimumLakeDepth = GeodesicLakeBasins.NormalizeDepth(version >= 10 ? minimumLakeDepth : GeodesicLakeBasins.DefaultMinimumDepth);
            // Older saved worlds must not silently opt into a changed water mask.
            config.excludeSmallDisconnectedSeas = version >= 9 && excludeSmallDisconnectedSeas;
            config.minimumOceanComponentAreaFraction = GeodesicOceanConnectivity.NormalizeThreshold(version >= 9
                ? minimumOceanComponentAreaFraction : GeodesicOceanConnectivity.DefaultMinimumAreaFraction);
            config.axisTiltDegrees = axisTiltDegrees;
            config.dayLengthSeconds = dayLengthSeconds;
            config.yearLengthInDays = yearLengthInDays;
            config.baseTempKelvin = baseTempKelvin;
            config.insolationTempGain = insolationTempGain;
            config.initialCO2 = initialCO2;
            config.initialO2 = initialO2;
            config.initialCH4 = initialCH4;
            if (version >= 7)
            {
                config.initialAtmospherePressureBar = initialAtmospherePressureBar;
                config.atmosphericCO2Fraction = atmosphericCO2Fraction; config.atmosphericO2Fraction = atmosphericO2Fraction;
                config.atmosphericCH4Fraction = atmosphericCH4Fraction; config.atmosphericH2Fraction = atmosphericH2Fraction;
                config.atmosphericH2SFraction = atmosphericH2SFraction; config.allowDenseAtmosphere = allowDenseAtmosphere;
                config.atmosphereInventoryPerBar = atmosphereInventoryPerBar; config.airSeaExchangeHalfLifeSeconds = airSeaExchangeHalfLifeSeconds;
                config.geodesicBiologySpawnDelaySeconds = geodesicBiologySpawnDelaySeconds;
            }
            else if (version >= 6)
            {
                // Explicit schema migration: legacy values remain partial pressures and are converted,
                // never reinterpreted as composition fractions.
                MigrateLegacyAtmospherePartials(config, atmosphericN2Bar, atmosphericCO2Bar, atmosphericO2Bar, atmosphericCH4Bar, atmosphericH2Bar, atmosphericH2SBar);
                config.atmosphereInventoryPerBar = atmosphereInventoryPerBar; config.airSeaExchangeHalfLifeSeconds = airSeaExchangeHalfLifeSeconds;
                config.geodesicBiologySpawnDelaySeconds = geodesicBiologySpawnDelaySeconds;
            }
            config.initialDissolvedFe2Plus = initialDissolvedFe2Plus;
            config.ventH2PerTick = ventH2PerTick;
            config.ventH2SPerTick = ventH2SPerTick;
            config.ventCO2PerTick = ventCO2PerTick;
            config.ventFe2PerTick = version >= 23 || ventFe2PerTick > 0f ? ventFe2PerTick : config.ventFe2PerTick;
            config.geodesicVentProductionMultiplier = SimulationStartupConfig.NormalizeVentProductionMultiplier(geodesicVentProductionMultiplier);
            // Schema v7 and older have no Geodesic physical-rate fields. Keep the cloned new
            // defaults rather than reinterpreting their legacy/pre-physical vent values.
            if (version >= 8)
            {
                config.geodesicVentH2PhysicalPerSecond = geodesicVentH2PhysicalPerSecond;
                config.geodesicVentH2SPhysicalPerSecond = geodesicVentH2SPhysicalPerSecond;
                config.geodesicVentCO2PhysicalPerSecond = geodesicVentCO2PhysicalPerSecond;
                config.geodesicVentFe2PhysicalPerSecond = geodesicVentFe2PhysicalPerSecond;
            }
            if (version >= 4) { config.ventClustering = ventClustering; config.terrestrialVentFraction = terrestrialVentFraction; }
            config.initialSpawnCount = initialSpawnCount;
            config.startPaused = startPaused;
            config.simulationSpeedMultiplier = simulationSpeedMultiplier;
            config.geodesicBiologicalStepSeconds = geodesicBiologicalStepSeconds;
            config.approximateThermalIntervalSeconds = approximateThermalIntervalSeconds;
            config.geodesicResourceTransportIntervalSeconds = geodesicResourceTransportIntervalSeconds;
            config.chemistryTelemetryIntervalSimSeconds = version >= 5 ? chemistryTelemetryIntervalSimSeconds : config.chemistryTelemetryIntervalSimSeconds;
            config.populationTelemetryIntervalSimSeconds = populationTelemetryIntervalSimSeconds;
            config.enablePerformanceRecording = enablePerformanceRecording;
            config.performanceWriteCsv = performanceWriteCsv;
            config.performanceLogSummaryToConsole = performanceLogSummaryToConsole;
            config.performanceSummaryIntervalSeconds = performanceSummaryIntervalSeconds;
            config.performanceAppendTimestampToCsvFileName = performanceAppendTimestampToCsvFileName;
            RestoreV23(config);
            RestoreV24(config);
            RestoreV25(config);
            config.biology.geodesicAvailability = new GeodesicBiologyAvailability
            {
                metabolismMask = geodesicMetabolismMask,
                locomotionMask = geodesicLocomotionMask
            };
            config.biology.geodesicPhotosyntheticFounderCount = geodesicPhotosyntheticFounderCount;
            config.biology.geodesicSaprotrophFounderCount = geodesicSaprotrophFounderCount;
            config.biology.geodesicMethanogenFounderCount = geodesicMethanogenFounderCount;
            config.biology.geodesicMethanotrophFounderCount = geodesicMethanotrophFounderCount;
            config.biology.geodesicPredation = geodesicPredation;
            config.biology.mutationGateMinCH4 = mutationGateMinCH4;
            config.biology.mutationGateMinO2ForAerobes = mutationGateMinO2ForAerobes;
            return config;
        }
    }

    private void ShowSetupScreen(bool show)
    {
        IsSetupActive = ((show || applyingConfig) && !startupComplete) || returningToMainMenu;

        if (startupScreenRoot != null)
        {
            startupScreenRoot.SetActive(show);
        }

        if (show)
        {
            HideRuntimeHudForSetup();
            HideWorldForSetup();

            if (coverWorldDuringSetup)
            {
                if (setupCurtainOrOverlay != null)
                {
                    setupCurtainOrOverlay.ShowSetupCurtain("Planet Simulation Setup");
                }
                else
                {
                    LogMissingSetupOverlayWarning();
                }
            }
        }
        else if (applyingConfig)
        {
            // Keep HUD/world hidden while the loading overlay covers regeneration.
            HideRuntimeHudForSetup();
            HideWorldForSetup();
        }
        else if (startupComplete)
        {
            RestoreWorldRoots();
            RestoreRuntimeHud();
        }
    }

    private void HideRuntimeHudForSetup()
    {
        if (!hideRuntimeHudDuringSetup)
        {
            return;
        }

        GameObject[] roots = GetRuntimeHudRoots();
        if (roots.Length == 0)
        {
            if (!warnedAboutHudRoots)
            {
                Debug.LogWarning("[SimulationStartupController] No runtimeHudRoots assigned or auto-detected. OnGUI HUDs will still be suppressed by SimulationStartupController.IsSetupActive, but GameObject-based HUDs may remain visible until assigned.");
                warnedAboutHudRoots = true;
            }
            return;
        }

        SetRootsActive(roots, false, runtimeHudRootStates);
    }

    private void RestoreRuntimeHud()
    {
        RestoreRootStates(runtimeHudRootStates);
    }

    private void HideWorldForSetup()
    {
        if (hideWorldRootsDuringSetup)
        {
            SetRootsActive(worldRootsToHideDuringSetup, false, worldRootStates);
        }
    }

    private void RestoreWorldRoots()
    {
        RestoreRootStates(worldRootStates);
    }

    private GameObject[] GetRuntimeHudRoots()
    {
        if (runtimeHudRoots != null && runtimeHudRoots.Length > 0)
        {
            return runtimeHudRoots;
        }

        List<GameObject> detectedRoots = new List<GameObject>();

        foreach (PlanetCellInspectorPanel inspectorPanel in FindObjectsByType<PlanetCellInspectorPanel>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            AddDetectedHudRoot(detectedRoots, inspectorPanel.gameObject);
        }

        foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (canvas == null || canvas.gameObject == startupScreenRoot || canvas.GetComponentInChildren<StartupFadeOverlay>(true) != null)
            {
                continue;
            }

            string name = canvas.gameObject.name;
            if (name.IndexOf("HUD", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Hud", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Inspector", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                AddDetectedHudRoot(detectedRoots, canvas.gameObject);
            }
        }

        return detectedRoots.ToArray();
    }

    private void AddDetectedHudRoot(List<GameObject> roots, GameObject candidate)
    {
        if (candidate == null || candidate == gameObject || candidate == startupScreenRoot || roots.Contains(candidate))
        {
            return;
        }

        if (startupScreenRoot != null && candidate.transform.IsChildOf(startupScreenRoot.transform))
        {
            return;
        }

        roots.Add(candidate);
    }

    private void SetRootsActive(GameObject[] roots, bool active, Dictionary<GameObject, bool> previousStates)
    {
        if (roots == null)
        {
            return;
        }

        foreach (GameObject root in roots)
        {
            if (root == null || root == gameObject || root == startupScreenRoot)
            {
                continue;
            }

            if (startupScreenRoot != null && root.transform.IsChildOf(startupScreenRoot.transform))
            {
                continue;
            }

            if (!previousStates.ContainsKey(root))
            {
                previousStates[root] = root.activeSelf;
            }

            root.SetActive(active);
        }
    }

    private void RestoreRootStates(Dictionary<GameObject, bool> previousStates)
    {
        foreach (KeyValuePair<GameObject, bool> state in previousStates)
        {
            if (state.Key != null)
            {
                state.Key.SetActive(state.Value);
            }
        }

        previousStates.Clear();
    }

    private void LogMissingSetupOverlayWarning()
    {
        if (warnedAboutMissingOverlay)
        {
            return;
        }

        Debug.LogWarning("[SimulationStartupController] coverWorldDuringSetup is enabled, but no StartupFadeOverlay is assigned. The built-in setup GUI will still work, but the planet/world may be visible behind setup until a setup curtain overlay is assigned.");
        warnedAboutMissingOverlay = true;
    }

    private void OnGUI()
    {
        if ((startupComplete && !returningToMainMenu) || applyingConfig || generationFailed || !useBuiltInSetupGui)
        {
            return;
        }

        EnsureStyles();
        GUI.Box(new Rect(0f, 0f, Screen.width, Screen.height), GUIContent.none, boxStyle);

        if (startupUiState == StartupUiState.SavePicker)
        {
            DrawBuiltInSavePicker();
        }
        else if (startupUiState == StartupUiState.ConfigScreen)
        {
            if (startupScreenRoot == null)
            {
                DrawBuiltInConfigScreen();
            }
        }
        else
        {
            DrawBuiltInStartMenu();
        }
    }

    private void DrawBuiltInStartMenu()
    {
        float width = Mathf.Max(1f, Mathf.Min(420f, Screen.width - 40f));
        float height = 330f;
        Rect rect = new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);
        GUILayout.BeginArea(rect);
        GUILayout.Label("SimulaVit", titleStyle, GUILayout.Height(52f));
        GUILayout.Space(16f);
        if (GUILayout.Button("New Game", buttonStyle, GUILayout.Height(42f))) ShowConfigScreenFromMainMenu();
        if (GUILayout.Button("Quick Load", buttonStyle, GUILayout.Height(42f))) QuickLoadFromStartScreen();
        if (GUILayout.Button("Load Game", buttonStyle, GUILayout.Height(42f))) ShowSavePicker();
        if (GUILayout.Button("Exit", buttonStyle, GUILayout.Height(42f))) ExitApplication();
        if (!string.IsNullOrWhiteSpace(startScreenStatusMessage))
        {
            GUILayout.Space(12f);
            GUILayout.Label(startScreenStatusMessage, labelStyle);
        }
        GUILayout.EndArea();
    }

    private void DrawBuiltInSavePicker()
    {
        float width = Mathf.Max(1f, Mathf.Min(720f, Screen.width - 40f));
        float height = Mathf.Max(260f, Mathf.Min(560f, Screen.height - 80f));
        Rect rect = new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);
        GUILayout.BeginArea(rect);
        GUILayout.Label("Load Game", titleStyle, GUILayout.Height(42f));
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Back", buttonStyle, GUILayout.Height(34f))) BackToStartMenu();
        if (GUILayout.Button("Refresh", buttonStyle, GUILayout.Height(34f))) RefreshSavePicker();
        GUILayout.EndHorizontal();
        GUILayout.Space(8f);

        if (!string.IsNullOrWhiteSpace(startScreenStatusMessage)) GUILayout.Label(startScreenStatusMessage, labelStyle);

        savePickerScrollPosition = GUILayout.BeginScrollView(savePickerScrollPosition, GUILayout.Height(height - 120f));
        foreach (SimulationSaveLoadService.SaveFileInfo save in cachedSaveFiles)
        {
            string row = $"{save.FileName}  •  {save.GridDescription}  •  {FormatBytes(save.SizeBytes)}  •  {save.LastWriteTimeLocal:yyyy-MM-dd HH:mm:ss}";
            if (GUILayout.Button(row, buttonStyle, GUILayout.Height(34f))) LoadSaveFromStartScreen(save.Path);
        }
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes >= 1024L * 1024L) return $"{bytes / (1024d * 1024d):0.##} MB";
        if (bytes >= 1024L) return $"{bytes / 1024d:0.##} KB";
        return $"{bytes} B";
    }

    private void EnsureStyles()
    {
        titleStyle ??= new GUIStyle(GUI.skin.label)
        {
            fontSize = 24,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            normal = { textColor = Color.white }
        };

        labelStyle ??= new GUIStyle(GUI.skin.label)
        {
            fontSize = 14,
            normal = { textColor = Color.white }
        };

        buttonStyle ??= new GUIStyle(GUI.skin.button)
        {
            fontSize = 14,
            fontStyle = FontStyle.Bold
        };

        if (boxStyle == null)
        {
            Texture2D texture = new Texture2D(1, 1);
            texture.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.82f));
            texture.Apply();
            boxStyle = new GUIStyle(GUI.skin.box);
            boxStyle.normal.background = texture;
        }
    }
}
