using System;
using System.IO;
using System.Collections.Generic;
using System.IO.Compression;
using System.Linq;
using System.Text;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public partial class SimulationSaveLoadService : MonoBehaviour
{
    public const string CompressedSaveSearchPattern = "*.simv.json.gz";

    public readonly struct SaveFileInfo
    {
        public SaveFileInfo(string path, string fileName, DateTime lastWriteTimeLocal, DateTime lastWriteTimeUtc, long sizeBytes, string gridDescription = null)
        {
            Path = path;
            FileName = fileName;
            LastWriteTimeLocal = lastWriteTimeLocal;
            LastWriteTimeUtc = lastWriteTimeUtc;
            SizeBytes = sizeBytes;
            GridDescription = gridDescription;
        }

        public string Path { get; }
        public string FileName { get; }
        public DateTime LastWriteTimeLocal { get; }
        public DateTime LastWriteTimeUtc { get; }
        public long SizeBytes { get; }
        public string GridDescription { get; }
    }

    [Header("Capture References")]
    [SerializeField] private ReplicatorManager replicatorManager;
    [SerializeField] private ReplicatorSimulationPipeline simulationPipeline;
    [SerializeField] private SunSkyRotator sunSkyRotator;
    [SerializeField] private PlanetResourceMap planetResourceMap;
    [SerializeField] private PlanetGenerator planetGenerator;
    [SerializeField] private SimulationSpeedController simulationSpeedController;
    [SerializeField] private PlanetCellInspectorController planetCellInspectorController;

    [Header("Debug Save")]
    [SerializeField] private bool enableKeyboardQuickSave = true;
    [SerializeField] private bool enableKeyboardQuickLoad = true;
    [SerializeField] private bool useTimestampedFileNames = true;
    [Tooltip("Optional compatibility/debug export for old milestone-1 uncompressed .simv.json saves. The default save format is compressed JSON (.simv.json.gz).")]
    [SerializeField] private bool alsoWriteUncompressedDebugJson = false;
    [SerializeField] private bool prettyPrintUncompressedDebugJson = true;

    private void Awake()
    {
        ResolveReferences();
    }

    private void Update()
    {
#if ENABLE_INPUT_SYSTEM
        // Temporary debug hotkey for snapshot validation; a real UI Save button will be added later.
        if (Keyboard.current != null)
        {
            if (enableKeyboardQuickSave && Keyboard.current.f5Key.wasPressedThisFrame)
            {
                SaveSnapshot();
            }

            if (enableKeyboardQuickLoad && Keyboard.current.f9Key.wasPressedThisFrame)
            {
                var startup = Startup;
                if (startup != null && !startup.StartupComplete) startup.QuickLoadFromStartScreen();
                else LoadLatestDebugSnapshot();
            }
        }
#endif
    }

    [ContextMenu("Debug Save Simulation Snapshot")]
    public void SaveSnapshotFromContextMenu()
    {
        SaveSnapshot();
    }

    public string SaveLatestManualSnapshot()
    {
        return SaveSnapshot();
    }

    public void LoadLatestManualSnapshot()
    {
        LoadLatestDebugSnapshot();
    }

    public string LastError { get; private set; }
    internal string SaveDirectoryOverride { get; set; }
    public string SavesDirectory => SaveDirectoryOverride ?? Path.Combine(EcologyPlayerStorage.DataPath, "Saves");

    [ContextMenu("Debug Load Latest Simulation Snapshot")]
    public void LoadLatestDebugSnapshot()
    {
        LoadLatestSave();
    }

    public bool LoadLatestSave()
    {
        ResolveReferences();
        string path = FindLatestCompressedSavePath();
        if (string.IsNullOrEmpty(path))
        {
            LastError ??= "No snapshots found. Save a simulation first.";
            return false;
        }

        return LoadSnapshotFromPath(path);
    }

    public IReadOnlyList<SaveFileInfo> ListSaveFiles()
    {
        LastError = null;
        try { return EnumerateSaves(); }
        catch (Exception ex)
        {
            LastError = "Cannot list saves. " + ex.Message;
            Debug.LogWarning(LastError, this);
            return Array.Empty<SaveFileInfo>();
        }
    }

    private IReadOnlyList<SaveFileInfo> EnumerateSaves()
    {
        string saveDirectory = SavesDirectory;
        if (!Directory.Exists(saveDirectory))
        {
            return Array.Empty<SaveFileInfo>();
        }

        return Directory.GetFiles(saveDirectory, CompressedSaveSearchPattern)
            .Concat(Directory.GetFiles(saveDirectory, "*" + GeodesicArchive.Extension))
            .Where(file => !file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
            .Select(file => new FileInfo(file))
            .Where(info => info.Exists)
            .OrderByDescending(info => info.LastWriteTimeUtc)
            .Select(info => new SaveFileInfo(info.FullName, info.Name, info.LastWriteTime, info.LastWriteTimeUtc, info.Length, TryReadGridDescription(info.FullName)))
            .ToArray();
    }

    public bool LoadSnapshotFromPath(string path)
    {
        return LoadSnapshot(path);
    }

    public bool LoadSnapshot(string path)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try { return LoadWorld(path); }
        finally { Debug.Log($"[Snapshot] loadMs={watch.Elapsed.TotalMilliseconds:F2}", this); }
    }

    private bool LoadWorld(string path)
    {
        LastError = null;
        try
        {
            ResolveReferences();
            if (replicatorManager == null || planetGenerator == null || simulationPipeline == null || Startup == null)
                throw new InvalidOperationException("Load from the simulation scene.");
            bool geodesic = path.EndsWith(GeodesicArchive.Extension, StringComparison.OrdinalIgnoreCase);
            int level = 0;
            using var body = geodesic ? GeodesicArchive.Read(path, out level) : null;
            var legacy = geodesic ? null : ReadCompressedJson(path);
            if (geodesic) ApplyGeodesic(body, level, checking: true);
            else if (!ValidateSaveFile(legacy, out string error)) throw new InvalidDataException(error);

            // No frame can run during this synchronous commit. Keep a rollback
            // image for failures which only become visible during regeneration.
            bool running = replicatorManager.IsInitializedForSimulation;
            bool oldGeo = planetGenerator.CurrentGridType == PlanetGridType.GeodesicIcosphere;
            int oldLevel = planetGenerator.geodesicSimulationSubdivisionLevel;
            int speed = simulationPipeline.SimulationStepsPerFrame;
            var previous = Startup.CurrentConfig;
            var execution = Startup.StartupExperiments;
            using var rollback = running && oldGeo ? CaptureGeodesic() : null;
            var oldLegacy = running && !oldGeo ? BuildSaveFile() : null;
            try
            {
                if (geodesic) ApplyGeodesic(body, level, checking: false);
                else ApplyLegacy(path, legacy);
                ResetSimulationSpeedAfterLoad();
                RefreshUiAfterLoad();
                return true;
            }
            catch
            {
                if (rollback != null) ApplyGeodesic(rollback, oldLevel, checking: false);
                else
                {
                    Startup.CancelSnapshotRestore(previous, execution);
                    if (oldLegacy != null) ApplyLegacy("rollback", oldLegacy);
                }
                replicatorManager.SetSimulationTiming(speed);
                throw;
            }
        }
        catch (Exception ex)
        {
            LastError = ex is EndOfStreamException || ex is FileNotFoundException
                ? "Save missing or incomplete. Refresh the list and choose another snapshot."
                : "Load failed. " + ex.Message;
            Debug.LogWarning($"Snapshot '{path}' could not be loaded. {ex}", this);
            return false;
        }
    }

    private void ApplyLegacy(string path, SimulationSaveFile saveFile)
    {
        bool pipelineWasEnabled = simulationPipeline != null && simulationPipeline.enabled;
        if (simulationPipeline != null)
        {
            simulationPipeline.enabled = false;
        }

        bool sunRestored = false;
        bool resourceMapRestored = false;
        try
        {
            if (simulationPipeline != null)
            {
                simulationPipeline.ApplyClockSnapshot(saveFile.clock);
            }
            else if (replicatorManager != null)
            {
                replicatorManager.ApplyClockSnapshot(saveFile.clock);
            }

            sunRestored = sunSkyRotator != null && sunSkyRotator.ApplySnapshot(saveFile.sun, saveFile.clock);

            if (planetGenerator != null)
            {
                if (saveFile.planetGenerator?.available == true && saveFile.planetGenerator.generationVersion > 0)
                    planetGenerator.ApplyStartupSeed(saveFile.planetGenerator.masterSeed, false);
                planetGenerator.ApplyStartupGrid(saveFile.grid.gridType, saveFile.grid.cubeSphereResolution > 0 ? saveFile.grid.cubeSphereResolution : (saveFile.planetGenerator != null ? saveFile.planetGenerator.resolution : planetGenerator.resolution), saveFile.grid.geodesicSubdivisionLevel);
                planetGenerator.InitializeAuthoritativePlanet("Load Game snapshot");
            }

            if (planetResourceMap != null)
            {
                planetResourceMap.InitializeForFinalPlanet("Load Game generated base resources before mutable restore", false);
                resourceMapRestored = planetResourceMap.ApplyMutableResourceSnapshot(saveFile.resourceMap);
            }
            else if (saveFile.resourceMap != null)
            {
                Debug.LogWarning("Mutable planet resource restore skipped: no PlanetResourceMap is available to receive the snapshot.", this);
            }
            else
            {
                Debug.LogWarning("Mutable planet resources not present in save; keeping generated/default values.", this);
            }

            if (!replicatorManager.InitializeForSimulation(false) ||
                !replicatorManager.ApplyPopulationSnapshot(saveFile.population))
                throw new InvalidDataException("Cannot restore legacy population.");
        }
        finally
        {
            if (simulationPipeline != null)
            {
                simulationPipeline.enabled = pipelineWasEnabled;
            }
        }

        Debug.Log(BuildLoadDiagnosticLog(path, saveFile, sunRestored, resourceMapRestored), this);
    }

    private void ResetSimulationSpeedAfterLoad()
    {
        const int defaultStepsPerFrame = 1;

        if (replicatorManager != null)
        {
            replicatorManager.SetSimulationTiming(defaultStepsPerFrame);
            return;
        }

        if (simulationPipeline != null)
        {
            simulationPipeline.SetSimulationStepsPerFrame(defaultStepsPerFrame);
        }
    }

    private void RefreshUiAfterLoad()
    {
        simulationSpeedController ??= FindFirstObjectByType<SimulationSpeedController>();
        simulationSpeedController?.RefreshFromSimulationTiming();

        planetCellInspectorController ??= FindFirstObjectByType<PlanetCellInspectorController>();
        planetCellInspectorController?.ClearSelection();
    }

    public string SaveSnapshot()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try { return SaveWorld(); }
        finally { Debug.Log($"[Snapshot] saveMs={watch.Elapsed.TotalMilliseconds:F2}", this); }
    }

    private string SaveWorld()
    {
        LastError = null;
        try
        {
            ResolveReferences();
            if (planetGenerator == null || !planetGenerator.IsPlanetInitialized ||
                replicatorManager == null || !replicatorManager.IsInitializedForSimulation)
                throw new InvalidOperationException("Start a simulation before saving.");
            return planetGenerator.CurrentGridType == PlanetGridType.GeodesicIcosphere
                ? SaveGeodesic() : SaveLegacy();
        }
        catch (Exception ex)
        {
            LastError = ex is IOException && !(ex is InvalidDataException) || ex is UnauthorizedAccessException
                ? "Save failed. Check free space and write access to the Saves folder."
                : "Save failed. " + ex.Message;
            Debug.LogWarning($"Cannot save snapshot. {ex}", this);
            return null;
        }
    }

    private string SaveLegacy()
    {
        SimulationSaveFile saveFile = BuildSaveFile();
        string saveDirectory = SavesDirectory;
        Directory.CreateDirectory(saveDirectory);

        string fileName = useTimestampedFileNames
            ? $"simv-{DateTime.Now:yyyyMMdd-HHmmss}.simv.json.gz"
            : "quicksave.simv.json.gz";
        string fullPath = Path.Combine(saveDirectory, fileName);

        // Compatibility note: old .simv.json debug saves were uncompressed milestone-1 saves.
        // The default save format is now compressed JSON (.simv.json.gz) with the same DTO structure.
        string json = JsonUtility.ToJson(saveFile, false);
        long uncompressedJsonBytes = Encoding.UTF8.GetByteCount(json);
        WriteCompressedJsonAtomic(fullPath, json);

        if (alsoWriteUncompressedDebugJson)
        {
            string debugJsonPath = Path.Combine(saveDirectory, Path.GetFileNameWithoutExtension(fullPath));
            string debugJson = prettyPrintUncompressedDebugJson ? JsonUtility.ToJson(saveFile, true) : json;
            WriteTextAtomic(debugJsonPath, debugJson);
        }

        FileInfo compressedFile = new FileInfo(fullPath);
        Debug.Log(BuildDiagnosticLog(fullPath, compressedFile.Length, uncompressedJsonBytes, saveFile), this);
        return fullPath;
    }

    private SimulationSaveFile BuildSaveFile()
    {
        PlanetResourceMapSnapshot resourceSnapshot = planetResourceMap != null
            ? planetResourceMap.CaptureSnapshotSummary()
            : new PlanetResourceMapSnapshot { available = false };

        ReplicatorPopulationSnapshot populationSnapshot = replicatorManager != null
            ? replicatorManager.CapturePopulationSnapshot()
            : new ReplicatorPopulationSnapshot();

        SimulationClockSnapshot clockSnapshot = simulationPipeline != null
            ? simulationPipeline.CaptureClockSnapshot()
            : replicatorManager != null ? replicatorManager.CaptureClockSnapshot() : new SimulationClockSnapshot();

        SimulationSaveDiagnostics diagnostics = new SimulationSaveDiagnostics
        {
            replicatorCount = populationSnapshot != null ? populationSnapshot.count : 0,
            resourceCellCount = resourceSnapshot != null ? resourceSnapshot.cellCount : 0,
            layeredOceanEnabled = resourceSnapshot != null && resourceSnapshot.layeredOceanEnabled,
            o2Sum = resourceSnapshot != null && resourceSnapshot.resourceSums != null ? resourceSnapshot.resourceSums.o2 : 0d,
            co2Sum = resourceSnapshot != null && resourceSnapshot.resourceSums != null ? resourceSnapshot.resourceSums.co2 : 0d,
            organicCSum = resourceSnapshot != null && resourceSnapshot.resourceSums != null ? resourceSnapshot.resourceSums.organicC : 0d,
            temperatureMinKelvin = resourceSnapshot != null && resourceSnapshot.temperature != null ? resourceSnapshot.temperature.minKelvin : 0f,
            temperatureMaxKelvin = resourceSnapshot != null && resourceSnapshot.temperature != null ? resourceSnapshot.temperature.maxKelvin : 0f,
            temperatureMeanKelvin = resourceSnapshot != null && resourceSnapshot.temperature != null ? resourceSnapshot.temperature.meanKelvin : 0f
        };

        return new SimulationSaveFile
        {
            schemaVersion = SimulationSaveFile.CurrentSchemaVersion,
            applicationVersion = Application.version,
            unityVersion = Application.unityVersion,
            savedUtc = DateTime.UtcNow.ToString("o"),
            clock = clockSnapshot,
            sun = sunSkyRotator != null ? sunSkyRotator.CaptureSnapshot() : new SunSkySnapshot { available = false },
            grid = CapturePlanetGridMetadata(),
            planetGenerator = CapturePlanetGeneratorSnapshot(),
            resourceMap = resourceSnapshot,
            population = populationSnapshot,
            diagnostics = diagnostics
        };
    }

    private PlanetGridMetadata CapturePlanetGridMetadata()
    {
        PlanetGridType type = planetGenerator != null ? planetGenerator.CurrentGridType : PlanetGridType.LegacyCubeSphere;
        return new PlanetGridMetadata
        {
            gridType = type,
            cubeSphereResolution = planetGenerator != null ? planetGenerator.resolution : 0,
            geodesicSubdivisionLevel = planetGenerator != null ? planetGenerator.geodesicSubdivisionLevel : 0,
            gridTopologyVersion = 1,
            gridTopologyHash = type == PlanetGridType.GeodesicIcosphere && planetGenerator != null && planetGenerator.GeodesicTopology != null
            ? $"geo-v1-s{planetGenerator.geodesicSubdivisionLevel}-c{planetGenerator.GeodesicTopology.CellCount}-t{planetGenerator.GeodesicTopology.TriangleCount}"
            : null
        };
    }

    private PlanetGeneratorSnapshot CapturePlanetGeneratorSnapshot()
    {
        if (planetGenerator == null)
        {
            return new PlanetGeneratorSnapshot { available = false };
        }

        return new PlanetGeneratorSnapshot
        {
            available = true,
            resolution = planetGenerator.resolution,
            radius = planetGenerator.BasePlanetRadius,
            seaLevel = 0f, // TODO: capture PlanetGenerator sea-level once the generator exposes an authoritative field.
            masterSeed = planetGenerator.randomSeed,
            generationVersion = PlanetGenerator.GenerationVersion,
            usePlanetSeedForTerrain = planetGenerator.usePlanetSeedForTerrain,
            customTerrainSeed = planetGenerator.customTerrainSeed,
            usePlanetSeedForVisuals = planetGenerator.usePlanetSeedForVisuals,
            customVisualSeed = planetGenerator.customVisualSeed
        };
    }

    private static SimulationSaveFile ReadCompressedJson(string path)
    {
        using (FileStream fileStream = File.OpenRead(path))
        using (GZipStream gzipStream = new GZipStream(fileStream, System.IO.Compression.CompressionMode.Decompress))
        using (StreamReader reader = new StreamReader(gzipStream, Encoding.UTF8))
        {
            string json = reader.ReadToEnd();
            return JsonUtility.FromJson<SimulationSaveFile>(json);
        }
    }

    private string FindLatestCompressedSavePath()
    {
        IReadOnlyList<SaveFileInfo> saves = ListSaveFiles();
        return saves.Count > 0 ? saves[0].Path : null;
    }

    private static bool ValidateSaveFile(SimulationSaveFile saveFile, out string error)
    {
        if (saveFile == null)
        {
            error = "save file JSON could not be deserialized.";
            return false;
        }

        if (saveFile.schemaVersion < 1 || saveFile.schemaVersion > SimulationSaveFile.CurrentSchemaVersion)
        {
            error = $"unsupported schema version {saveFile.schemaVersion}.";
            return false;
        }

        if (saveFile.population == null || saveFile.population.replicators == null)
        {
            error = "population snapshot is missing.";
            return false;
        }

        if (saveFile.population.count != saveFile.population.replicators.Count)
        {
            error = $"population count mismatch: count={saveFile.population.count}, records={saveFile.population.replicators.Count}.";
            return false;
        }

        if (saveFile.clock == null)
        {
            saveFile.clock = new SimulationClockSnapshot();
            Debug.LogWarning("Simulation snapshot has no clock; using zero-time fallback.");
        }
        saveFile.grid ??= new PlanetGridMetadata { gridType = PlanetGridType.LegacyCubeSphere };

        if (saveFile.grid.gridType != PlanetGridType.LegacyCubeSphere ||
            saveFile.planetGenerator?.resolution > 240 || saveFile.planetGenerator?.resolution < 0 ||
            saveFile.grid.cubeSphereResolution < 0 || saveFile.grid.cubeSphereResolution > 240 ||
            !double.IsFinite(saveFile.clock.simulationTimeSeconds) || saveFile.clock.simulationTimeSeconds < 0 ||
            saveFile.population.replicators.Any(agent => agent == null))
        {
            error = "Invalid legacy grid, population or clock. Geodesic worlds require a .simv.geo.gz save.";
            return false;
        }
        error = null;
        return true;
    }

    private string BuildLoadDiagnosticLog(string path, SimulationSaveFile saveFile, bool sunRestored, bool resourceMapRestored)
    {
        ResourceArrayDiagnosticsSnapshot fe2 = planetResourceMap != null
            ? planetResourceMap.CaptureDissolvedFe2PlusDiagnostics()
            : saveFile.resourceMap != null ? saveFile.resourceMap.dissolvedFe2PlusDiagnostics : null;

        return "Loaded simulation snapshot:\n" +
            $"Path: {path}\n" +
            $"Schema: {saveFile.schemaVersion}\n" +
            $"Grid: {FormatGridDescription(saveFile.grid)}\n" +
            $"Saved UTC: {saveFile.savedUtc}\n" +
            $"Simulation time: {(saveFile.clock != null ? saveFile.clock.simulationTimeSeconds : 0d):F3}\n" +
            $"Step count: {(saveFile.clock != null ? saveFile.clock.simulationStepCount : 0)}\n" +
            $"Replicators loaded: {(saveFile.population != null ? saveFile.population.count : 0)}\n" +
            $"Sun phase restored: {sunRestored}\n" +
            $"Resource map restored: {resourceMapRestored} (mutable resource arrays)\n" +
            $"Dissolved Fe2+ restored: {resourceMapRestored}\n" +
            $"Dissolved Fe2+ length: {(fe2 != null ? fe2.arrayLength : 0)}\n" +
            $"Dissolved Fe2+ sum/min/max after apply: {(fe2 != null ? fe2.sum : 0d):F6}/{(fe2 != null ? fe2.min : 0f):F6}/{(fe2 != null ? fe2.max : 0f):F6}";
    }

    private static void WriteCompressedJsonAtomic(string path, string json)
    {
        string tempPath = path + ".tmp";

        try
        {
            using (FileStream fileStream = File.Create(tempPath))
            using (GZipStream gzipStream = new GZipStream(fileStream, System.IO.Compression.CompressionLevel.Optimal))
            using (StreamWriter writer = new StreamWriter(gzipStream, Encoding.UTF8))
            {
                writer.Write(json);
            }

            ReplaceFile(tempPath, path);
        }
        catch
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }

            throw;
        }
    }

    private static void WriteTextAtomic(string path, string text)
    {
        string tempPath = path + ".tmp";

        try
        {
            File.WriteAllText(tempPath, text, Encoding.UTF8);
            ReplaceFile(tempPath, path);
        }
        catch
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }

            throw;
        }
    }

    private static void ReplaceFile(string tempPath, string finalPath)
    {
        if (File.Exists(finalPath))
        {
            File.Replace(tempPath, finalPath, null);
        }
        else
        {
            File.Move(tempPath, finalPath);
        }
    }

    private string BuildDiagnosticLog(string path, long compressedBytes, long uncompressedJsonBytes, SimulationSaveFile saveFile)
    {
        TemperatureSummarySnapshot temp = saveFile.resourceMap != null ? saveFile.resourceMap.temperature : null;
        ResourceSumsSnapshot sums = saveFile.resourceMap != null ? saveFile.resourceMap.resourceSums : null;
        PlanetResourceMapSnapshot resources = saveFile.resourceMap;
        ResourceArrayDiagnosticsSnapshot fe2 = resources != null ? resources.dissolvedFe2PlusDiagnostics : null;
        return "Saved simulation snapshot:\n" +
            $"Path: {path}\n" +
            $"Compressed size: {BytesToMegabytes(compressedBytes):F3} MB\n" +
            $"Uncompressed JSON size estimate: {BytesToMegabytes(uncompressedJsonBytes):F3} MB\n" +
            $"Replicators: {(saveFile.population != null ? saveFile.population.count : 0)}\n" +
            $"Schema: {saveFile.schemaVersion}\n" +
            $"Grid: {FormatGridDescription(saveFile.grid)}\n" +
            $"Simulation time: {(saveFile.clock != null ? saveFile.clock.simulationTimeSeconds : 0d):F3}\n" +
            $"Step count: {(saveFile.clock != null ? saveFile.clock.simulationStepCount : 0)}\n" +
            $"Resource cells: {(saveFile.resourceMap != null ? saveFile.resourceMap.cellCount : 0)}\n" +
            $"Layered ocean: {saveFile.resourceMap != null && saveFile.resourceMap.layeredOceanEnabled}\n" +
            $"O2 sum: {(sums != null ? sums.o2 : 0d):F6}\n" +
            $"CO2 sum: {(sums != null ? sums.co2 : 0d):F6}\n" +
            $"OrganicC sum: {(sums != null ? sums.organicC : 0d):F6}\n" +
            $"Dissolved Fe2+ saved: {fe2 != null && fe2.present}\n" +
            $"Dissolved Fe2+ length: {(fe2 != null ? fe2.arrayLength : 0)}\n" +
            $"Dissolved Fe2+ sum/min/max: {(fe2 != null ? fe2.sum : 0d):F6}/{(fe2 != null ? fe2.min : 0f):F6}/{(fe2 != null ? fe2.max : 0f):F6}\n" +
            $"Temperature min/max/mean: {(temp != null ? temp.minKelvin : 0f):F2}/{(temp != null ? temp.maxKelvin : 0f):F2}/{(temp != null ? temp.meanKelvin : 0f):F2}\n" +
            "Mutable planet resources saved:\n" +
            BuildSavedResourceDiagnostics("CO2", resources != null ? resources.co2Diagnostics : null) + "\n" +
            BuildSavedResourceDiagnostics("O2", resources != null ? resources.o2Diagnostics : null) + "\n" +
            BuildSavedResourceDiagnostics("OrganicC", resources != null ? resources.organicCDiagnostics : null) + "\n" +
            BuildSavedResourceDiagnostics("H2S", resources != null ? resources.h2sDiagnostics : null) + "\n" +
            BuildSavedResourceDiagnostics("H2", resources != null ? resources.h2Diagnostics : null) + "\n" +
            BuildSavedResourceDiagnostics("CH4", resources != null ? resources.ch4Diagnostics : null) + "\n" +
            BuildSavedResourceDiagnostics("S0", resources != null ? resources.s0Diagnostics : null) + "\n" +
            BuildSavedResourceDiagnostics("Fe2+", resources != null ? resources.dissolvedFe2PlusDiagnostics : null) + "\n" +
            BuildSavedResourceDiagnostics("Temperature", resources != null ? resources.surfaceTemperatureDiagnostics : null);
    }

    private static string BuildSavedResourceDiagnostics(string name, ResourceArrayDiagnosticsSnapshot diagnostics)
    {
        bool present = diagnostics != null && diagnostics.present;
        return $"{name}: {present} length={(diagnostics != null ? diagnostics.arrayLength : 0)} sum={(diagnostics != null ? diagnostics.sum : 0d):F6} min={(diagnostics != null ? diagnostics.min : 0f):F6} max={(diagnostics != null ? diagnostics.max : 0f):F6}";
    }

    private static double BytesToMegabytes(long bytes)
    {
        return bytes / (1024d * 1024d);
    }

    private static string FormatGridDescription(PlanetGridMetadata grid)
    {
        if (grid == null || grid.gridType == PlanetGridType.LegacyCubeSphere)
        {
            return $"Cube sphere, resolution {(grid != null ? grid.cubeSphereResolution : 0)}";
        }
        return $"Geodesic icosphere, subdivision {grid.geodesicSubdivisionLevel}";
    }

    private static string TryReadGridDescription(string path)
    {
        try
        {
            if (path.EndsWith(GeodesicArchive.Extension, StringComparison.OrdinalIgnoreCase))
            {
                using var reader = new BinaryReader(File.OpenRead(path));
                return $"Geodesic icosphere, subdivision {GeodesicArchive.Header(reader)}";
            }
            SimulationSaveFile save = ReadCompressedJson(path);
            save.grid ??= new PlanetGridMetadata { gridType = PlanetGridType.LegacyCubeSphere, cubeSphereResolution = save.planetGenerator != null ? save.planetGenerator.resolution : 0 };
            return FormatGridDescription(save.grid);
        }
        catch
        {
            return "Grid metadata unavailable";
        }
    }

    private void ResolveReferences()
    {
        if (replicatorManager == null) replicatorManager = FindFirstObjectByType<ReplicatorManager>();
        if (simulationPipeline == null) simulationPipeline = FindFirstObjectByType<ReplicatorSimulationPipeline>();
        if (sunSkyRotator == null) sunSkyRotator = FindFirstObjectByType<SunSkyRotator>();
        if (planetResourceMap == null) planetResourceMap = FindFirstObjectByType<PlanetResourceMap>();
        if (planetGenerator == null) planetGenerator = FindFirstObjectByType<PlanetGenerator>();
        if (simulationSpeedController == null) simulationSpeedController = FindFirstObjectByType<SimulationSpeedController>();
        if (planetCellInspectorController == null) planetCellInspectorController = FindFirstObjectByType<PlanetCellInspectorController>();
    }
}
