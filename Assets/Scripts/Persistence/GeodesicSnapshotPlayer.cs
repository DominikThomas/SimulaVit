#if SIMULAVIT_SNAPSHOT_PLAYER
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

// Only present in the isolated validation build. The operator uses the real
// Escape menu and startup picker. This driver never invokes save or load.
internal sealed class GeodesicSnapshotPlayer : MonoBehaviour
{
    private bool resume, fine;
    private int frames;
    private ReplicatorManager manager;
    private PlanetGenerator planet;
    private SimulationSaveLoadService saves;
    private ReplicatorSimulationPipeline clock;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Boot()
    {
        var args = Environment.GetCommandLineArgs();
        string path = Environment.GetEnvironmentVariable("SIMULAVIT_SNAPSHOT_DATA");
        if (Application.isBatchMode || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null ||
            !Path.IsPathFullyQualified(path)) throw new InvalidOperationException("Use an isolated rendered validation directory.");
        EcologyPlayerStorage.IsolatedPath = path;
        Directory.CreateDirectory(path);
        Application.runInBackground = true;
        var driver = new GameObject("Snapshot validation").AddComponent<GeodesicSnapshotPlayer>();
        driver.resume = Array.IndexOf(args, "-resumeWorld") >= 0;
        driver.fine = Array.IndexOf(args, "-fineStep") >= 0;
        DontDestroyOnLoad(driver.gameObject);
    }

    private void Seen(Camera camera) { if (camera.cameraType == CameraType.Game) frames++; }
    private void Rendered(ScriptableRenderContext _, Camera camera) => Seen(camera);

    private IEnumerator Start()
    {
        RenderPipelineManager.endCameraRendering += Rendered;
        var startup = FindFirstObjectByType<SimulationStartupController>();
        while (!startup.HasEnteredStartupMenu) yield return null;
        manager = FindFirstObjectByType<ReplicatorManager>();
        planet = FindFirstObjectByType<PlanetGenerator>();
        saves = FindFirstObjectByType<SimulationSaveLoadService>();
        clock = manager.GetComponent<ReplicatorSimulationPipeline>();
        int start = fine ? 527 : 35;
        int end = fine ? 827 : 55;
        if (!resume)
        {
            var c = startup.CurrentConfig;
            c.gridType = PlanetGridType.GeodesicIcosphere;
            c.planetSeed = 283;
            c.useRandomSeed = false;
            c.geodesicSubdivisionLevel = 4;
            c.geodesicBiologicalStepSeconds = fine ? 1f/30f : .5f;
            c.geodesicSeaLevelControlMode = GeodesicSeaLevelControlMode.TargetAreaCoverage;
            c.geodesicTargetOceanCoveragePercent = 75f;
            c.geodesicResourceTransportIntervalSeconds = 5f;
            c.approximateThermalIntervalSeconds = 2f;
            c.initialSpawnCount = 100;
            c.geodesicFounderEmergenceMode = GeodesicFounderEmergenceMode.Gradual;
            c.geodesicFounderMeanIntervalSeconds = .3f;
            c.geodesicBiologySpawnDelaySeconds = 0f;
            c.enablePerformanceRecording = false;
            c.biology.geodesicAvailability = new GeodesicBiologyAvailability
            {
                metabolismMask = GeodesicBiologyAvailability.AllMetabolisms,
                locomotionMask = GeodesicBiologyAvailability.AllLocomotions
            };
            c.biology.geodesicPhotosyntheticFounderCount = fine ? 1000 : 10000;
            c.biology.maxPopulation = fine ? 3000 : 30000;
            c.biology.defaultBiomassTarget = .04f;
            c.biology.divisionEnergyCost = .05f;
            c.biology.reproductionRate = .35f;
            c.biology.photosynthesisCo2PerTickAtFullInsolation = .04f;
            manager.minLifespan = 18f;
            manager.maxLifespan = 40f;
            startup.StartSimulationPaused();
        }
        while (!startup.StartupComplete) yield return null;
        manager.SetSimulationTiming(0);
        if (!resume) yield return Advance(start);
        Record("checkpoint");
        if (!resume)
        {
            manager.OpenSnapshotMenu();
            Debug.Log("[Replay] Waiting for HUD Save Simulation");
            while (saves.ListSaveFiles().Count == 0) yield return null;
            while (Time.timeScale == 0f) yield return null;
        }
        yield return Advance(fine ? 600 : 40);
        Record("transport");
        yield return Advance(end);
        Record("turnover");
        Application.Quit();
    }

    private IEnumerator Advance(int target)
    {
        // Retain the production fixed demand path. Limit work to one step
        // near the comparison boundary, regardless of render frame duration.
        clock.FixedStepBudgetOverrideMilliseconds = .01;
        manager.SetSimulationTiming(100);
        while (manager.SimulationStepCount < target) yield return null;
        manager.SetSimulationTiming(0);
        if (manager.SimulationStepCount != target) throw new InvalidOperationException("Missed boundary");
    }

    private void Record(string label)
    {
        var r = planet.GetComponent<GeodesicOceanResourceField>();
        var thermal = planet.GetComponent<GeodesicSurfaceTemperatureField>();
        string hash = manager.ReplayDigest(planet);
        using var body = saves.CaptureGeodesic();
        string stem = Path.Combine(EcologyPlayerStorage.DataPath, (resume ? "resume-" : "control-") + label);
        using (var output = File.Create(stem + ".bin")) body.WriteTo(output);
        var work = manager.GeodesicPerformanceWork;
        string line = $"[Replay] {label} device={SystemInfo.graphicsDeviceType} renders={frames} time={clock.SimulationTimeSeconds:R} step={manager.SimulationStepCount} alive={manager.TotalPopulation} births={work.Births} deaths={work.Deaths} transport={r.CompletedTransportTicks} chemistry={planet.GetComponent<GeodesicAbioticChemistry>().ChemistryTicks} thermal={thermal.SurfaceTemperatureTickSequence} sha256={hash}";
        File.WriteAllText(stem + ".txt", line);
        Debug.Log(line);
    }
}

public partial class ReplicatorManager
{
    internal void OpenSnapshotMenu() => hudPresenter.ToggleMenu();
    internal string ReplayDigest(PlanetGenerator p) => GeodesicAuthorityDigest.Compute(populationState, agents,
        geodesicBiology, p.GetComponent<GeodesicOceanResourceField>(), p.GetComponent<GeodesicSurfaceTemperatureField>(),
        p.GetComponent<GeodesicOceanTemperatureField>(), p.GetComponent<GeodesicAtmosphereField>(), p, false);
}
#endif
