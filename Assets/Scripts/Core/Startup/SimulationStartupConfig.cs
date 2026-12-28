using System;
using UnityEngine;

[Serializable]
public class SimulationStartupConfig
{
    public const float DefaultAirSeaExchangeHalfLifeSeconds = 300f;
    public const float DefaultVentProductionMultiplier = 1f;
    public const float DefaultPopulationTelemetryIntervalSimSeconds = 30f;
    public const float MaximumVentProductionMultiplier = 1000000f;
    [Header("Planet")]
    public int planetSeed = 12345;
    public bool useRandomSeed = true;
    public PlanetGridType gridType = PlanetGridType.LegacyCubeSphere;
    [Range(3, 240)] public int cubeSphereResolution = 10;
    [Range(0, GeodesicGridTopology.MaxSupportedSubdivision)] public int geodesicSubdivisionLevel = 3;
    public GeodesicSeaLevelControlMode geodesicSeaLevelControlMode = GeodesicSeaLevelControlMode.ManualOffset;
    [Range(0f, 100f)] public float geodesicTargetOceanCoveragePercent = 45f;
    public float geodesicSeaLevelOffset;
    public float geodesicOceanWorldMinimumDepth = 0.06f;
    public bool enableGeodesicRivers = true;

    [Header("Sun / Seasons")]
    [Range(0f, 90f)] public float axisTiltDegrees = 23.5f;
    [Min(0.01f)] public float dayLengthSeconds = 480f;
    [Min(1f)] public float yearLengthInDays = 100f;

    [Header("Climate")]
    public float baseTempKelvin = 273.15f;
    public float insolationTempGain = 45f;

    [Header("Dissolved Ocean Gases")]
    public float initialCO2 = 1.0f;
    public float initialO2 = 0.01f;
    public float initialCH4 = 0f;

    [Header("Geodesic Atmosphere")]
    [Tooltip("Normal startup atmosphere pressure. Dense-atmosphere authoring must be enabled explicitly in Advanced settings.")]
    public float initialAtmospherePressureBar = 0.85f;
    [Range(0f, 1f)] public float atmosphericCO2Fraction = 1f / 17f;
    [Range(0f, 1f)] public float atmosphericO2Fraction = 0f;
    [Range(0f, 1f)] public float atmosphericCH4Fraction = 0f;
    [Range(0f, 1f)] public float atmosphericH2Fraction = 0f;
    [Range(0f, 1f)] public float atmosphericH2SFraction = 0f;
    [Tooltip("Explicit opt-in for startup pressures above the normal 5 bar range.")]
    public bool allowDenseAtmosphere;

    // Derived compatibility values. New UI/configuration authority is total pressure plus
    // composition; schema-v6 and older files are explicitly migrated from these partials.
    [HideInInspector] public float atmosphericN2Bar = 0.8f;
    [HideInInspector] public float atmosphericCO2Bar = 0.05f;
    public float atmosphericO2Bar = 0f;
    public float atmosphericCH4Bar = 0f;
    public float atmosphericH2Bar = 0f;
    public float atmosphericH2SBar = 0f;

    [Header("Ocean Chemistry")]
    public float initialDissolvedFe2Plus = 8f;

    [Header("Vents")]
    [Range(0f, 1f)] public float ventClustering = 0.65f;
    // Legacy Cube Sphere rates. Field names and behavior are retained for saved-config compatibility.
    public float ventH2PerTick = 0.006f;
    public float ventH2SPerTick = 0.004f;
    public float ventCO2PerTick = 0.02f;
    [Tooltip("Legacy Cube Sphere Fe2 vent rate. Geodesic uses its separate physical-rate field.")]
    public float ventFe2PerTick = 0.002f;
    [Range(0f, MaximumVentProductionMultiplier)]
    public float geodesicVentProductionMultiplier = DefaultVentProductionMultiplier;
    [Tooltip("Geodesic physical vent inventory rate in concentration*km3 per simulated second.")]
    public float geodesicVentH2PhysicalPerSecond = 10f;
    [Tooltip("Provisional uncalibrated Geodesic physical rate; zero disables this source.")]
    public float geodesicVentH2SPhysicalPerSecond = 0f;
    [Tooltip("Provisional uncalibrated Geodesic physical rate; zero disables this source.")]
    public float geodesicVentCO2PhysicalPerSecond = 0f;
    [Tooltip("Provisional uncalibrated Geodesic physical rate; zero disables this source.")]
    public float geodesicVentFe2PhysicalPerSecond = 0f;
    [Range(0f, 1f)] public float terrestrialVentFraction = 0.25f;

    [Header("Advanced Vent Visual Effects")]
    public VentVisualSettings ventVisuals = VentVisualSettings.Defaults;

    [Header("Performance Recording")]
    public bool enablePerformanceRecording;
    public bool performanceWriteCsv = true;
    public bool performanceLogSummaryToConsole;
    [Min(SimulationPerformanceAnalyzer.MinimumSummaryIntervalSeconds)]
    public float performanceSummaryIntervalSeconds = SimulationPerformanceAnalyzer.DefaultSummaryIntervalSeconds;
    public bool performanceAppendTimestampToCsvFileName = true;

    [Header("Debug Settings / River Debug")]
    [Tooltip("Displays river reaches omitted because they rise uphill. Diagnostic only; these do not become valid drainage routes.")]
    public bool showRejectedUphillRiverSegments;
    [Tooltip("Audits every rendered river segment against the completed visible terrain. Downhill segments retain their normal colour; visually uphill sections are shown yellow, orange or red. This does not alter routing.")]
    public bool colourRenderedRiversByVisibleTerrainGrade;
    [Tooltip("Purple marks declared closed basins; white marks unexpected routing failures. Diagnostic only; no lakes are created.")]
    public bool showRiverTerminationReasons;
    public GeodesicCoastalAuditSettings coastalAudit;
    public GeodesicCoastalCorrectionSettings coastalCorrection = GeodesicCoastalCorrectionSettings.Defaults;

    [Header("Population")]
    [Min(0)] public int initialSpawnCount = 100;
    public SimulationStartupBiologyConfig biology = new SimulationStartupBiologyConfig();

    [Header("Simulation")]
    public bool startPaused;
    public float simulationSpeedMultiplier = SimulationSpeedController.DefaultRequestedMultiplier;

    [Header("Advanced Geodesic Ocean")]
    [Tooltip("Prevents small enclosed terrain depressions below global sea level from automatically becoming ocean. These basins can later support proper lakes.")]
    public bool excludeSmallDisconnectedSeas;
    [Range(0f, GeodesicOceanConnectivity.MaximumAreaFraction)]
    public float minimumOceanComponentAreaFraction = GeodesicOceanConnectivity.DefaultMinimumAreaFraction;

    [Header("Advanced Geodesic Terrain")]
    [Tooltip("Experimental geological reconstruction of originally excluded inland basins.")]
    public bool infillExcludedInlandBasins;
    public GeodesicBasinInfillLimits basinInfillLimits = GeodesicBasinInfillLimits.Defaults;

    [Tooltip(GeodesicInlandUplift.Help)]
    [Range(0f, GeodesicInlandUplift.MaximumMagnitude)] public float inlandElevationMagnitude = 0f;

    [Header("Advanced Geodesic Hydrology")]
    [Tooltip(GeodesicValleyCarving.Help)] public bool enableTerminationValleyCarving;
    [Range(1, 5)] public int valleyCarvingPasses = 1;
    [Range(0f, 1f)] public float maximumValleyCarveDepth = GeodesicValleyCarving.DefaultDepth;
    [Min(0f)] public float minimumValleyCarveRunoff = GeodesicValleyCarving.DefaultRunoff;
    [Range(0f, 1f)] public float valleyCarveWidth = GeodesicValleyCarving.DefaultWidth;
    public bool showValleyCarvingDebug;
    [Min(0.01f)] public float riverFlowThreshold = GeodesicRiverSystem.DefaultRiverFlowThreshold;
    [Min(0.01f)] public float majorRiverThreshold = GeodesicRiverSystem.DefaultMajorRiverThreshold;
    public bool colourRiversByUltimateDestination;
    public HydrologyTerrainMode hydrologyTerrainMode = HydrologyTerrainMode.Visible;
    // Compatibility for the preserved first experiment and its capture/tests.
    public bool useLowFrequencyTerrainForHydrology
    {
        get => hydrologyTerrainMode == HydrologyTerrainMode.ReducedRidgeAndFineDetail;
        set => hydrologyTerrainMode = value ? HydrologyTerrainMode.ReducedRidgeAndFineDetail : HydrologyTerrainMode.Visible;
    }

    [Header("Advanced Geodesic Lakes")]
    [Tooltip("Fill significant terrain depressions with static lakes at their spill elevation. Small depressions remain virtual hydrological fills.")]
    public bool generateHydrologicalLakes;
    [Range(0f, .05f)] public float minimumLakeBasinAreaFraction = GeodesicLakeBasins.DefaultMinimumAreaFraction;
    [Range(0f, 1f)] public float minimumLakeDepth = GeodesicLakeBasins.DefaultMinimumDepth;

    [Header("Advanced Environment Timing")]
    [Tooltip("Fixed simulation timestep. Smaller steps provide finer biological resolution at higher CPU cost.")]
    public float geodesicBiologicalStepSeconds = ReplicatorSimulationPipeline.BenchmarkStepSeconds;
    [Tooltip("Fixed simulated-time interval used only by ApproximateEcologicalProfiles temperature updates.")]
    public float approximateThermalIntervalSeconds = 2f;
    [Tooltip("Fixed simulated-time interval used by Geodesic dissolved-ocean resource transport.")]
    public float geodesicResourceTransportIntervalSeconds = 5f;
    [Tooltip("Authoritative simulated seconds between Geodesic chemistry diagnostics. Zero or less disables them.")]
    public float chemistryTelemetryIntervalSimSeconds;

    [Header("Diagnostics")]
    [Min(0f), Tooltip("Simulated seconds between Geodesic population summaries. Zero disables logging.")]
    public float populationTelemetryIntervalSimSeconds = DefaultPopulationTelemetryIntervalSimSeconds;
    [Tooltip("Simulation inventory units represented by one atmospheric bar; not a physical Earth constant.")]
    public float atmosphereInventoryPerBar = 1000f;
    [Tooltip("Common v1 air-sea exchange half-life. Zero disables exchange; per-gas coefficients remain available on GeodesicAirSeaGasExchange.")]
    public float airSeaExchangeHalfLifeSeconds = DefaultAirSeaExchangeHalfLifeSeconds;
    [Tooltip("Simulated-time environmental warmup before normal Geodesic founders appear. Zero preserves immediate spawning.")]
    public float geodesicBiologySpawnDelaySeconds = 0f;
    public GeodesicFounderEmergenceMode geodesicFounderEmergenceMode = GeodesicFounderEmergenceMode.Batch;
    public float geodesicFounderMeanIntervalSeconds = GeodesicFounderEmergenceSchedule.DefaultMeanInterval;
    public bool geodesicFounderOngoingEmergence = false;
    public float geodesicFounderOngoingMeanIntervalSeconds = GeodesicFounderEmergenceSchedule.DefaultOngoingMeanInterval;

    internal static float NormalizeVentProductionMultiplier(float value) =>
        float.IsFinite(value) ? Mathf.Clamp(value, 0f, MaximumVentProductionMultiplier) : DefaultVentProductionMultiplier;

    public SimulationStartupConfig Clone()
    {
        var clone = (SimulationStartupConfig)MemberwiseClone();
        clone.biology = (biology ?? new SimulationStartupBiologyConfig()).Clone();
        return clone;
    }
}
