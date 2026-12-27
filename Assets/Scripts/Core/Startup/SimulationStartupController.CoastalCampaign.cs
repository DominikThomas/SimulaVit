#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

public partial class SimulationStartupController
{
    internal SimulationStartupConfig CoastalCampaignDefaults(PlanetGenerator planet)
    {
        planetGenerator = planet;
        var scene = planet.gameObject.scene;
        foreach (var root in scene.GetRootGameObjects())
        {
            if (planetResourceMap == null) planetResourceMap = root.GetComponentInChildren<PlanetResourceMap>(true);
            if (ventVisualizer == null) ventVisualizer = root.GetComponentInChildren<VentVisualizer>(true);
            if (replicatorManager == null) replicatorManager = root.GetComponentInChildren<ReplicatorManager>(true);
            if (sunSkyRotator == null) sunSkyRotator = root.GetComponentInChildren<SunSkyRotator>(true);
        }
        CaptureSceneDefaults();
        return defaults.Clone();
    }

    internal IEnumerable<PlanetGenerationProgress> GenerateCoastalCampaignPlanet(SimulationStartupConfig configuration)
    {
        if (Application.isPlaying || planetGenerator == null || planetGenerator.IsPlanetInitialized ||
            configuration.gridType != PlanetGridType.GeodesicIcosphere || configuration.useRandomSeed)
            throw new InvalidOperationException("A coastal campaign requires a fresh Edit Mode geodesic world and a fixed seed.");
        currentConfig = configuration;
        ApplyVentVisualSettings();
        planetGenerator.InitializeCoastalCampaignPreview();
        planetGenerator.BypassGeodesicCarvingCache = true;
        foreach (var progress in GenerateConfiguredPlanetStages(configuration, configuration.planetSeed, false, "Coastal audit campaign"))
            yield return progress;
    }
}
#endif
