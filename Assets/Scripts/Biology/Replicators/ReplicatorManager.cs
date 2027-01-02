using UnityEngine;
using System.Collections.Generic;
using System;
using System.Globalization;
using UnityEngine.Serialization;
using Unity.Profiling;

public enum TemperatureDisplayUnit
{
    Kelvin,
    Celsius,
    Fahrenheit
}

public struct GeodesicFounderSpawnSchedule
{
    public bool IsPending { get; private set; }
    public double SpawnAtSimulationTime { get; private set; }
    public int RequestedFounderCount { get; private set; }

    public void Configure(double currentSimulationTime, float delaySeconds, int requestedFounderCount)
    {
        RequestedFounderCount = Mathf.Max(0, requestedFounderCount);
        IsPending = delaySeconds > 0f && RequestedFounderCount > 0;
        SpawnAtSimulationTime = currentSimulationTime + Mathf.Max(0f, delaySeconds);
    }

    public bool TryConsume(double currentSimulationTime, out int requestedFounderCount)
    {
        requestedFounderCount = 0;
        if (!IsPending || currentSimulationTime < SpawnAtSimulationTime) return false;
        IsPending = false;
        requestedFounderCount = RequestedFounderCount;
        RequestedFounderCount = 0;
        return true;
    }

    public void Clear()
    {
        IsPending = false;
        SpawnAtSimulationTime = 0d;
        RequestedFounderCount = 0;
    }
}

public partial class ReplicatorManager : MonoBehaviour
{
    private static readonly int MetabolismTypeCount = Enum.GetValues(typeof(MetabolismType)).Length;
    private static readonly int MutationGateBlockReasonCount = Enum.GetValues(typeof(MetabolismMutationGateBlockReason)).Length;
    private static readonly ProfilerMarker PredatorScentUpdateMarker = new ProfilerMarker("ReplicatorManager.UpdateScentFields");
    private static readonly ProfilerMarker PredatorScentSkipNoPredatorsMarker = new ProfilerMarker("ReplicatorManager.SkipScentFields.NoPredators");
    private static readonly ProfilerMarker PopulationStatePrepareForLocomotionMarker = new ProfilerMarker("ReplicatorManager.PopulationStatePrepareForLocomotion");
    private static readonly ProfilerMarker GeodesicDiagnosticsMarker = new ProfilerMarker("ReplicatorManager.GeodesicDiagnostics");
    private static readonly ProfilerMarker FounderLifecycleMarker = new ProfilerMarker("GeodesicBiology.FounderLifecycle");
    private static readonly ProfilerMarker HudMarker = new ProfilerMarker("ReplicatorManager.Hud");
    private static readonly ProfilerMarker GeodesicControlSyncMarker = new ProfilerMarker("ReplicatorManager.GeodesicControlSync");
    private static readonly ProfilerMarker SteeringThrottleSkipMarker = new ProfilerMarker("ReplicatorManager.SteeringThrottleSkip");

    private struct MetabolismMutationGateRequirements
    {
        public ResourceType[] RequiredResources;
        public bool RequiresLight;
        public bool RequiresLowO2;
        public bool RequiresOrganicCStoreFallback;
        public bool HasReactionDefinition;
        public string Notes;
    }

    [Serializable]
    private sealed class MetabolismMutationGateTelemetry
    {
        public int TotalAttempts;
        public int Allowed;
        public int Blocked;
        public int[] AttemptsByTarget;
        public int[] AllowedByTarget;
        public int[] BlockedByTarget;
        public int[] BlockedByReason;
        public int[] BlockedByTargetAndReason;
    }

    [Serializable]
    private sealed class ReplicationHabitatTelemetry
    {
        public int OceanAttempts;
        public int SurfaceAttempts;
        public int SurfaceRejected;
        public int BlockedByHabitat;
        public int RepresentativeParentCell = -1;
        public MetabolismType RepresentativeParentMetabolism;
    }

    [Header("Settings")]
    public Mesh replicatorMesh;
    public Material replicatorMaterial;
    public PlanetGenerator planetGenerator;
    [Tooltip("Required. If left empty, the manager will try to auto-find a PlanetResourceMap in the scene.")]
    public PlanetResourceMap planetResourceMap;

    [Header("Population")]
    public int initialSpawnCount = 100;
    [Min(0f)] public float geodesicBiologySpawnDelaySeconds;
    public GeodesicFounderEmergenceMode geodesicFounderEmergenceMode;
    [Min(.01f)] public float geodesicFounderMeanIntervalSeconds = GeodesicFounderEmergenceSchedule.DefaultMeanInterval;
    public bool geodesicFounderOngoingEmergence;
    [Min(.01f)] public float geodesicFounderOngoingMeanIntervalSeconds = GeodesicFounderEmergenceSchedule.DefaultOngoingMeanInterval;
    [HideInInspector] public GeodesicBiologyAvailability geodesicBiologyAvailability = GeodesicBiologyAvailability.Default;
    [HideInInspector] public int geodesicPhotosyntheticFounderCount;
    [HideInInspector] public int geodesicSaprotrophFounderCount;
    [HideInInspector] public int geodesicMethanogenFounderCount;
    [HideInInspector] public int geodesicMethanotrophFounderCount;
    [HideInInspector] public GeodesicPredationSettings geodesicPredation = GeodesicPredationSettings.Default;
    public int maxPopulation = 50000;
    [Tooltip("When disabled, the manager initializes references but waits for an external startup controller to spawn the initial population.")]
    public bool autoStartOnSceneLoad = true;

    public Color baseAgentColor = Color.cyan;

    [Header("Simulation")]
    public float moveSpeed = 4.0f;
    public float turnSpeed = 2.0f;
    public float spawnSpread = 0.0f;

    [Range(0f, 1f)]
    public float reproductionRate = 0.1f;

    public float minLifespan = 30f;
    public float maxLifespan = 60f;

    [Header("Metabolism")]
    public float metabolismTickSeconds = 0.5f;
    public float moveEnergyCostPerSecond = 0.05f;
    public float replicationEnergyCost = 0.5f;
    public float basalEnergyCostPerSecond = 0.01f;
    public float starvationAttributionSeconds = 5f;

    [Header("Carbon-limited Division")]
    public bool enableCarbonLimitedDivision = true;
    public float defaultBiomassTarget = 0.2f;
    [Range(1.2f, 3f)] public float divisionBiomassMultiple = 2.0f;
    public float divisionEnergyCost = 0.2f;
    [Range(0.3f, 0.7f)] public float divisionCarbonSplitToChild = 0.5f;
    public float biomassMutationChance = 0.02f;
    public float biomassMutationScale = 0.1f;

    [Header("Local O2 Allowing Mutation")]
    public float minGlobalO2 = 0.01f;
    public float minLocalO2 = 0.1f;
    public float minLocalOrganicC = 0.001f;

    [Header("Metabolism Mutation Habitat Gates")]
    [Tooltip("Minimum local H2S required before allowing sulfur chemosynthesis mutation attempts.")]
    public float mutationGateMinH2S = 0.0005f;
    [Tooltip("Minimum local CO2 required for reaction-backed metabolism mutation attempts that consume CO2.")]
    public float mutationGateMinCO2 = 0.001f;
    [Tooltip("Minimum local H2 required for reaction-backed metabolism mutation attempts that consume H2.")]
    public float mutationGateMinH2 = 0.001f;
    [Tooltip("Maximum local O2 allowed for anaerobic metabolism mutation attempts such as methanogenesis. This is only a mutation gate, not O2 toxicity.")]
    public float mutationGateMaxO2ForAnaerobes = 0.02f;

    [Header("Anaerobe O2 Inhibition")]
    [Tooltip("If enabled, local O2 inhibits selected anaerobic metabolism reactions instead of directly killing organisms.")]
    public bool anaerobeO2InhibitionEnabled = true;
    [Tooltip("Local layered O2 at or below this value leaves O2-sensitive reactions at full efficiency.")]
    public float anaerobeO2ComfortMax = 0.02f;
    [Tooltip("Local layered O2 at or above this value applies the configured minimum reaction efficiency.")]
    public float anaerobeO2StressMax = 0.12f;
    [Range(0f, 1f)] public float anaerobeO2MinEfficiencyMethanogenesis = 0f;
    [Range(0f, 1f)] public float anaerobeO2MinEfficiencyFermentation = 0.65f;
    [Range(0f, 1f)] public float anaerobeO2MinEfficiencyHydrogenotrophy = 0.25f;
    [Range(0f, 1f)] public float anaerobeO2MinEfficiencySulfurChemosynthesis = 0.6f;
    [Tooltip("Replication is suppressed only when O2-inhibited reaction efficiency falls below this value.")]
    [Range(0f, 1f)] public float anaerobeO2ReplicationMinEfficiency = 0.35f;
    [Tooltip("Optional extreme oxidative damage timer. Disabled by default so most O2 pressure acts through failed metabolism/starvation.")]
    public bool anaerobeO2DirectDamageEnabled = false;
    [Tooltip("Local layered O2 required before optional direct oxidative damage accumulates.")]
    public float anaerobeO2DirectDamageThreshold = 0.25f;
    [Tooltip("Accumulated direct oxidative damage seconds required for O2_Toxicity death when direct damage is enabled.")]
    public float anaerobeO2DirectDeathSeconds = 120f;
    [Tooltip("Speed cap multiplier applied at maximum anaerobe O2 reaction inhibition.")]
    [Range(0f, 1f)] public float anaerobeO2StressSpeedMultiplier = 0.75f;
    public bool anaerobeO2InhibitionAffectsHydrogenotrophy = true;
    public bool anaerobeO2InhibitionAffectsSulfurChemosynthesis = true;
    public bool anaerobeO2InhibitionAffectsFermentation = true;
    public bool anaerobeO2InhibitionAffectsMethanogenesis = true;
    [Tooltip("Minimum local O2 required for aerobic metabolism mutation attempts such as saprotrophy and methanotrophy.")]
    public float mutationGateMinO2ForAerobes = 0.01f;
    [Tooltip("Minimum local OrganicC required for organic-carbon mutation gates; fermentation can also pass via inherited stored OrganicC.")]
    public float mutationGateMinOrganicC = 0.001f;
    [Tooltip("Minimum local CH4 required before allowing methanotrophy mutation attempts.")]
    public float mutationGateMinCH4 = 0.001f;
    [Tooltip("Minimum local layer light required before allowing photosynthesis mutation attempts.")]
    public float mutationGateMinLight = 0.05f;

    [Header("Energy -> Speed")]
    public float energyForFullSpeed = 0.5f;
    public float minSpeedFactor = 0.15f;

    [Tooltip("CO2 consumed per metabolism tick for default chemosynthesis.")]
    public float chemosynthesisCo2NeedPerTick = 0.02f;
    [Tooltip("H2S consumed per metabolism tick for default chemosynthesis. Kept low because H2S is vent-localized.")]
    public float chemosynthesisH2sNeedPerTick = 0.001f;
    [Tooltip("Energy granted when one full chemosynthesis reaction tick is completed.")]
    public float chemosynthesisEnergyPerTick = 0.3f;
    [Tooltip("Fractional mutation chance on reproduction that flips metabolism type.")]
    [Range(0f, 1f)] public float metabolismMutationChance = 0.01f;
    public float hydrogenotrophyH2PerTick = 0.02f;
    public float hydrogenotrophyCO2PerTick = 0.01f;
    public float hydrogenotrophyEnergyPerTick = 8f;
    [Tooltip("Geodesic: scales the whole reaction (uptake, energy and carbon fixation); all withdrawn CO2 is stored. Legacy: fraction of consumed CO2 stored as organic carbon.")]
    [Range(0f, 1f)] public float hydrogenotrophyStoreFraction = 0.8f;
    public float fermentationOrganicCPerTick = 0.02f;
    public float fermentationEnergyPerTick = 0.04f;
    [Range(0f, 1f)] public float fermentationAssimilationFraction = 0.15f;
    public float methanogenesisH2PerTick = 0.02f;
    public float methanogenesisCO2PerTick = 0.01f;
    public float methanogenesisEnergyPerTick = 0.03f;
    [Range(0f, 1f)] public float methanogenesisAssimilationFraction = 0.15f;
    public float methanotrophyCH4PerTick = 0.01f;
    public float methanotrophyO2PerTick = 0.01f;
    public float methanotrophyEnergyPerTick = 0.04f;
    [Range(0f, 1f)] public float methanotrophyAssimilationFraction = 0.15f;

    [Header("Hydrogen Metabolism Mutation")]
    [Range(0f, 1f)] public float hydrogenToPhotosynthesisMutationChance = 0.003f;
    [Range(0f, 1f)] public float hydrogenToSaprotrophyMutationChance = 0.003f;
    [Range(0f, 1f)] public float hydrogenToSulfurMutationChance = 0.003f;

    [Header("Anaerobic Transition Mutation")]
    [Range(0f, 1f)] public float hydrogenToFermentationMutationChance = 0.02f;
    [Range(0f, 1f)] public float fermentationToMethanogenesisMutationChance = 0.002f;
    [Range(0f, 1f)] public float hydrogenToMethanotrophyMutationChance = 0.0015f;

    [Header("Locomotion Mutation")]
    [Range(0f, 1f)] public float locomotionMutationChance = 0.01f;
    [Range(0f, 1f)] public float locomotionUpgradeChance = 0.5f;
    [Range(0f, 1f)] public float locomotionAnchoredMutationChance = 0.05f;
    [Tooltip("If enabled, Anchored can mutate back into Amoeboid.")]
    public bool allowAnchoredToAmoeboidMutation = false;
    [Range(0f, 1f)] public float anchoredToAmoeboidMutationChance = 0.001f;

    [Header("Metabolism Unlock")]
    [Tooltip("If true, Photosynthesis can mutate back to chemosynthesis. Default false.")]
    public bool allowReverseMetabolismMutation = false;
    [Tooltip("Maximum CO2 consumed per metabolism tick at full insolation (1.0).")]
    public float photosynthesisCo2PerTickAtFullInsolation = 0.02f;
    [Tooltip("Energy gained per unit CO2 consumed by photosynthesis.")]
    public float photosynthesisEnergyPerCo2 = 2f;

    [Header("Aerobic Respiration (shared chemistry)")]
    public float aerobicO2PerC = 0.02f;       // O2 consumed per C respired
    public float aerobicEnergyPerC = 0.05f;   // energy gained per C respired

    [Header("Photosynth Storage/Respiration")]
    [Tooltip("Fraction of photosynth production stored as organic carbon.")]
    public float photosynthStoreFraction = 1.0f;
    public float maxOrganicCStore = 10.0f;
    public float nightRespirationCPerTick = 0.01f;
    public float nightRespirationEnergyPerC = 0.05f;
    public float nightRespirationO2PerC = 0.02f;

    [Header("Photosynth Dark Anoxic Fallback")]
    [Tooltip("Enable weak fermentation-like dark survival for photosynths when O2 is unavailable. This is maintenance only and should remain much weaker than aerobic dark respiration.")]
    public bool photosynthDarkAnoxicEnabled = true;
    [Tooltip("Stored organic C consumed per metabolism tick by dark anoxic fallback.")]
    public float photosynthDarkAnoxicOrganicCUseRate = 0.008f;
    [Tooltip("Energy yield multiplier relative to aerobic dark respiration from the same carbon.")]
    [Range(0f, 1f)] public float photosynthDarkAnoxicEnergyYieldMultiplier = 0.2f;
    [Tooltip("Upper bound on fraction of basal maintenance that anoxic dark fallback can cover per tick.")]
    [Range(0f, 1f)] public float photosynthDarkAnoxicMaxFractionOfBaseMaintenanceCovered = 0.65f;
    [Tooltip("Additional stress multiplier applied while using the dark anoxic fallback.")]
    [Range(1f, 3f)] public float photosynthDarkAnoxicStressMultiplier = 1.3f;
    [Tooltip("If false, photosynths in dark anoxic fallback are prevented from division.")]
    public bool photosynthDarkAnoxicCanReplicate = false;
    [Tooltip("Fraction of consumed stored carbon released as CO2 during dark anoxic fallback.")]
    [Range(0f, 1f)] public float photosynthDarkAnoxicCO2ReleaseFraction = 0.55f;
    [Tooltip("Small fraction of consumed stored carbon released as H2 byproduct.")]
    [Range(0f, 1f)] public float photosynthDarkAnoxicH2ReleaseFraction = 0.03f;
    [Tooltip("Tiny dissolved-organics leakage fraction coupled into ecosystem scent/organic leakage fields.")]
    [Range(0f, 0.2f)] public float photosynthDarkAnoxicOrganicLeakFraction = 0.01f;

    [Header("Chemosynth Carbon Storage / Respiration")]
    [Range(0f, 1f)] public float chemosynthStoreFraction = 1.0f; // fraction of chemo CO2 consumed that becomes organicCStore
    public float chemoRespirationCPerTick = 0.01f;               // max C from store per tick when starving

    [Header("Saprotrophy")]
    [Range(0f, 1f)] public float saprotrophyMutationChance = 0.005f;
    public float saproCPerTick = 0.02f;
    public float saproO2PerC = 0.02f;
    public float saproEnergyPerC = 0.06f;
    [Range(0f, 1f)] public float saproAssimilationFraction = 0.2f; // fraction of env OrganicC intake stored as organicCStore (rest respired)
    public float saproRespireStoreCPerTick = 0.01f;                // if no env food, respire own store

    [Header("Predation")]
    public bool enablePredators = true;
    [Range(0f, 1f)] public float predatorMutationChance = 0.002f;
    public bool predatorRequiresMotility = true;
    public float predatorAttackRange = 0.25f;
    public float predatorAttackCooldownSeconds = 1.0f;
    public float predatorBiteOrganicC = 0.05f;
    public float predatorBiteEnergy = 0.05f;
    public float predatorKillEnergyThreshold = 0.01f;
    [Range(0f, 1f)] public float predatorAssimilationFraction = 0.6f;
    [Range(0, 2)]
    [Tooltip("Optional small vertical predation reach in ocean layers. 0 = same-layer only (default).")]
    public int predatorAdjacentLayerSearchDepth = 0;
    public float predatorEnergyPerC = 1.0f;
    public float predatorBasalCostMultiplier = 1.5f;
    public float predatorMoveSpeedMultiplier = 1.1f;
    public float predatorSpawnColorStrength = 1f;

    [Header("Fear / Avoid Predators")]
    public bool enableFear = true;
    public float fearRadius = 0.6f;
    public float fearStrength = 1.0f;
    public float fearMinDot = 0.0f;
    public bool fearRequiresMotility = true;

    [Header("Temperature Preferences")]
    [FormerlySerializedAs("chemoTempRange")]
    public Vector2 sulfurChemoTempRange = new Vector2(333.15f, 393.15f); // 60-120 °C
    public Vector2 hydrogenTempRange = new Vector2(293.15f, 343.15f); // 20-70 °C
    public Vector2 photoTempRange = new Vector2(283.15f, 313.15f); // 10-40 °C
    public Vector2 saproTempRange = new Vector2(278.15f, 308.15f); // 5-35 °C
    public Vector2 predatorTempRange = new Vector2(283.15f, 323.15f); // 10-50 °C
    public Vector2 fermentationTempRange = new Vector2(285.15f, 330.15f);
    public Vector2 methanogenesisTempRange = new Vector2(305.15f, 355.15f);
    public Vector2 methanotrophyTempRange = new Vector2(280.15f, 320.15f);
    public float defaultLethalMargin = 20f; // Inherited Kelvin scale for thermal tolerance shoulders.
    [Range(0f, 1f)] public float temperatureDormancyFloor = 0.02f;
    [Range(0f, 1f)] public float temperatureReplicationMinEfficiency = 0.15f;
    public bool temperatureDirectDamageEnabled = true;
    public float extremeColdDeathTempKelvin = 233.15f; // -40 °C
    public float extremeHeatDeathTempKelvin = 423.15f; // 150 °C
    public float heatDamageStartTempKelvin = 373.15f; // 100 °C debug/stress marker
    public float coldDamageStartTempKelvin = 253.15f; // -20 °C debug/dormancy marker
    [Range(0f, 1f)] public float tempMutationChance = 0.02f;
    public float tempMutationScale = 2f; // Kelvin mutation scale

    [Header("Geodesic Temperature Stress")]
    [Min(0f), Tooltip("Extra basal maintenance at zero temperature performance. 1 matches legacy's maximum doubling; 0 retains flat maintenance.")]
    public float geodesicTemperatureStressMaintenanceMultiplier = 1f;
    [Min(0f), Tooltip("Accumulated equivalent seconds at extreme cold before death. Milder exposure outside inherited tolerance accumulates more slowly; 0 disables cold exposure death.")]
    public float geodesicColdExposureDeathSeconds = 120f;
    [Min(0f), Tooltip("Accumulated equivalent seconds at extreme heat before death; 0 disables heat exposure death. Uses temperatureDirectDamageEnabled.")]
    public float geodesicHeatExposureDeathSeconds = 60f;
    [Min(0f), Tooltip("Exposure seconds recovered per simulation second after returning inside the individual's thermal tolerance.")]
    public float geodesicTemperatureExposureRecoveryPerSecond = 1f;

    [Header("Temperature Display")]
    public TemperatureDisplayUnit temperatureDisplayUnit = TemperatureDisplayUnit.Celsius;
    public TemperatureDisplayUnit CurrentTemperatureDisplayUnit => temperatureDisplayUnit;
    public event Action<TemperatureDisplayUnit> TemperatureDisplayUnitChanged;

    [Header("Steering Habitat Score")]
    [Tooltip("Dominant weight for temperature fitness when computing per-cell habitat score.")]
    public float steerTempWeight = 5f;
    [Tooltip("Secondary weight for food fitness when computing per-cell habitat score.")]
    public float steerFoodWeight = 1f;
    [Tooltip("Food normalization scale for CO2. Values >= this count as fully available.")]
    public float steerGoodCO2 = 0.02f;
    [Tooltip("Food normalization scale for H2S. Values >= this count as fully available.")]
    public float steerGoodH2S = 0.001f;
    [Tooltip("Food normalization scale for H2. Values >= this count as fully available.")]
    public float steerGoodH2 = 0.4f;
    [Tooltip("Food normalization scale for O2. Values >= this count as fully available.")]
    public float steerGoodO2 = 0.02f;
    [Tooltip("Food normalization scale for OrganicC. Values >= this count as fully available.")]
    public float steerGoodOrganicC = 0.02f;

    [Header("Run and Tumble")]
    public float amoeboidSenseInterval = 0.5f;
    public float flagellumSenseInterval = 0.2f;
    public float amoeboidSenseIntervalJitter = 0.15f;
    public float flagellumSenseIntervalJitter = 0.05f;
    public float baseTumbleProbability = 0.2f;
    public float tumbleIncreaseOnWorsening = 0.25f;
    public float tumbleDecreaseOnImproving = 0.1f;
    public float minTumbleProbability = 0.02f;
    public float maxTumbleProbability = 0.9f;
    public float amoeboidTurnAngleMax = 60f;
    public float flagellumTurnAngleMax = 180f;
    public float amoeboidTurnRate = 0.5f;
    public float amoeboidMoveSpeedMultiplier = 0.7f;
    public float flagellumTurnRate = 1.5f;
    public float flagellumMoveSpeedMultiplier = 1.2f;
    public float flagellumDriftSuppression = 0.5f;
    public float amoeboidRunNoiseStrength = 0.08f;
    [Tooltip("Use metabolism/resource/temperature/O2-efficiency suitability for temporal run-and-tumble comparisons without scanning neighboring cells.")]
    public bool activeMovementMetabolismSuitabilityEnabled = true;
    [Range(0f, 1f)] public float movementSuitabilityMemoryBlend = 0.35f;
    [Tooltip("Geodesic: fractional improvement in experienced reaction readiness (0.05 = 5%). Legacy: absolute suitability delta.")]
    public float movementSuitabilityImprovementThreshold = 0.05f;
    [Tooltip("Geodesic: fractional deterioration in experienced reaction readiness (0.05 = 5%). Legacy: absolute suitability delta.")]
    public float movementSuitabilityWorseningThreshold = 0.05f;
    [Range(0f, 1f)] public float movementTumbleChanceWhenWorse = 0.65f;
    [Range(0f, 1f)] public float movementTumbleChanceWhenBetter = 0.05f;
    [Range(0f, 1f)] public float movementTumbleChanceNeutral = 0.2f;

    [Header("Geodesic Active Locomotion")]
    [Tooltip("Disables environmental feedback on horizontal tumbles and vertical persistence when off. Active swimming, neutral exploration, costs and evolution remain enabled.")]
    public bool enableGeodesicChemotacticSteering = true;
    [HideInInspector] public bool enableGeodesicChemotaxisABDiagnostics; // Historical startup/save field.
    public GeodesicLocomotionSettings geodesicLocomotion = GeodesicLocomotionSettings.Default;

    [Header("Console Diagnostics (Opt-in)")]
    [SerializeField, Tooltip("Prints geodesic biology, thermal, metabolic and founder reports. Population summaries are limited to once per five real seconds.")]
    private bool logGeodesicBiologyReports;
    [SerializeField, Tooltip("Prints the general metabolism and death summary every three real seconds.")]
    private bool logMetabolismReports;

    [Header("Scent-Based Predation")]
    public bool useScentPredation = true;
    public float dissolvedOrganicLeakEmitPerSecond = 1.0f;
    public float toxicProteolyticWasteEmitPerSecond = 1.5f;
    public float scentEmitInterval = 0.2f;
    public float toxicProteolyticWasteSteerWeight = 2.0f;
    public float dissolvedOrganicLeakSteerWeight = 2.0f;
    public float scentScoreSaturation = 2.0f;

    [Header("Spawn Resource Bias")]
    public bool biasSpawnsToChemosynthesisResources = true;
    [Range(1, 256)] public int spawnResourceProbeAttempts = 128;
    [Tooltip("How strongly spontaneous/initial spawn chance scales with local H2.")]
    public float h2SpawnBiasWeight = 2.5f;
    [Tooltip("How strongly spontaneous/initial spawn chance scales with local CO2.")]
    public float co2SpawnBiasWeight = 0.5f;
    public float chemoSpawnOptimalTemp = 353.15f; // 80 °C
    public float chemoSpawnTempTolerance = 20f; // Kelvin
    [Header("Spawn Viability Gates")]
    [Range(0f, 1f)]
    [Tooltip("Minimum final hydrogenotrophy spawn score required for spontaneous spawning.")]
    public float minHydrogenSpawnScore = 0.12f;
    [Range(0f, 1f)]
    [Tooltip("Minimum normalized local H2 required for spontaneous hydrogenotroph spawning.")]
    public float minHydrogenSpawnH2 = 0.08f;
    [Range(1, 16)]
    [Tooltip("How many times to retry candidate selection before giving up on this spawn tick.")]
    public int spontaneousSpawnCandidateRetries = 10;
    [Range(1, 2048)]
    [Tooltip("How many simulation steps between coarse hydrogenotroph spawn candidate cache rebuilds.")]
    public int spontaneousSpawnCandidateCacheRefreshSteps = 30;
    [Range(1, 64)]
    [Tooltip("How many cached coarse candidates to score in detail per spawn direction pick.")]
    public int spontaneousSpawnDetailedSampleCount = 8;


    [Header("Spontaneous Spawning")]
    [Tooltip("Keeps attempting random world spawns even when all replicators die out.")]
    public bool enableSpontaneousSpawning = true;
    [Range(0.05f, 10f)]
    [Tooltip("Seconds between random spawn attempts.")]
    public float spawnAttemptInterval = 1.0f;
    [Range(0f, 1f)]
    [Tooltip("Base chance for each random spawn attempt.")]
    public float spontaneousSpawnChance = 0.02f;
    [Range(0f, 60f)]
    [Tooltip("Guarantees at least one spontaneous spawn before this many seconds elapse.")]
    public float guaranteedFirstSpawnWithinSeconds = 10f;
    [Range(0f, 1f)]
    [Tooltip("0 = land-only bias, 0.5 = balanced, 1 = sea-only bias (when ocean is enabled).")]
    public float seaSpawnPreference = 1.0f;
    [Min(0)]
    [Tooltip("Disables spontaneous hydrogenotroph spawning while hydrogenotroph population is at or above this value.")]
    public int disableSpontaneousSpawningAtPopulation = 1000;
    [Min(0)]
    [Tooltip("Re-enables spontaneous hydrogenotroph spawning when hydrogenotroph population falls to or below this value.")]
    public int reenableSpontaneousSpawningAtPopulation = 200;

    [Header("Default Traits")]
    [Tooltip("If enabled, newly created replicators can only be spawned in sea locations.")]
    public bool defaultSpawnOnlyInSea = false;
    [Tooltip("If enabled, replicators only reproduce while currently in the sea.")]
    public bool defaultReplicateOnlyInSea = false;
    [Tooltip("If enabled, replicators stay in the sea and do not move onto land.")]
    public bool defaultMoveOnlyInSea = false;
    [Range(0.01f, 1f)]
    [Tooltip("Movement speed multiplier used by replicators while on land/surface.")]
    public float defaultSurfaceMoveSpeedMultiplier = 0.4f;

    [Header("Debug")]
    public bool colorByEnergy = false;
    [Tooltip("If enabled, includes vent plume diagnostics in periodic metabolism logs.")]
    public bool debugVentPlumeDiagnostics = false;
    [Range(0.05f, 4f)] public float energyVisualMultiplier = 1f;
    [Header("HUD")]
    [Tooltip("Draw a small runtime overlay with population and atmosphere stats.")]
    public bool showSimulationHud = true;
    [Header("Runtime Simulation Timing")]
    [SerializeField] private int runtimeSimulationStepsPerFrame = 1;
    [Header("Locomotion Debug")]
    public bool enableRunAndTumbleDebug = false;
    public float runAndTumbleDebugWindowSeconds = 2f;
    [Tooltip("Logs a warning when anchored replicators drift beyond the configured epsilon within the sample window.")]
    public bool debugSessileMovement = false;
    [Range(0.5f, 30f)] public float debugSessileMovementWindowSeconds = 3f;
    [Range(0.00001f, 0.1f)] public float debugSessileMovementEpsilon = 0.001f;
    [Header("Geodesic Movement Diagnostics")]
    [SerializeField] private ReplicatorMovementDiagnostics movementDiagnostics = new ReplicatorMovementDiagnostics();
    [Header("Geodesic Growth and Accounting Diagnostics")]
    [SerializeField] private GeodesicBiologyDiagnostics biologyDiagnostics = new GeodesicBiologyDiagnostics(false);

    [Header("Geodesic Visual Growth and Division")]
    public ReplicatorVisualGrowthSettings visualGrowthSettings = ReplicatorVisualGrowthSettings.Default;
    [SerializeField, Tooltip("Diameter multipliers relative to mature Size, from the latest rendered population.")]
    private float minimumVisualDiameter, averageVisualDiameter, maximumVisualDiameter;
    [SerializeField] private int currentlyDividing;
    [SerializeField] private long invalidVisualStateCorrections;
    [SerializeField] private long replacedDivisionTransitions, constrainedDaughterSeparations, failedDaughterSeparations;
    [SerializeField] private bool divisionParentFound, divisionDaughterFound;
    [SerializeField] private GeodesicGrowthSnapshot divisionParentVisual, divisionDaughterVisual;

    public int RuntimeSimulationStepsPerFrame => runtimeSimulationStepsPerFrame;
    public int ConfiguredSimulationStepsPerFrame => runtimeSimulationStepsPerFrame;
    public int SimulationStepsPerFrame => simulationPipeline != null ? simulationPipeline.SimulationStepsPerFrame : runtimeSimulationStepsPerFrame;
    public float SimulationSpeedMultiplier => simulationPipeline != null ? simulationPipeline.SimulationSpeedMultiplier : runtimeSimulationStepsPerFrame;
    public float SimulationDeltaTime => simulationPipeline != null ? simulationPipeline.SimulationDeltaTime : 0f;
    public float FrameSimulationDeltaTime => simulationPipeline != null ? simulationPipeline.FrameSimulationDeltaTime : 0f;
    public bool ShouldAdvanceSimulation => simulationPipeline != null && simulationPipeline.ShouldAdvanceSimulation;
    public bool PauseDetected => simulationPipeline != null && simulationPipeline.PauseDetected;
    public int TotalPopulation => agents.Count;
    public int PredatorCount => predatorAgentCount;
    internal MetabolismPopulationCounts MetabolismCounts => metabolismCounts;
    internal float PopulationTelemetryIntervalSimSeconds { get; set; } =
        SimulationStartupConfig.DefaultPopulationTelemetryIntervalSimSeconds;
    internal void SetPerformanceAnalyzer(SimulationPerformanceAnalyzer analyzer)
    {
        performanceAnalyzer = analyzer;
        hudPresenter.PerformanceAnalyzer = analyzer;
    }
    public double SimulationTimeSeconds => simulationPipeline != null ? simulationPipeline.SimulationTimeSeconds : simulationTimeSeconds;
    internal double SolarPresentationTimeSeconds => simulationPipeline != null
        ? simulationPipeline.SolarPresentationTimeSeconds : simulationTimeSeconds;
    public bool IsInitializedForSimulation => isInitialized;


    public int SimulationStepCount => simulationStepCount;

    public SimulationClockSnapshot CaptureClockSnapshot()
    {
        return new SimulationClockSnapshot
        {
            simulationTimeSeconds = SimulationTimeSeconds,
            simulationStepCount = simulationStepCount,
            simulationStepsPerFrame = SimulationStepsPerFrame,
            simulationSpeedMultiplier = SimulationSpeedMultiplier,
            frameDeltaTime = 0f, // TODO: prefer ReplicatorSimulationPipeline.CaptureClockSnapshot when the pipeline is available.
            simulationDeltaTime = SimulationDeltaTime,
            frameSimulationDeltaTime = FrameSimulationDeltaTime,
            shouldAdvanceSimulation = ShouldAdvanceSimulation,
            pauseDetected = PauseDetected
        };
    }

    public ReplicatorPopulationSnapshot CapturePopulationSnapshot()
    {
        populationState.EnsureMatchesAgentCount(agents);
        ReplicatorPopulationSnapshot snapshot = new ReplicatorPopulationSnapshot
        {
            count = populationState.Count,
            replicators = new List<ReplicatorSnapshot>(populationState.Count)
        };

        for (int i = 0; i < populationState.Count; i++)
        {
            Replicator companion = i < agents.Count ? agents[i] : null;
            Replicator.Traits traits = companion != null ? companion.traits : new Replicator.Traits(false, false, false, 1f);

            snapshot.replicators.Add(new ReplicatorSnapshot
            {
                position = new SerializableVector3(populationState.Position[i]),
                rotation = new SerializableQuaternion(populationState.Rotation[i]),
                currentDirection = new SerializableVector3(populationState.CurrentDirection[i]),
                moveDirection = new SerializableVector3(populationState.MoveDirection[i]),
                desiredMoveDirection = new SerializableVector3(populationState.DesiredMoveDirection[i]),
                velocity = new SerializableVector3(populationState.Velocity[i]),
                energy = populationState.Energy[i],
                age = populationState.Age[i],
                organicCStore = populationState.OrganicCStore[i],
                speedFactor = populationState.SpeedFactor[i],
                attackCooldown = populationState.AttackCooldown[i],
                fearCooldown = populationState.FearCooldown[i],
                metabolism = populationState.Metabolism[i].ToString(),
                locomotion = populationState.Locomotion[i].ToString(),
                optimalTempMin = populationState.OptimalTempMin[i],
                optimalTempMax = populationState.OptimalTempMax[i],
                lethalTempMargin = populationState.LethalTempMargin[i],
                coldTemperatureExposureSeconds = populationState.ColdTemperatureExposureSeconds[i],
                heatTemperatureExposureSeconds = populationState.HeatTemperatureExposureSeconds[i],
                starveCo2Seconds = populationState.StarveCo2Seconds[i],
                starveH2sSeconds = populationState.StarveH2sSeconds[i],
                starveH2Seconds = populationState.StarveH2Seconds[i],
                starveLightSeconds = populationState.StarveLightSeconds[i],
                starveOrganicCFoodSeconds = populationState.StarveOrganicCFoodSeconds[i],
                starveO2Seconds = populationState.StarveO2Seconds[i],
                starveCh4Seconds = populationState.StarveCh4Seconds[i],
                starveStoredCSeconds = populationState.StarveStoredCSeconds[i],
                o2ToxicSeconds = populationState.O2ToxicSeconds[i],
                o2ComfortMax = populationState.O2ComfortMax[i],
                o2StressMax = populationState.O2StressMax[i],
                canReplicate = populationState.CanReplicate[i],
                lastHabitatValue = populationState.LastHabitatValue[i],
                tumbleProbability = populationState.TumbleProbability[i],
                nextSenseTime = populationState.NextSenseTime[i],
                movementSeed = populationState.MovementSeed[i],
                size = populationState.Size[i],
                visualGrowth = populationState.VisualGrowth[i],
                geodesicMovement = new GeodesicMovementSnapshot
                {
                    directionLocal = populationState.PassiveDriftDirection[i],
                    tangentLocal = populationState.PassiveDriftTangent[i],
                    radius = populationState.PassiveVisualRadius[i],
                    active = populationState.ActiveMovement[i]
                },
                hasGeodesicHabitat = populationState.GeodesicCellIndex[i] >= 0,
                geodesicCellIndex = populationState.GeodesicCellIndex[i],
                color = new SerializableColor(populationState.Color[i]),
                currentOceanLayerIndex = populationState.CurrentOceanLayerIndex[i],
                preferredOceanLayerIndex = populationState.PreferredOceanLayerIndex[i],
                // Companion-only fields are captured from Replicator until they are mirrored into ReplicatorPopulationState.
                maxLifespan = companion != null ? companion.maxLifespan : 0f,
                traits = new ReplicatorTraitsSnapshot
                {
                    spawnOnlyInSea = traits.spawnOnlyInSea,
                    replicateOnlyInSea = traits.replicateOnlyInSea,
                    moveOnlyInSea = traits.moveOnlyInSea,
                    surfaceMoveSpeedMultiplier = traits.surfaceMoveSpeedMultiplier
                },
                biomassTarget = populationState.BiomassTarget[i],
                locomotionSkill = companion != null ? companion.locomotionSkill : 0f
            });
        }

        return snapshot;
    }

    public void ApplyClockSnapshot(SimulationClockSnapshot snapshot)
    {
        if (snapshot == null)
        {
            return;
        }

        simulationTimeSeconds = System.Math.Max(0d, snapshot.simulationTimeSeconds);
        simulationStepCount = Mathf.Max(0, snapshot.simulationStepCount);
        runtimeSimulationStepsPerFrame = Mathf.Max(0, snapshot.simulationStepsPerFrame);
        metabolismTickTimer = 0f;
        currentStepDeltaTime = 0f;
        if (simulationPipeline != null && simulationPipeline.SimulationTimeSeconds != simulationTimeSeconds)
        {
            simulationPipeline.SetSimulationStepsPerFrame(runtimeSimulationStepsPerFrame);
        }
    }

    public bool ApplyPopulationSnapshot(ReplicatorPopulationSnapshot snapshot)
    {
        if (snapshot == null || snapshot.replicators == null || snapshot.count != snapshot.replicators.Count)
        {
            Debug.LogError("Cannot apply population snapshot: missing snapshot data or count mismatch.", this);
            return false;
        }

        List<Replicator> loadedAgents = new List<Replicator>(snapshot.replicators.Count);
        for (int i = 0; i < snapshot.replicators.Count; i++)
        {
            Replicator loaded = Replicator.CreateFromSnapshot(snapshot.replicators[i]);
            if (loaded == null)
            {
                Debug.LogError($"Cannot apply population snapshot: replicator {i} could not be rebuilt.", this);
                return false;
            }

            if (loaded.metabolism == MetabolismType.Methanogenesis || loaded.metabolism == MetabolismType.Methanotrophy)
                loaded.color = CalculateAgentColor(loaded.age, loaded.maxLifespan - loaded.age, loaded.energy, loaded.metabolism);

            loadedAgents.Add(loaded);
        }

        if (simulationPipeline != null && simulationPipeline.OwnsGeodesicEnvironment &&
            planetGenerator != null && planetGenerator.CurrentGridType == PlanetGridType.LegacyCubeSphere)
        {
            // The supported legacy save route has regenerated the planet already.
            simulationPipeline.ReleaseGeodesicEnvironment();
            geodesicBiology?.Clear();
            geodesicBiology = null;
            geodesicFounderSpawnSchedule.Clear();
        }

        agents.Clear();
        populationState.Reset();
        movementDiagnostics.Reset();
        ResetVisualGrowthReadouts();

        for (int i = 0; i < loadedAgents.Count; i++)
        {
            agents.Add(loadedAgents[i]);
            populationState.AddAgentFromReplicatorData(loadedAgents[i]);
        }

        RebuildTransientPopulationCachesAfterLoad();
        return true;
    }

    private void RebuildTransientPopulationCachesAfterLoad()
    {
        preyAgentsBySpatialBin.Clear();
        spontaneousHydrogenSpawnCandidateCells.Clear();
        spontaneousSpawnCandidateCacheLastRefreshStep = -1;
        predatorPresenceCacheStep = -1;
        activeSteeringPresenceCacheStep = -1;
        steeringRecomputeCounter = 0;
        nextScentUpdateTime = 0f;
        ResetScentDebugState();
        UpdateMetabolismCounts();
        // TODO: add explicit render-buffer invalidation if ReplicatorRenderSystem starts retaining GPU-side per-agent caches.
        if (enableRendering)
        {
            RenderAgents();
        }
    }

    public void SetSimulationTiming(int stepsPerFrame)
    {
        runtimeSimulationStepsPerFrame = Mathf.Max(0, stepsPerFrame);
        if (simulationPipeline != null)
        {
            simulationPipeline.SetSimulationStepsPerFrame(runtimeSimulationStepsPerFrame);
        }
    }

    private List<Replicator> agents = new List<Replicator>();

    [SerializeField] private int chemosynthAgentCount;
    [SerializeField] private int hydrogenotrophAgentCount;
    [SerializeField] private int photosynthAgentCount;
    [SerializeField] private int saprotrophAgentCount;
    [SerializeField] private int predatorAgentCount;
    [SerializeField] private int fermenterAgentCount;
    [SerializeField] private int methanogenAgentCount;
    [SerializeField] private int methanotrophAgentCount;
    private MetabolismPopulationCounts metabolismCounts;
    [SerializeField] private float averageOrganicCStore;
    [SerializeField] private int divisionEligibleAgentCount;
    [Header("Metabolism Mutation Gate Telemetry")]
    [SerializeField] private MetabolismMutationGateTelemetry metabolismMutationGateTelemetry = new MetabolismMutationGateTelemetry();
    [SerializeField] private ReplicationHabitatTelemetry replicationHabitatTelemetry = new ReplicationHabitatTelemetry();
    [SerializeField] private MetabolismType topBlockedMutationGateTarget;
    [SerializeField] private int topBlockedMutationGateTargetCount;
    [SerializeField] private MetabolismMutationGateBlockReason topMutationGateBlockReason;
    [SerializeField] private int topMutationGateBlockReasonCount;
    [SerializeField] private MetabolismType topBlockedMutationGatePairTarget;
    [SerializeField] private MetabolismMutationGateBlockReason topBlockedMutationGatePairReason;
    [SerializeField] private int topBlockedMutationGatePairCount;
    private readonly ReplicatorHudPresenter hudPresenter = new ReplicatorHudPresenter();
    private readonly ReplicatorDebugTelemetry debugTelemetry = new ReplicatorDebugTelemetry();
    private GeodesicFounderSpawnSchedule geodesicFounderSpawnSchedule;
    private bool isInitialized;
    private GeodesicBiologyRuntime geodesicBiology;
    private GeodesicSchedulingMode geodesicSchedulingMode = GeodesicSchedulingMode.FixedDemand;
    internal GeodesicSchedulingMode GeodesicScheduling => geodesicSchedulingMode;
    internal bool UsesFixedGeodesicClock => geodesicSchedulingMode == GeodesicSchedulingMode.FixedDemand
        && planetGenerator != null && planetGenerator.CurrentGridType == PlanetGridType.GeodesicIcosphere;

    internal void SelectGeodesicScheduling(GeodesicSchedulingMode mode)
    {
        if (isInitialized && mode != geodesicSchedulingMode)
            throw new InvalidOperationException("Select geodesic scheduling before initializing the world.");
        geodesicSchedulingMode = mode;
    }
    private SimulationPerformanceAnalyzer performanceAnalyzer;
    private Func<float, float, float, MetabolismType, Color> geodesicColorResolver;
    private Action<MetabolismType, DeathCause> geodesicDeathRecorder;
    private readonly ReplicatorSpawnSystem spawnSystem = new ReplicatorSpawnSystem();
    private readonly ReplicatorLifecycleSystem lifecycleSystem = new ReplicatorLifecycleSystem();
    private readonly ReplicatorMetabolismSystem metabolismSystem = new ReplicatorMetabolismSystem();
    // Authoritative hot-path state. Companion Replicator objects are kept for compatibility/debug/render bridging.
    private readonly ReplicatorPopulationState populationState = new ReplicatorPopulationState();
    private readonly ReplicatorPredationSystem predationSystem = new ReplicatorPredationSystem();
    private readonly ReplicatorSteeringSystem steeringSystem = new ReplicatorSteeringSystem();
    private readonly ReplicatorMovementSystem movementSystem = new ReplicatorMovementSystem();
    private readonly ReplicatorRenderSystem renderSystem = new ReplicatorRenderSystem();
    private float metabolismTickTimer;
    private float debugChemoTempSum;
    private float debugHydrogenTempSum;
    private float debugPhotoTempSum;
    private float debugSaproTempSum;
    private int debugChemoTempCount;
    private int debugHydrogenTempCount;
    private int debugPhotoTempCount;
    private int debugSaproTempCount;
    private int debugChemoStressedCount;
    private int debugHydrogenStressedCount;
    private int debugPhotoStressedCount;
    private int debugSaproStressedCount;
    [SerializeField] private int debugPhotosynthLightModeCount;
    [SerializeField] private int debugPhotosynthDarkAerobicModeCount;
    [SerializeField] private int debugPhotosynthDarkAnoxicFallbackModeCount;
    [SerializeField] private float debugPhotosynthDarkAnoxicOrganicCConsumedPerTick;
    [SerializeField] private float debugPhotosynthDarkAnoxicEnergyGeneratedPerTick;
    [SerializeField] private float debugPhotosynthDarkAnoxicCO2ReleasedPerTick;
    [SerializeField] private float debugPhotosynthDarkAnoxicH2ReleasedPerTick;
    [SerializeField] private int debugAnaerobeO2InhibitedCount;
    [SerializeField] private int debugAnaerobeO2DirectDamageCount;
    [SerializeField] private int debugAnaerobeO2KilledCount;
    [SerializeField] private float debugAnaerobeO2AverageInhibition;
    [SerializeField] private float debugAnaerobeO2StressedAverageLocalO2;
    [SerializeField] private float debugAverageTemperatureEfficiency;
    [SerializeField] private int debugTemperatureLimitedCount;
    [SerializeField] private int debugTemperatureHeatDamageCount;
    [SerializeField] private int debugTemperatureColdDormantCount;
    private float nextChemoSpawnDebugLogTime;
    private int[] chemoDeathCauseCounts;
    private int[] hydrogenDeathCauseCounts;
    private int[] photoDeathCauseCounts;
    private int[] saproDeathCauseCounts;
    private int[] fermentDeathCauseCounts;
    private int[] methanogenDeathCauseCounts;
    private int[] methanotrophDeathCauseCounts;
    private int[] predatorDeathCauseCounts;
    private int predationKillsWindow;
    private float avgToxicProteolyticWasteDebug;
    private float avgDissolvedOrganicLeakDebug;
    private float nextScentUpdateTime;
    private double simulationTimeSeconds;
    private float currentStepDeltaTime;
    private ReplicatorSteeringSystem.DebugState steeringDebugState;
    // Validity window: rebuilt from authoritative population state for the current simulation step
    // and consumed by predation in the same step. Treat as ephemeral (do not persist across steps/removals).
    private readonly Dictionary<long, List<int>> preyAgentsBySpatialBin = new Dictionary<long, List<int>>(2048);
    private readonly List<int> spontaneousHydrogenSpawnCandidateCells = new List<int>(1024);
    private int spontaneousSpawnCandidateCacheLastRefreshStep = -1;
    private int simulationStepCount;
    private int steeringRecomputeCounter;
    private int predatorPresenceCacheStep = -1;
    private bool predatorPresenceCached;
    private int activeSteeringPresenceCacheStep = -1;
    private bool activeSteeringPresenceCached;
    [SerializeField] private int debugCurrentSteeringRecomputeInterval = 1;
    [SerializeField] private bool debugPredatorsForceFullRateSteering;
    [SerializeField] private bool debugActiveSteeringForceFullRate;
    [SerializeField] private bool debugScentPredationActiveForSteering;
    private static bool hasConfiguredTelemetryLogStackTraces;




    [Header("Pipeline")]
    [SerializeField] private ReplicatorSimulationPipeline simulationPipeline;
    [Header("Debug/Testing")]
    public bool enableRendering = true;


    void Awake()
    {
        ConfigureRoutineLogStackTraces();

        simulationPipeline = GetComponent<ReplicatorSimulationPipeline>();
        if (simulationPipeline == null)
        {
            simulationPipeline = gameObject.AddComponent<ReplicatorSimulationPipeline>();
        }

        if (simulationPipeline != null)
        {
            simulationPipeline.SetSimulationStepsPerFrame(runtimeSimulationStepsPerFrame);
            simulationPipeline.enabled = false;
        }

        if (GetComponent<SimulationSaveLoadService>() == null)
        {
            gameObject.AddComponent<SimulationSaveLoadService>();
        }
    }

    private static void ConfigureRoutineLogStackTraces()
    {
        if (hasConfiguredTelemetryLogStackTraces)
        {
            return;
        }

        Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
        hasConfiguredTelemetryLogStackTraces = true;
    }

    void ResolvePlanetResourceMapReference()
    {
        if (planetGenerator == null)
        {
            planetGenerator = GetComponentInParent<PlanetGenerator>();
        }

        if (planetGenerator == null)
        {
            planetGenerator = FindFirstObjectByType<PlanetGenerator>();
        }

        if (planetResourceMap != null)
        {
            return;
        }

        planetResourceMap = GetComponent<PlanetResourceMap>();

        if (planetResourceMap == null && planetGenerator != null)
        {
            planetResourceMap = planetGenerator.GetComponent<PlanetResourceMap>();

            if (planetResourceMap == null)
            {
                planetResourceMap = planetGenerator.gameObject.AddComponent<PlanetResourceMap>();
                Debug.Log("ReplicatorManager auto-added PlanetResourceMap to the PlanetGenerator object.", planetGenerator);
            }
        }

        if (planetResourceMap == null)
        {
            planetResourceMap = FindFirstObjectByType<PlanetResourceMap>();
        }
    }

    void Start()
    {
        if (autoStartOnSceneLoad)
        {
            InitializeForSimulation(true);
            return;
        }

        // Deferred startup owns world-specific biology initialization. Resolve reusable
        // component references here without making the not-yet-selected world biological.
        ResolvePlanetResourceMapReference();
    }

    public bool InitializeForSimulation(bool spawnInitialPopulation) =>
        InitializeForSimulation(spawnInitialPopulation, GeodesicBiologyRuntime.DefaultLifecycleThermalSampling,
            GeodesicBiologyRuntime.DefaultLifecycleThermalExecution, PassiveMovementOptions.Default);

    internal bool InitializeForSimulation(bool spawnInitialPopulation, LifecycleThermalSamplingMode thermalSampling,
        LifecycleThermalExecutionMode thermalExecution, PassiveMovementOptions passiveMovement,
        PassiveRadialPoseExecutionMode passiveRadialPose = GeodesicBiologyRuntime.DefaultPassiveRadialPoseMode,
        ActiveMovementExecutionMode activeMovement = ActiveMovementExecutionMode.ReferenceManaged,
        float fixedBiologicalStepSeconds = ReplicatorSimulationPipeline.BenchmarkStepSeconds)
    {
        ResolvePlanetResourceMapReference();
        if (UsesFixedGeodesicClock &&
            SimulationStartupController.NormalizeBiologicalStep(fixedBiologicalStepSeconds) != fixedBiologicalStepSeconds)
            throw new ArgumentOutOfRangeException(nameof(fixedBiologicalStepSeconds), "Select a supported biological timestep.");

        ResetHudMeasurement();
        simulationPipeline?.ReleaseGeodesicEnvironment();
        geodesicBiology?.ReleasePassiveMovementStorage();
        geodesicBiology = null;

        if (planetGenerator != null && planetGenerator.CurrentGridType == PlanetGridType.GeodesicIcosphere)
        {
            enabled = true;
            ClearPopulation();
            geodesicBiology = new GeodesicBiologyRuntime
            {
                UsePrecisePassiveMovement = UsesFixedGeodesicClock,
                MovementParallelMinimumCount = 1024,
                LifecycleParallelMinimumCount = 1024
            };
            geodesicBiology.SetAccountingDiagnostics(biologyDiagnostics);
            var availability = geodesicBiologyAvailability.Normalized();
            bool scheduleFounders = spawnInitialPopulation && availability.AllowsFounders;
            float spawnDelay = scheduleFounders ? Mathf.Max(0f, geodesicBiologySpawnDelaySeconds) : 0f;
            bool gradual = geodesicFounderEmergenceMode == GeodesicFounderEmergenceMode.Gradual;
            int immediateFounderCount = scheduleFounders && !gradual && spawnDelay <= 0f
                ? Mathf.Clamp(initialSpawnCount, 0, Mathf.Max(0,maxPopulation)) : 0;
            if (!geodesicBiology.Initialize(planetGenerator, agents, populationState, immediateFounderCount,
                minLifespan, maxLifespan, baseAgentColor, defaultBiomassTarget,
                hydrogenTempRange, defaultLethalMargin,hydrogenotrophyCO2PerTick,hydrogenotrophyH2PerTick,
                temperatureReplicationMinEfficiency,temperatureDormancyFloor,logGeodesicBiologyReports,availability))
            {
                geodesicBiology.ReleasePassiveMovementStorage();
                geodesicBiology = null;
                isInitialized = false;
                return false;
            }
            if (geodesicSchedulingMode != GeodesicSchedulingMode.LegacyFrame)
            {
                var resources = planetGenerator.GetComponent<GeodesicOceanResourceField>();
                var thermal = planetGenerator.GetComponent<GeodesicSurfaceTemperatureField>();
                simulationPipeline.OwnGeodesicEnvironment(resources, thermal, fixedBiologicalStepSeconds);
                if (UsesFixedGeodesicClock)
                    Debug.Log(FormattableString.Invariant($"[GeodesicScheduling] mode=FixedDemand biologicalStepSeconds={simulationPipeline.FixedBiologicalStepSeconds:R}"), this);
                geodesicBiology.UseSimulationTimeSun = true;
                if (!thermal.HasSimulationTimeSun)
                    Debug.LogWarning("[GeodesicScheduling] The sun is missing or uses wall time. Biological light uses the published direction and remains frame dependent.", this);
            }
            ApplyGeodesicRuntimeControls();
            // The runtime's initial vent batch contains only hydrogenotrophs.
            metabolismCounts.Hydrogenotrophy = agents.Count;
            string founderSummary = string.Empty;
            if (spawnInitialPopulation && geodesicPhotosyntheticFounderCount > 0)
            {
                int spawned = geodesicBiology.SpawnPhotosyntheticFounders(geodesicPhotosyntheticFounderCount,
                    maxPopulation, photosynthesisCo2PerTickAtFullInsolation, photosynthesisEnergyPerCo2,
                    maxOrganicCStore, agents, populationState);
                metabolismCounts.Photosynthesis = spawned;
                founderSummary = $" | Photosynthetic founders: {spawned}/{geodesicPhotosyntheticFounderCount} placed";
                if (!availability.AllowsPhotosyntheticFounders)
                    founderSummary += " (requires Oxygenic photosynthesis and Passive drift)";
            }
            if (spawnInitialPopulation && geodesicSaprotrophFounderCount > 0)
            {
                geodesicBiology.ConfigureSaprotrophFounders(geodesicSaprotrophFounderCount);
                founderSummary += availability.AllowsSaprotrophFounders
                    ? $" | Saprotroph founders: up to {geodesicSaprotrophFounderCount} at the first suitable death-recycling site"
                    : " | Saprotroph founders: require Aerobic saprotrophy and Passive drift";
            }
            if (spawnInitialPopulation && geodesicMethanogenFounderCount > 0)
            {
                geodesicBiology.ConfigureMethanogenFounders(geodesicMethanogenFounderCount);
                founderSummary += availability.AllowsMethanogenFounders
                    ? $" | Methanogen founders: up to {geodesicMethanogenFounderCount} at the first suitable anoxic submarine outlet"
                    : " | Methanogen founders: require Methanogenesis and Passive drift";
            }
            if (spawnInitialPopulation && geodesicMethanotrophFounderCount > 0)
            {
                geodesicBiology.ConfigureMethanotrophFounders(geodesicMethanotrophFounderCount);
                founderSummary += $" | Methanotroph founders: 0/{geodesicMethanotrophFounderCount} placed"
                    + (availability.AllowsMethanotrophFounders
                        ? " (pending suitable local CH4/O2 and temperature)"
                        : " (requires Methanotrophy and Passive drift)");
            }
            if (spawnInitialPopulation && geodesicPredation.founderCount > 0)
            {
                geodesicBiology.ConfigurePredatorFounders(geodesicPredation.founderCount);
                founderSummary += $" | Predator founders: 0/{geodesicPredation.founderCount} placed"
                    + (enablePredators && availability.AllowsPredatorFounders
                        ? " (pending suitable live prey, habitat and capacity)"
                        : " (requires Predation, Passive drift and Enable Predators)");
            }
            Debug.Log(availability.Describe() + founderSummary, this);
            if (geodesicLocomotion.logDiagnostics)
                Debug.Log(geodesicBiology.DescribeResolvedLocomotionControls(), this);
            geodesicFounderSpawnSchedule.Configure(0d, spawnDelay,
                scheduleFounders && !gradual ? initialSpawnCount : 0);
            if (scheduleFounders && gradual)
                geodesicBiology.ConfigureGradualEmergence(initialSpawnCount,spawnDelay,geodesicFounderMeanIntervalSeconds,
                    geodesicFounderOngoingEmergence,geodesicFounderOngoingMeanIntervalSeconds);
            if (scheduleFounders && !gradual && spawnDelay <= 0f)
                geodesicBiology.RecordCappedFounderEvents(Mathf.Max(0,initialSpawnCount-immediateFounderCount));
            if (logGeodesicBiologyReports && geodesicFounderSpawnSchedule.IsPending)
                Debug.Log($"[GeodesicBiology] founder spawn deferred until simTime={geodesicFounderSpawnSchedule.SpawnAtSimulationTime:G6}", this);
            SetLifecycleThermalSamplingMode(thermalSampling);
            geodesicBiology.SetLifecycleThermalExecutionMode(thermalExecution);
            geodesicBiology.SetPassiveMovementOptions(passiveMovement);
            geodesicBiology.SetPassiveRadialPoseMode(passiveRadialPose);
            geodesicBiology.SetActiveMovementMode(activeMovement);
            isInitialized = true;
            EnsureDeathCauseCounters();
            return true;
        }

        if (replicatorMesh == null || replicatorMaterial == null || planetGenerator == null || planetResourceMap == null)
        {
            Debug.LogError("ReplicatorManager is missing required references (mesh/material/planetGenerator/planetResourceMap). Assign PlanetResourceMap in Inspector. It can also be auto-added to the PlanetGenerator object if one exists in scene.", this);
            enabled = false;
            return false;
        }

        enabled = true;
        isInitialized = true;
        EnsureDeathCauseCounters();

        if (spawnInitialPopulation)
        {
            SpawnInitialPopulation();
        }

        return true;
    }

    public void SpawnInitialPopulation()
    {
        // Geodesic founders are created through the runtime's batch or gradual startup path.
        if (planetGenerator != null && planetGenerator.CurrentGridType == PlanetGridType.GeodesicIcosphere) return;
        ClearPopulation();

        for (int i = 0; i < initialSpawnCount; i++)
        {
            SpawnAgentAtRandomLocation();
        }
        // Legacy initial spawning also creates only hydrogenotrophs.
        metabolismCounts.Hydrogenotrophy = agents.Count;
    }

    public void ClearPopulation()
    {
        hudPresenter.InvalidatePopulationStatistics();
        agents.Clear();
        populationState.Reset();
        metabolismCounts = default;
        movementDiagnostics.Reset();
        biologyDiagnostics.Reset();
        ResetVisualGrowthReadouts();
        preyAgentsBySpatialBin.Clear();
        spontaneousHydrogenSpawnCandidateCells.Clear();
        spontaneousSpawnCandidateCacheLastRefreshStep = -1;
        predatorPresenceCacheStep = -1;
        activeSteeringPresenceCacheStep = -1;
        simulationStepCount = 0;
        steeringRecomputeCounter = 0;
        metabolismTickTimer = 0f;
        currentStepDeltaTime = 0f;
        simulationTimeSeconds = 0d;
        geodesicFounderSpawnSchedule.Clear();
        ResetScentDebugState();
    }

    public void DeinitializeForStartupMenu()
    {
        ResetHudMeasurement();
        isInitialized = false;
        simulationPipeline?.ReleaseGeodesicEnvironment();
        geodesicBiology?.Clear();
        geodesicBiology = null;
        ClearPopulation();
        UpdateMetabolismCounts();
        ResetDeathCauseCounters();
        ResetMetabolismMutationGateTelemetry();
        replicationHabitatTelemetry = new ReplicationHabitatTelemetry();
        predationKillsWindow = 0;
        debugTelemetry.ResetRuntimeState();
    }

    void Update()
    {
        if (simulationPipeline != null)
        {
            simulationPipeline.RunFrame();
        }
    }

    internal void AdvanceSimulationStep(float stepDeltaTime, double currentSimulationTimeSeconds, bool complete = true)
    {
        currentStepDeltaTime = stepDeltaTime;
        simulationTimeSeconds = currentSimulationTimeSeconds;
        if (complete) simulationStepCount++;
    }

    /// <summary>On-demand packed-state read. Indices can change on swap-back; use the ID overload to pin an organism.</summary>
    public bool TryGetGeodesicGrowthSnapshot(int packedIndex, out GeodesicGrowthSnapshot snapshot)
    {
        snapshot = default;
        geodesicBiology?.SetVisualGrowthSettings(visualGrowthSettings);
        return geodesicBiology != null && geodesicBiology.TryGetGrowthSnapshot(packedIndex, agents, populationState,
            enableCarbonLimitedDivision, divisionEnergyCost, replicationEnergyCost, divisionBiomassMultiple,
            maxPopulation, reproductionRate, currentStepDeltaTime, out snapshot);
    }

    /// <summary>Explicit inspection only; the ID lookup is not run per frame or by rendering.</summary>
    public bool TryGetGeodesicGrowthSnapshotById(long organismId, out GeodesicGrowthSnapshot snapshot)
    {
        snapshot = default;
        if (geodesicBiology == null) return false;
        for (int i = 0; i < agents.Count; i++)
            if (agents[i].DiagnosticId == organismId) return TryGetGeodesicGrowthSnapshot(i, out snapshot);
        return false;
    }

    [ContextMenu("Biology Diagnostics/Refresh Selected Growth")]
    private void RefreshSelectedGeodesicGrowth()
    {
        GeodesicGrowthSnapshot snapshot;
        bool found = biologyDiagnostics.SelectedOrganismId == 0
            ? TryGetGeodesicGrowthSnapshot(0, out snapshot)
            : TryGetGeodesicGrowthSnapshotById(biologyDiagnostics.SelectedOrganismId, out snapshot);
        biologyDiagnostics.SetSelectedGrowth(found, snapshot);
        if(found) {
            float displayMargin=temperatureDisplayUnit==TemperatureDisplayUnit.Fahrenheit ? snapshot.lethalTempMargin*1.8f : snapshot.lethalTempMargin;
            string marginUnit=temperatureDisplayUnit==TemperatureDisplayUnit.Fahrenheit ? "F" : temperatureDisplayUnit==TemperatureDisplayUnit.Celsius ? "C" : "K";
            Debug.Log($"[SelectedGeodesicThermal] organism={snapshot.organismId} cell/layer={snapshot.cell}/{snapshot.layer} worldPosition={snapshot.worldPosition}\n{GeodesicExperiencedTemperatureField.DescribeTemperatureSample(snapshot.thermal,temperatureDisplayUnit,"organism position")}\nIndividual preferred range: {FormatTemperature(snapshot.optimalTempMin,temperatureDisplayUnit)} to {FormatTemperature(snapshot.optimalTempMax,temperatureDisplayUnit)}; tolerance margin={displayMargin:G5} {marginUnit}\nPerformance={snapshot.temperaturePerformance:G5}; temperature reproduction permitted={snapshot.temperatureReady}; accumulating cold/heat exposure={snapshot.accumulatingColdExposure}/{snapshot.accumulatingHeatExposure}; exposure seconds={snapshot.coldExposureSeconds:G5}/{snapshot.heatExposureSeconds:G5}",this);
        }
    }

    [ContextMenu("Biology Diagnostics/Reset Accounting Readouts")]
    private void ResetGeodesicAccountingReadouts() => biologyDiagnostics.Reset();

    [ContextMenu("Biology Diagnostics/Report Geodesic Predation")]
    private void ReportGeodesicPredation()
    {
        if (geodesicBiology == null) return;
        var stats = geodesicBiology.PredationDiagnostics;
        double carbonResidual = stats.preyCarbon - stats.assimilatedCarbon - stats.co2Produced - stats.organicCarbonReleased;
        Debug.Log($"[GeodesicPredation] founders={geodesicBiology.PredatorFoundersPlaced}/{geodesicBiology.PredatorFoundersRequested}"
            + $" collecting={geodesicPredation.collectDiagnostics} indexBuilds={stats.indexBuilds} searches={stats.searches}"
            + $" candidates={stats.candidatesExamined} noPrey={stats.searchesWithoutPrey} failed={stats.failedAttempts} captures={stats.captures}"
            + $" preyC={stats.preyCarbon:G9} assimilatedC={stats.assimilatedCarbon:G9} CO2={stats.co2Produced:G9}"
            + $" OrganicC={stats.organicCarbonReleased:G9} carbonResidual={carbonResidual:G9}"
            + $" O2={stats.oxygenConsumed:G9} energy={stats.energyCredited:G9}", this);
    }

    [ContextMenu("Biology Diagnostics/Refresh Latest Division Visuals")]
    private void RefreshLatestDivisionVisuals()
    {
        // Explicit inspection only. IDs follow companions through swap-back; no pair-index cache.
        divisionParentVisual = divisionDaughterVisual = default;
        GeodesicBiologyDiagnostics.DivisionSample latest = biologyDiagnostics.LatestDivision;
        divisionParentFound = biologyDiagnostics.HasLatestDivision
            && TryGetGeodesicGrowthSnapshotById(latest.before.organismId, out divisionParentVisual);
        divisionDaughterFound = biologyDiagnostics.HasLatestDivision
            && TryGetGeodesicGrowthSnapshotById(latest.childId, out divisionDaughterVisual);
    }

    private void ApplyGeodesicRuntimeControls()
    {
        using var performanceScope = GeodesicControlSyncMarker.Auto();
        geodesicBiology.SetLocomotionContext(enableGeodesicChemotacticSteering, SimulationTimeSeconds);
        geodesicBiology.SetBiologyReportsEnabled(logGeodesicBiologyReports);
        geodesicBiology.SetVisualGrowthSettings(visualGrowthSettings);
        geodesicColorResolver ??= CalculateAgentColor;
        geodesicBiology.SetMetabolicColorResolver(geodesicColorResolver);
        geodesicBiology.SetSulfurControls(chemosynthStoreFraction,
            anaerobeO2InhibitionEnabled && anaerobeO2InhibitionAffectsSulfurChemosynthesis,
            anaerobeO2MinEfficiencySulfurChemosynthesis, metabolismMutationChance, hydrogenToSulfurMutationChance,
            mutationGateMinH2S, mutationGateMinCO2, sulfurChemoTempRange, defaultLethalMargin);
        geodesicBiology.SetFermentationControls(fermentationOrganicCPerTick,fermentationEnergyPerTick,fermentationAssimilationFraction,
            anaerobeO2InhibitionEnabled && anaerobeO2InhibitionAffectsFermentation,anaerobeO2MinEfficiencyFermentation,
            hydrogenToFermentationMutationChance,mutationGateMinOrganicC,fermentationTempRange,defaultLethalMargin);
        geodesicBiology.SetPhotosynthesisControls(hydrogenToPhotosynthesisMutationChance,
            mutationGateMinLight, mutationGateMinCO2, photoTempRange, defaultLethalMargin);
        geodesicBiology.SetSaprotrophyControls(saproCPerTick, saproAssimilationFraction, aerobicO2PerC, aerobicEnergyPerC,
            hydrogenToSaprotrophyMutationChance, saprotrophyMutationChance, mutationGateMinO2ForAerobes,
            mutationGateMinOrganicC, saproTempRange, defaultLethalMargin);
        geodesicBiology.SetPredationControls(geodesicPredation, enablePredators, predatorAssimilationFraction,
            aerobicO2PerC, predatorMutationChance, mutationGateMinO2ForAerobes, predatorTempRange, defaultLethalMargin);
        geodesicBiology.SetMethanogenesisControls(methanogenesisAssimilationFraction,
            anaerobeO2InhibitionEnabled && anaerobeO2InhibitionAffectsMethanogenesis, anaerobeO2MinEfficiencyMethanogenesis,
            fermentationToMethanogenesisMutationChance, mutationGateMinH2, mutationGateMinCO2,
            mutationGateMaxO2ForAnaerobes, methanogenesisTempRange, defaultLethalMargin);
        geodesicBiology.SetMethanotrophyControls(methanotrophyAssimilationFraction, hydrogenToMethanotrophyMutationChance,
            mutationGateMinCH4, mutationGateMinO2ForAerobes, methanotrophyTempRange, defaultLethalMargin);
        geodesicBiology.SetLocomotionSettings(geodesicLocomotion, CreateSteeringSettings(), moveSpeed,
            amoeboidMoveSpeedMultiplier, flagellumMoveSpeedMultiplier, amoeboidTurnRate, flagellumTurnRate,
            locomotionMutationChance, locomotionUpgradeChance, locomotionAnchoredMutationChance,
            allowAnchoredToAmoeboidMutation, anchoredToAmoeboidMutationChance);
    }

    internal GeodesicBiologyRuntime.MovementWork GeodesicMovementPerformance =>
        geodesicBiology?.MovementPerformance ?? default;

    internal GeodesicBiologyRuntime.PerformanceWork GeodesicPerformanceWork =>
        geodesicBiology?.PerformanceWorkTotals ?? default;
    internal long[] GeodesicLifecycleAttributionTotals => geodesicBiology?.LifecycleAttributionTotals;

    internal LifecycleThermalSamplingMode? GeodesicLifecycleThermalMode => geodesicBiology?.ThermalSamplingMode;
    internal LifecycleThermalExecutionMode? GeodesicLifecycleThermalExecutionMode => geodesicBiology?.ThermalExecutionMode;
    internal GeodesicBiologyRuntime.PassiveMovementCapture? GeodesicPassiveMovementCapture => geodesicBiology?.PassiveCapture;
    internal PassiveRadialPoseExecutionMode? GeodesicPassiveRadialPoseMode => geodesicBiology?.PassiveRadialPoseMode;
    internal ActiveMovementExecutionMode? GeodesicActiveMovementMode => geodesicBiology?.ActiveMovementMode;
    internal double GeodesicLifecycleThermalLookupSetupMilliseconds =>
        geodesicBiology?.LifecycleThermalLookupSetupMilliseconds ?? 0d;

    internal void SetLifecycleThermalSamplingMode(LifecycleThermalSamplingMode mode) =>
        geodesicBiology?.SetLifecycleThermalSamplingMode(mode);

    internal bool RunGeodesicBiologyStep(float stepDeltaTime, float? divisionTrialSeconds = null, bool synchronizeControls = true)
    {
        if (geodesicBiology == null) return false;
        geodesicBiology.DetailedPerformanceEnabled = performanceAnalyzer != null && performanceAnalyzer.DetailedGeodesicProfilingActive;
        geodesicBiology.BenchmarkWorkCountersEnabled = performanceAnalyzer != null && performanceAnalyzer.BenchmarkWorkCountersActive;
        if (synchronizeControls) ApplyGeodesicRuntimeControls();
        else geodesicBiology.SetLocomotionContext(enableGeodesicChemotacticSteering, simulationTimeSeconds);
        geodesicDeathRecorder ??= RegisterDeathCause;
        geodesicBiology.SetLifecyclePublicationCallbacks(geodesicColorResolver, geodesicDeathRecorder,
            new GeodesicBiologyRuntime.LifecycleColorSettings(colorByEnergy, energyVisualMultiplier,
                MethanogenRenderColor, MethanotrophRenderColor));
        geodesicBiology.Step(stepDeltaTime, agents, populationState, basalEnergyCostPerSecond,
            hydrogenotrophyCO2PerTick, hydrogenotrophyH2PerTick, hydrogenotrophyEnergyPerTick, hydrogenotrophyStoreFraction,
            anaerobeO2InhibitionEnabled && anaerobeO2InhibitionAffectsHydrogenotrophy,
            anaerobeO2ComfortMax, anaerobeO2StressMax, anaerobeO2MinEfficiencyHydrogenotrophy,
            chemosynthesisCo2NeedPerTick, chemosynthesisH2sNeedPerTick, chemosynthesisEnergyPerTick,
            methanogenesisCO2PerTick, methanogenesisH2PerTick, methanogenesisEnergyPerTick,
            methanotrophyCH4PerTick, methanotrophyO2PerTick, methanotrophyEnergyPerTick,
            photosynthesisCo2PerTickAtFullInsolation, photosynthesisEnergyPerCo2, maxOrganicCStore,
            reproductionRate, enableCarbonLimitedDivision, divisionEnergyCost, replicationEnergyCost,
            divisionBiomassMultiple, divisionCarbonSplitToChild, maxPopulation, geodesicDeathRecorder,
            new GeodesicBiologyTemperatureSettings
            {
                DormancyFloor = temperatureDormancyFloor,
                ReplicationMinEfficiency = temperatureReplicationMinEfficiency,
                DirectDamageEnabled = temperatureDirectDamageEnabled,
                ExtremeColdKelvin = extremeColdDeathTempKelvin, ExtremeHeatKelvin = extremeHeatDeathTempKelvin,
                StressMaintenanceMultiplier = geodesicTemperatureStressMaintenanceMultiplier,
                ColdExposureDeathSeconds = geodesicColdExposureDeathSeconds,
                HeatExposureDeathSeconds = geodesicHeatExposureDeathSeconds,
                ExposureRecoveryPerSecond = geodesicTemperatureExposureRecoveryPerSecond,
                MutationChance = tempMutationChance, MutationScale = tempMutationScale
            }, divisionTrialSeconds);
        using (FounderLifecycleMarker.Auto())
        {
            if (geodesicFounderSpawnSchedule.TryConsume(simulationTimeSeconds, out int requestedFounders))
            {
                int spawned = geodesicBiology.SpawnDeferredFounders(requestedFounders, agents, populationState,
                    simulationTimeSeconds, maxPopulation);
                if (logGeodesicBiologyReports)
                    Debug.Log($"[GeodesicBiology] deferred founder spawn simTime={simulationTimeSeconds:G6} requested={requestedFounders} spawned={spawned}", this);
            }
            geodesicBiology.AdvanceFounderEmergence(simulationTimeSeconds,maxPopulation,hydrogenotrophyCO2PerTick,hydrogenotrophyH2PerTick,
                anaerobeO2InhibitionEnabled && anaerobeO2InhibitionAffectsHydrogenotrophy,
                anaerobeO2ComfortMax,anaerobeO2StressMax,anaerobeO2MinEfficiencyHydrogenotrophy,agents,populationState);
        }
        using (GeodesicDiagnosticsMarker.Auto())
        {
            movementDiagnostics.ObserveSimulationStep(agents, populationState, planetGenerator.transform,
                geodesicBiology.MovementGrid, simulationStepCount, simulationTimeSeconds, stepDeltaTime,
                geodesicBiology.LastMovementKinematicsSeconds);
            if (!enableRendering) movementDiagnostics.LogIfDue(this);
        }
        return true;
    }

    [ContextMenu("Diagnostics/Geodesic Locomotion/Selected to Amoeboid")]
    private void DiagnosticSelectedToAmoeboid() => SetDiagnosticSelectedLocomotion(LocomotionType.Amoeboid);

    [ContextMenu("Diagnostics/Geodesic Locomotion/Selected to Flagellum")]
    private void DiagnosticSelectedToFlagellum() => SetDiagnosticSelectedLocomotion(LocomotionType.Flagellum);

    [ContextMenu("Diagnostics/Geodesic Locomotion/Selected to Passive Drift")]
    private void DiagnosticSelectedToPassive() => SetDiagnosticSelectedLocomotion(LocomotionType.PassiveDrift);

    private void SetDiagnosticSelectedLocomotion(LocomotionType type)
    {
        if (geodesicBiology == null || populationState.Count == 0) return;
        long selected = biologyDiagnostics.SelectedOrganismId;
        int index = 0;
        if (selected != 0)
        {
            index = agents.FindIndex(agent => agent.DiagnosticId == selected);
            if (index < 0) { Debug.LogWarning($"[GeodesicLocomotion] Diagnostic organism {selected} is no longer alive.", this); return; }
        }
        geodesicBiology.SetDiagnosticLocomotion(index, type, populationState);
        agents[index].locomotion = type;
        hudPresenter.InvalidatePopulationStatistics();
        Debug.Log($"[GeodesicLocomotion] DIAGNOSTIC override organism={agents[index].DiagnosticId} locomotion={type}; normal founders remain passive.", this);
    }

    internal bool ShouldProcessPredatorScent()
    {
        return useScentPredation
            && planetResourceMap != null
            && planetResourceMap.enableScentFields
            && HasPredatorsThisStep();
    }


    internal void ResetScentDebugState()
    {
        avgToxicProteolyticWasteDebug = 0f;
        avgDissolvedOrganicLeakDebug = 0f;
    }

    internal void ConfigureHudMeasurement(ReplicatorHudMeasurement measurement, bool reuseStatistics)
    {
        hudPresenter.Measurement = measurement;
        hudPresenter.ReuseFrameStatistics = reuseStatistics;
        hudPresenter.InvalidatePopulationStatistics();
    }

    internal void ResetHudMeasurement() =>
        ConfigureHudMeasurement(null, ReplicatorHudPresenter.DefaultReuseFrameStatistics);

    void OnGUI()
    {
        using var performanceScope = HudMarker.Auto();
        // The runtime menu and Escape handling are world UI, not biology lifecycle work.
        if (!showSimulationHud || SimulationStartupController.IsStartupBlockingHud)
        {
            return;
        }

        var hudMeasurement = hudPresenter.Measurement;
        if (hudMeasurement != null && hudMeasurement.BeginEvent(Time.frameCount, Event.current.type, hudPresenter.ReuseFrameStatistics))
        {
            CycleTemperatureDisplayUnit();
            hudMeasurement.RecordStateChange(temperatureDisplayUnit);
        }

        TemperatureDisplayUnit previousTemperatureDisplayUnit = temperatureDisplayUnit;
        hudPresenter.Draw(
            agents,
            planetResourceMap,
            chemosynthAgentCount,
            hydrogenotrophAgentCount,
            photosynthAgentCount,
            saprotrophAgentCount,
            predatorAgentCount,
            fermenterAgentCount,
            methanogenAgentCount,
            methanotrophAgentCount,
            ref temperatureDisplayUnit);
        if (temperatureDisplayUnit != previousTemperatureDisplayUnit)
        {
            TemperatureDisplayUnitChanged?.Invoke(temperatureDisplayUnit);
        }
        hudMeasurement?.EndEvent(temperatureDisplayUnit);
    }

    public void CycleTemperatureDisplayUnit()
    {
        TemperatureDisplayUnit next = (TemperatureDisplayUnit)(((int)temperatureDisplayUnit + 1) % Enum.GetValues(typeof(TemperatureDisplayUnit)).Length);
        if (next == temperatureDisplayUnit) return;
        temperatureDisplayUnit = next;
        TemperatureDisplayUnitChanged?.Invoke(temperatureDisplayUnit);
    }


    internal void UpdateMetabolismCounts()
    {
        if (hudPresenter.ReuseFrameStatistics) hudPresenter.InvalidatePopulationStatistics();
        int chemo = 0;
        int hydrogen = 0;
        int photo = 0;
        int sapro = 0;
        int predator = 0;
        int ferment = 0;
        int methanogen = 0;
        int methanotroph = 0;

        for (int i = 0; i < populationState.Count; i++)
        {
            MetabolismType metabolism = populationState.Metabolism[i];
            if (metabolism == MetabolismType.Hydrogenotrophy)
            {
                hydrogen++;
            }
            else if (metabolism == MetabolismType.Photosynthesis)
            {
                photo++;
            }
            else if (metabolism == MetabolismType.SulfurChemosynthesis)
            {
                chemo++;
            }
            else if (metabolism == MetabolismType.Predation)
            {
                predator++;
            }
            else if (metabolism == MetabolismType.Fermentation)
            {
                ferment++;
            }
            else if (metabolism == MetabolismType.Methanogenesis)
            {
                methanogen++;
            }
            else if (metabolism == MetabolismType.Methanotrophy)
            {
                methanotroph++;
            }
            else if (metabolism == MetabolismType.Saprotrophy)
            {
                sapro++;
            }
        }

        chemosynthAgentCount = chemo;
        hydrogenotrophAgentCount = hydrogen;
        photosynthAgentCount = photo;
        saprotrophAgentCount = sapro;
        predatorAgentCount = predator;
        fermenterAgentCount = ferment;
        methanogenAgentCount = methanogen;
        methanotrophAgentCount = methanotroph;
        // Reuse the HUD tally without changing the counts used by legacy spawning.
        metabolismCounts = new MetabolismPopulationCounts
        {
            Hydrogenotrophy = hydrogen,
            SulfurChemosynthesis = chemo,
            Fermentation = ferment,
            Photosynthesis = photo,
            Saprotrophy = sapro,
            Methanogenesis = methanogen,
            Methanotrophy = methanotroph,
            Predation = predator
        };
    }

    internal struct MetabolismPopulationCounts
    {
        // Long fields also hold sums across many rendered frames.
        public long Hydrogenotrophy, SulfurChemosynthesis, Fermentation, Photosynthesis;
        public long Saprotrophy, Methanogenesis, Methanotrophy, Predation;

        public long Total => Hydrogenotrophy + SulfurChemosynthesis + Fermentation + Photosynthesis
            + Saprotrophy + Methanogenesis + Methanotrophy + Predation;

        public void Add(in MetabolismPopulationCounts counts)
        {
            Hydrogenotrophy += counts.Hydrogenotrophy;
            SulfurChemosynthesis += counts.SulfurChemosynthesis;
            Fermentation += counts.Fermentation;
            Photosynthesis += counts.Photosynthesis;
            Saprotrophy += counts.Saprotrophy;
            Methanogenesis += counts.Methanogenesis;
            Methanotrophy += counts.Methanotrophy;
            Predation += counts.Predation;
        }
    }


    internal void LogGeodesicPopulationIfDue(double frameStartSimulationTime, double simulationTime)
    {
        double interval = PopulationTelemetryIntervalSimSeconds;
        if (geodesicBiology == null || interval <= 0d
            || Math.Floor(simulationTime / interval) <= Math.Floor(frameStartSimulationTime / interval))
            return;

        // Use the completed frame's HUD tally. One frame can cross several reporting deadlines.
        var counts = metabolismCounts;
        Debug.Log(FormattableString.Invariant(
            $"[GeodesicPopulation] simTime={simulationTime:F6}s total={TotalPopulation} Hydrogenotrophy={counts.Hydrogenotrophy} SulfurChemosynthesis={counts.SulfurChemosynthesis} Fermentation={counts.Fermentation} Photosynthesis={counts.Photosynthesis} Saprotrophy={counts.Saprotrophy} Methanogenesis={counts.Methanogenesis} Methanotrophy={counts.Methanotrophy} Predation={counts.Predation}"), this);
    }

    internal void LogMetabolismDebugThrottled()
    {
        // Building this snapshot scans the legacy resource arrays and used to happen every
        // rendered frame even though the result is emitted only once every three seconds.
        if (!logMetabolismReports || !debugTelemetry.IsMetabolismDebugLogDue())
        {
            return;
        }

        debugTelemetry.LogMetabolismDebug(BuildTelemetrySnapshot());
        predationKillsWindow = 0;
        ResetDeathCauseCounters();
    }

    internal ReplicatorTelemetrySnapshot BuildTelemetrySnapshot()
    {
        EnsureMetabolismMutationGateTelemetry();
        ReplicatorTelemetrySnapshot snapshot = new ReplicatorTelemetrySnapshot
        {
            SimulationTimestamp = GetSimulationTimeStamp(),
            PhotosynthesisUnlocked = planetGenerator != null && planetGenerator.PhotosynthesisUnlocked,
            SaprotrophyUnlocked = IsSaprotrophyUnlocked(),
            ChemosynthCount = chemosynthAgentCount,
            HydrogenotrophCount = hydrogenotrophAgentCount,
            PhotosynthCount = photosynthAgentCount,
            SaprotrophCount = saprotrophAgentCount,
            PredatorCount = predatorAgentCount,
            FermenterCount = fermenterAgentCount,
            MethanogenCount = methanogenAgentCount,
            MethanotrophCount = methanotrophAgentCount,
            SulfurTempSum = debugChemoTempSum,
            SulfurTempCount = debugChemoTempCount,
            SulfurTempStressedCount = debugChemoStressedCount,
            HydrogenTempSum = debugHydrogenTempSum,
            HydrogenTempCount = debugHydrogenTempCount,
            HydrogenTempStressedCount = debugHydrogenStressedCount,
            PhotoTempSum = debugPhotoTempSum,
            PhotoTempCount = debugPhotoTempCount,
            PhotoTempStressedCount = debugPhotoStressedCount,
            SaproTempSum = debugSaproTempSum,
            SaproTempCount = debugSaproTempCount,
            SaproTempStressedCount = debugSaproStressedCount,
            AverageTemperatureEfficiency = debugAverageTemperatureEfficiency,
            TemperatureLimitedCount = debugTemperatureLimitedCount,
            TemperatureHeatDamageCount = debugTemperatureHeatDamageCount,
            TemperatureColdDormantCount = debugTemperatureColdDormantCount,
            AverageOrganicCStore = averageOrganicCStore,
            DivisionEligibleCount = divisionEligibleAgentCount,
            PredationKillsWindow = predationKillsWindow,
            AverageToxicProteolyticWaste = avgToxicProteolyticWasteDebug,
            AverageDissolvedOrganicLeak = avgDissolvedOrganicLeakDebug,
            ChemoDeathCauseCounts = chemoDeathCauseCounts,
            HydrogenDeathCauseCounts = hydrogenDeathCauseCounts,
            PhotoDeathCauseCounts = photoDeathCauseCounts,
            SaproDeathCauseCounts = saproDeathCauseCounts,
            FermentDeathCauseCounts = fermentDeathCauseCounts,
            MethanogenDeathCauseCounts = methanogenDeathCauseCounts,
            MethanotrophDeathCauseCounts = methanotrophDeathCauseCounts,
            PredatorDeathCauseCounts = predatorDeathCauseCounts,
            TemperatureDisplayUnit = temperatureDisplayUnit,
            IncludeVentPlumeDiagnostics = debugVentPlumeDiagnostics,
            MetabolismGateTotalAttempts = metabolismMutationGateTelemetry.TotalAttempts,
            MetabolismGateAllowed = metabolismMutationGateTelemetry.Allowed,
            MetabolismGateBlocked = metabolismMutationGateTelemetry.Blocked,
            MetabolismGateAttemptsByTarget = metabolismMutationGateTelemetry.AttemptsByTarget,
            MetabolismGateAllowedByTarget = metabolismMutationGateTelemetry.AllowedByTarget,
            MetabolismGateBlockedByTarget = metabolismMutationGateTelemetry.BlockedByTarget,
            MetabolismGateBlockedByReason = metabolismMutationGateTelemetry.BlockedByReason,
            MetabolismGateBlockedByTargetAndReason = metabolismMutationGateTelemetry.BlockedByTargetAndReason,
            TopMutationGateBlockReason = topMutationGateBlockReason,
            TopMutationGateBlockReasonCount = topMutationGateBlockReasonCount,
            TopBlockedMutationGateTarget = topBlockedMutationGateTarget,
            TopBlockedMutationGateTargetCount = topBlockedMutationGateTargetCount,
            TopBlockedMutationGatePairTarget = topBlockedMutationGatePairTarget,
            TopBlockedMutationGatePairReason = topBlockedMutationGatePairReason,
            TopBlockedMutationGatePairCount = topBlockedMutationGatePairCount,
            ReplicationOceanAttempts = replicationHabitatTelemetry != null ? replicationHabitatTelemetry.OceanAttempts : 0,
            ReplicationSurfaceAttempts = replicationHabitatTelemetry != null ? replicationHabitatTelemetry.SurfaceAttempts : 0,
            ReplicationSurfaceRejected = replicationHabitatTelemetry != null ? replicationHabitatTelemetry.SurfaceRejected : 0,
            ReplicationBlockedByHabitat = replicationHabitatTelemetry != null ? replicationHabitatTelemetry.BlockedByHabitat : 0
        };

        if (planetResourceMap != null)
        {
            planetResourceMap.GetVentChemistryStats(out snapshot.MeanH2, out snapshot.MaxH2, out snapshot.MeanH2S, out snapshot.MaxH2S);
            if (debugVentPlumeDiagnostics)
            {
                planetResourceMap.GetVentPlumeDiagnostics(out snapshot.AvgVentH2S, out snapshot.AvgVentH2, out snapshot.AvgOceanH2, out snapshot.AvgOceanH2S);
            }

            snapshot.AtmosphereCO2 = planetResourceMap.debugGlobalCO2;
            snapshot.AtmosphereO2 = planetResourceMap.debugGlobalO2;
            snapshot.AtmosphereCH4 = planetResourceMap.debugGlobalCH4;
            snapshot.DissolvedFe2OceanMean = planetResourceMap.debugDissolvedFe2PlusOceanMean;
            snapshot.DissolvedFe2Total = planetResourceMap.debugDissolvedFe2PlusTotal;
            snapshot.DissolvedFe2RemainingFraction = planetResourceMap.debugDissolvedFe2PlusRemainingFraction;
        }

        return snapshot;
    }

    public string GetSimulationTimeStamp()
    {
        return $"t={simulationTimeSeconds.ToString("000000.0", CultureInfo.InvariantCulture)}s";
    }


    private static readonly int DeathCauseCount = System.Enum.GetValues(typeof(DeathCause)).Length;

    void EnsureDeathCauseCounters()
    {
        int len = DeathCauseCount;
        if (chemoDeathCauseCounts == null || chemoDeathCauseCounts.Length != len) chemoDeathCauseCounts = new int[len];
        if (hydrogenDeathCauseCounts == null || hydrogenDeathCauseCounts.Length != len) hydrogenDeathCauseCounts = new int[len];
        if (photoDeathCauseCounts == null || photoDeathCauseCounts.Length != len) photoDeathCauseCounts = new int[len];
        if (saproDeathCauseCounts == null || saproDeathCauseCounts.Length != len) saproDeathCauseCounts = new int[len];
        if (fermentDeathCauseCounts == null || fermentDeathCauseCounts.Length != len) fermentDeathCauseCounts = new int[len];
        if (methanogenDeathCauseCounts == null || methanogenDeathCauseCounts.Length != len) methanogenDeathCauseCounts = new int[len];
        if (methanotrophDeathCauseCounts == null || methanotrophDeathCauseCounts.Length != len) methanotrophDeathCauseCounts = new int[len];
        if (predatorDeathCauseCounts == null || predatorDeathCauseCounts.Length != len) predatorDeathCauseCounts = new int[len];
    }

    void ResetDeathCauseCounters()
    {
        if (chemoDeathCauseCounts == null || hydrogenDeathCauseCounts == null || photoDeathCauseCounts == null || saproDeathCauseCounts == null || fermentDeathCauseCounts == null || methanogenDeathCauseCounts == null || methanotrophDeathCauseCounts == null || predatorDeathCauseCounts == null)
        {
            return;
        }

        System.Array.Clear(chemoDeathCauseCounts, 0, chemoDeathCauseCounts.Length);
        System.Array.Clear(hydrogenDeathCauseCounts, 0, hydrogenDeathCauseCounts.Length);
        System.Array.Clear(photoDeathCauseCounts, 0, photoDeathCauseCounts.Length);
        System.Array.Clear(saproDeathCauseCounts, 0, saproDeathCauseCounts.Length);
        System.Array.Clear(fermentDeathCauseCounts, 0, fermentDeathCauseCounts.Length);
        System.Array.Clear(methanogenDeathCauseCounts, 0, methanogenDeathCauseCounts.Length);
        System.Array.Clear(methanotrophDeathCauseCounts, 0, methanotrophDeathCauseCounts.Length);
        System.Array.Clear(predatorDeathCauseCounts, 0, predatorDeathCauseCounts.Length);
    }

    void RegisterDeathCause(MetabolismType metabolism, DeathCause cause)
    {
        EnsureDeathCauseCounters();
        int causeIndex = Mathf.Clamp((int)cause, 0, chemoDeathCauseCounts.Length - 1);

        int[] counts = metabolism == MetabolismType.Hydrogenotrophy
            ? hydrogenDeathCauseCounts
            : (metabolism == MetabolismType.Photosynthesis
                ? photoDeathCauseCounts
                : (metabolism == MetabolismType.Saprotrophy
                    ? saproDeathCauseCounts
                    : (metabolism == MetabolismType.Fermentation
                        ? fermentDeathCauseCounts
                        : (metabolism == MetabolismType.Methanogenesis
                            ? methanogenDeathCauseCounts
                            : (metabolism == MetabolismType.Methanotrophy
                                ? methanotrophDeathCauseCounts
                                : (metabolism == MetabolismType.Predation ? predatorDeathCauseCounts : chemoDeathCauseCounts))))));

        counts[causeIndex]++;
    }

    DeathCause ResolveEnergyDeathCauseAtIndex(int index)
    {
        if (index < 0 || index >= populationState.Count)
        {
            return DeathCause.EnergyDepletion;
        }

        float threshold = Mathf.Max(0f, starvationAttributionSeconds);
        float best = -1f;
        DeathCause cause = DeathCause.EnergyDepletion;

        if (populationState.StarveH2sSeconds[index] >= threshold && populationState.StarveH2sSeconds[index] > best)
        {
            best = populationState.StarveH2sSeconds[index];
            cause = DeathCause.Lack_H2S;
        }

        if (populationState.StarveH2Seconds[index] >= threshold && populationState.StarveH2Seconds[index] > best)
        {
            best = populationState.StarveH2Seconds[index];
            cause = DeathCause.Lack_H2;
        }

        if (populationState.StarveCo2Seconds[index] >= threshold && populationState.StarveCo2Seconds[index] > best)
        {
            best = populationState.StarveCo2Seconds[index];
            cause = DeathCause.Lack_CO2;
        }

        if (populationState.StarveLightSeconds[index] >= threshold && populationState.StarveLightSeconds[index] > best)
        {
            best = populationState.StarveLightSeconds[index];
            cause = DeathCause.Lack_Light;
        }

        if (populationState.StarveOrganicCFoodSeconds[index] >= threshold && populationState.StarveOrganicCFoodSeconds[index] > best)
        {
            best = populationState.StarveOrganicCFoodSeconds[index];
            cause = DeathCause.Lack_OrganicC_Food;
        }

        if (populationState.StarveO2Seconds[index] >= threshold && populationState.StarveO2Seconds[index] > best)
        {
            best = populationState.StarveO2Seconds[index];
            cause = DeathCause.Lack_O2;
        }

        if (populationState.StarveCh4Seconds[index] >= threshold && populationState.StarveCh4Seconds[index] > best)
        {
            best = populationState.StarveCh4Seconds[index];
            cause = DeathCause.Lack_CH4;
        }

        if (populationState.O2ToxicSeconds[index] >= threshold && populationState.O2ToxicSeconds[index] > best)
        {
            best = populationState.O2ToxicSeconds[index];
            cause = DeathCause.O2_Toxicity;
        }

        if (populationState.StarveStoredCSeconds[index] >= threshold && populationState.StarveStoredCSeconds[index] > best)
        {
            cause = DeathCause.Lack_StoredC;
        }

        return cause;
    }

    float UpdateStarveTimer(float current, bool deprived, float dt)
    {
        return deprived ? (current + dt) : 0f;
    }

    public static float KelvinToCelsius(float k) => k - 273.15f;

    public static float KelvinToFahrenheit(float k) => (k - 273.15f) * 9f / 5f + 32f;

    public static string FormatTemperature(float kelvin, TemperatureDisplayUnit unit)
    {
        switch (unit)
        {
            case TemperatureDisplayUnit.Kelvin:
                return $"{kelvin:0.0} K";
            case TemperatureDisplayUnit.Fahrenheit:
                return $"{KelvinToFahrenheit(kelvin):0.0} °F";
            default:
                return $"{KelvinToCelsius(kelvin):0.0} °C";
        }
    }

    internal void HandleSpontaneousSpawning(float simulationDeltaTime)
    {
        spawnSystem.HandleSpontaneousSpawning(
            enableSpontaneousSpawning,
            guaranteedFirstSpawnWithinSeconds,
            spawnAttemptInterval,
            simulationDeltaTime,
            () => hydrogenotrophAgentCount,
            disableSpontaneousSpawningAtPopulation,
            reenableSpontaneousSpawningAtPopulation,
            SpawnAgentAtRandomLocation,
            TryRandomSpontaneousSpawn);
    }

    bool TryRandomSpontaneousSpawn()
    {
        RefreshSpontaneousHydrogenSpawnCandidateCacheIfNeeded();

        return spawnSystem.TryRandomSpontaneousSpawn(
            agents.Count,
            maxPopulation,
            spontaneousSpawnChance,
            GetSpawnDirectionCandidate,
            IsSeaLocation,
            GetLocationSpawnMultiplier,
            IsHydrogenSpawnCandidateViable,
            spontaneousSpawnCandidateRetries,
            direction => SpawnAgentAtDirection(
                direction,
                CreateDefaultTraits(),
                null,
                MetabolismType.Hydrogenotrophy,
                LocomotionType.PassiveDrift,
                0f,
                out _));
    }

    Vector3 GetSpawnDirectionCandidate()
    {
        if (!biasSpawnsToChemosynthesisResources || planetResourceMap == null || planetGenerator == null)
        {
            return UnityEngine.Random.onUnitSphere;
        }

        int cachedCount = spontaneousHydrogenSpawnCandidateCells.Count;
        if (cachedCount > 0)
        {
            int samples = Mathf.Clamp(spontaneousSpawnDetailedSampleCount, 1, cachedCount);
            Vector3 cachedBestDirection = GetDirectionForCellIndex(spontaneousHydrogenSpawnCandidateCells[UnityEngine.Random.Range(0, cachedCount)]);
            float cachedBestScore = -1f;

            for (int i = 0; i < samples; i++)
            {
                int candidateCell = spontaneousHydrogenSpawnCandidateCells[UnityEngine.Random.Range(0, cachedCount)];
                Vector3 candidate = GetDirectionForCellIndex(candidateCell);
                float score = GetHydrogenotrophySpawnScore(candidate);
                if (score > cachedBestScore)
                {
                    cachedBestScore = score;
                    cachedBestDirection = candidate;
                }
            }

            return cachedBestDirection;
        }

        int attempts = Mathf.Max(1, spawnResourceProbeAttempts);
        Vector3 bestDirection = UnityEngine.Random.onUnitSphere;
        float bestScore = -1f;

        for (int i = 0; i < attempts; i++)
        {
            Vector3 candidate = UnityEngine.Random.onUnitSphere;
            float score = GetHydrogenotrophySpawnScore(candidate);
            if (score > bestScore)
            {
                bestScore = score;
                bestDirection = candidate;
            }
        }

        return bestDirection;
    }

    void RefreshSpontaneousHydrogenSpawnCandidateCacheIfNeeded()
    {
        if (!biasSpawnsToChemosynthesisResources || planetResourceMap == null || planetGenerator == null)
        {
            spontaneousHydrogenSpawnCandidateCells.Clear();
            spontaneousSpawnCandidateCacheLastRefreshStep = simulationStepCount;
            return;
        }

        int refreshSteps = Mathf.Max(1, spontaneousSpawnCandidateCacheRefreshSteps);
        if (spontaneousSpawnCandidateCacheLastRefreshStep >= 0
            && simulationStepCount - spontaneousSpawnCandidateCacheLastRefreshStep < refreshSteps)
        {
            return;
        }

        spontaneousSpawnCandidateCacheLastRefreshStep = simulationStepCount;
        spontaneousHydrogenSpawnCandidateCells.Clear();

        int cellCount = GetSimulationCellCount();
        for (int cell = 0; cell < cellCount; cell++)
        {
            // Layered-ocean cleanup:
            // spontaneous hydrogenotrophy seeding is a bottom-layer vent ecology path,
            // so prefer bottom-layer H2 whenever an ocean layer is available.
            // Keep aggregate fallback only for non-ocean / invalid layer contexts.
            int layerIndex = ResolveHydrogenotrophySpawnLayer(cell);
            float h2Availability = NormalizeResource(ResourceType.H2, cell, layerIndex, steerGoodH2);
            if (h2Availability >= minHydrogenSpawnH2)
            {
                spontaneousHydrogenSpawnCandidateCells.Add(cell);
            }
        }
    }

    Vector3 GetDirectionForCellIndex(int cell)
    {
        if (planetResourceMap != null && planetResourceMap.TryGetCellDirection(cell, out Vector3 simDirection))
        {
            return simDirection;
        }

        int resolution = Mathf.Max(1, planetGenerator.resolution);
        int cellsPerFace = resolution * resolution;
        int face = Mathf.Clamp(cell / cellsPerFace, 0, 5);
        int local = Mathf.Clamp(cell % cellsPerFace, 0, cellsPerFace - 1);

        int x = local % resolution;
        int y = local / resolution;

        float u = ((x + 0.5f) / resolution) * 2f - 1f;
        float v = ((y + 0.5f) / resolution) * 2f - 1f;

        Vector3 pointOnCube;
        switch (face)
        {
            case 0: pointOnCube = new Vector3(u, 1f, -v); break;
            case 1: pointOnCube = new Vector3(-u, -1f, -v); break;
            case 2: pointOnCube = new Vector3(-1f, -v, -u); break;
            case 3: pointOnCube = new Vector3(1f, -v, u); break;
            case 4: pointOnCube = new Vector3(-v, u, 1f); break;
            default: pointOnCube = new Vector3(-v, -u, -1f); break;
        }

        return pointOnCube.normalized;
    }

    // Simulation/resource grid helpers:
    // - Prefer PlanetResourceMap simulation resolution for indexing and cell counts.
    // - Fall back to PlanetGenerator visual resolution for backward compatibility.
    int GetSimulationResolution()
    {
        if (planetResourceMap != null)
        {
            return Mathf.Max(1, planetResourceMap.SimulationResolution);
        }

        return Mathf.Max(1, planetGenerator != null ? planetGenerator.resolution : 1);
    }

    int GetSimulationCellCount()
    {
        return PlanetGridIndexing.GetCellCount(GetSimulationResolution());
    }

    int GetReferenceSimulationCellCountForThresholds()
    {
        // Resolution-aware threshold bridge:
        // - local spawn/unlock thresholds are authored as per-cell amounts at a reference simulation resolution
        // - lower simulation resolutions have larger cells and therefore larger per-cell inventories
        // - scale threshold by cell-area ratio so local eligibility remains biologically comparable across resolutions
        if (planetResourceMap != null)
        {
            int referenceResolution = Mathf.Max(1, planetResourceMap.inventoryReferenceResolution);
            return Mathf.Max(1, PlanetGridIndexing.GetCellCount(referenceResolution));
        }

        return Mathf.Max(1, GetSimulationCellCount());
    }

    float GetLocalPerCellThresholdScaleFromReference()
    {
        int simulationCellCount = Mathf.Max(1, GetSimulationCellCount());
        int referenceCellCount = Mathf.Max(1, GetReferenceSimulationCellCountForThresholds());
        return referenceCellCount / (float)simulationCellCount;
    }

    float GetAreaNormalizedLocalThreshold(float referencePerCellThreshold)
    {
        return Mathf.Max(0f, referencePerCellThreshold) * GetLocalPerCellThresholdScaleFromReference();
    }

    int DirectionToSimulationCellIndex(Vector3 direction)
    {
        if (planetResourceMap != null)
        {
            return planetResourceMap.GetCellIndexFromDirection(direction);
        }

        return PlanetGridIndexing.DirectionToCellIndex(direction.normalized, GetSimulationResolution());
    }

    float GetHydrogenotrophySpawnScore(Vector3 direction)
    {
        Vector3 normalizedDir = direction.normalized;
        int cellIndex = DirectionToSimulationCellIndex(normalizedDir);
        int layerIndex = ResolveHydrogenotrophySpawnLayer(cellIndex);

        float co2Availability = NormalizeResource(ResourceType.CO2, cellIndex, layerIndex, steerGoodCO2);
        float h2Availability = NormalizeResource(ResourceType.H2, cellIndex, layerIndex, steerGoodH2);
        float chemistryScore = Mathf.Min(h2Availability, co2Availability);

        float temp = GetTemperatureForHabitatLayer(normalizedDir, cellIndex, layerIndex);

        float tempFitness = ComputeTemperatureFitnessForRange(temp, hydrogenTempRange);
        float score = chemistryScore * tempFitness;

        if (Time.timeSinceLevelLoad >= nextChemoSpawnDebugLogTime)
        {
            nextChemoSpawnDebugLogTime = Time.timeSinceLevelLoad + 8f;
            Debug.Log($"Hydrogen spawn score: chemistry={chemistryScore:0.00} temp={FormatTemperature(temp, temperatureDisplayUnit)} tempFitness={tempFitness:0.00} final={score:0.00}");
        }
        return score;
    }

    bool IsHydrogenSpawnCandidateViable(Vector3 direction)
    {
        if (planetResourceMap == null || planetGenerator == null)
        {
            return true;
        }

        Vector3 normalizedDir = direction.normalized;
        int cellIndex = DirectionToSimulationCellIndex(normalizedDir);
        int layerIndex = ResolveHydrogenotrophySpawnLayer(cellIndex);

        float h2Availability = NormalizeResource(ResourceType.H2, cellIndex, layerIndex, steerGoodH2);
        if (h2Availability < minHydrogenSpawnH2)
        {
            return false;
        }

        float score = GetHydrogenotrophySpawnScore(normalizedDir);
        return score >= minHydrogenSpawnScore;
    }

    float GetLocationSpawnMultiplier(bool isSeaLocation)
    {
        if (!planetGenerator.OceanEnabled)
        {
            return 1f;
        }

        float seaWeight = Mathf.Clamp01(seaSpawnPreference);
        float landWeight = 1f - seaWeight;
        float selectedWeight = isSeaLocation ? seaWeight : landWeight;

        // 0.5 means unbiased (multiplier = 1). 1.0 means sea-only, 0.0 means land-only.
        return selectedWeight / 0.5f;
    }

    bool IsSeaLocation(Vector3 direction)
    {
        return planetGenerator != null && planetGenerator.IsOceanAtDirection(direction.normalized);
    }

    float NormalizeResource(ResourceType resourceType, int cellIndex, float goodEnoughScale)
    {
        return NormalizeResource(resourceType, cellIndex, -1, goodEnoughScale);
    }

    float NormalizeResource(ResourceType resourceType, int cellIndex, int habitatOceanLayerIndex, float goodEnoughScale)
    {
        float scale = Mathf.Max(0.0001f, goodEnoughScale);
        float value = habitatOceanLayerIndex >= 0
            ? planetResourceMap.GetResourceForCellLayer(
                resourceType,
                cellIndex,
                habitatOceanLayerIndex,
                PlanetResourceMap.AggregateCompatibilityCallsite.SpawningLifecycle)
            : planetResourceMap.Get(
                resourceType,
                cellIndex,
                PlanetResourceMap.AggregateCompatibilityCallsite.SpawningLifecycle);
        float normalized = Mathf.Clamp01(value / scale);
        return float.IsNaN(normalized) || float.IsInfinity(normalized) ? 0f : normalized;
    }

    public float ComputeLocalHabitatValue(Replicator agent, Vector3 dir, int cellIndex)
    {
        return steeringSystem.ComputeLocalHabitatValue(
            agent,
            dir,
            cellIndex,
            planetResourceMap,
            CreateSteeringSettings());
    }


    float ComputeTemperatureFitness(Replicator agent, float temperature)
    {
        if (agent == null)
            return 0f;

        var settings = new ReplicatorMetabolismSystem.Settings
        {
            TemperatureDormancyFloor = temperatureDormancyFloor
        };
        return ReplicatorMetabolismSystem.ComputeTemperatureEfficiency01(
            temperature,
            agent.optimalTempMin,
            agent.optimalTempMax,
            agent.lethalTempMargin,
            settings);
    }

    float ComputeTemperatureFitnessForRange(float temperature, Vector2 range)
    {
        float min = Mathf.Min(range.x, range.y);
        float max = Mathf.Max(range.x, range.y);
        if (temperature >= min && temperature <= max)
        {
            return 1f;
        }

        float tolerance = Mathf.Max(0.0001f, 0.5f * (max - min));
        float d = temperature < min ? (min - temperature) : (temperature - max);
        return Mathf.Clamp01(1f - (d / tolerance));
    }

    internal void UpdateScentFields(double currentSimulationTimeSeconds)
    {
        using (PredatorScentUpdateMarker.Auto())
        {
            float interval = Mathf.Max(0.01f, scentEmitInterval);
            if (currentSimulationTimeSeconds < nextScentUpdateTime)
            {
                return;
            }

            nextScentUpdateTime = (float)currentSimulationTimeSeconds + interval;

            if (planetResourceMap == null)
            {
                return;
            }

            int resolution = GetSimulationResolution();
            int cellCount = GetSimulationCellCount();
            planetResourceMap.EnsureScentArrays(cellCount);
            populationState.EnsureMatchesAgentCount(agents);
            RebuildPreySpatialBins(resolution, populationState);

            float leakEmit = Mathf.Max(0f, dissolvedOrganicLeakEmitPerSecond) * interval;
            float wasteEmit = Mathf.Max(0f, toxicProteolyticWasteEmitPerSecond) * interval;
            bool hasPredator = false;

            for (int i = 0; i < populationState.Count; i++)
            {
                int cellIndex = PlanetGridIndexing.DirectionToCellIndex(populationState.Position[i].normalized, resolution);
                int layerIndex = ReplicatorPredationSystem.ResolvePredationLayerIndex(
                    planetResourceMap,
                    cellIndex,
                    populationState.CurrentOceanLayerIndex[i]);
                if (populationState.Metabolism[i] == MetabolismType.Predation)
                {
                    hasPredator = true;
                    planetResourceMap.AddScent(ResourceType.ToxicProteolyticWaste, cellIndex, layerIndex, wasteEmit);
                }
                else
                {
                    planetResourceMap.AddScent(ResourceType.DissolvedOrganicLeak, cellIndex, layerIndex, leakEmit);
                }
            }

            if (!hasPredator)
            {
                using (PredatorScentSkipNoPredatorsMarker.Auto())
                {
                    ResetScentDebugState();
                }

                return;
            }

            planetResourceMap.ApplyScentDecayAndDiffuse(interval);
            SampleScentDiagnostics();
        }
    }

    bool HasAnyPredators()
    {
        for (int i = 0; i < populationState.Count; i++)
        {
            if (populationState.Metabolism[i] == MetabolismType.Predation)
            {
                return true;
            }
        }

        return false;
    }

    bool HasPredatorsThisStep()
    {
        if (predatorPresenceCacheStep == simulationStepCount)
        {
            return predatorPresenceCached;
        }

        predatorPresenceCacheStep = simulationStepCount;
        predatorPresenceCached = HasAnyPredators();
        return predatorPresenceCached;
    }

    bool HasAnyActiveSteeringAgents()
    {
        for (int i = 0; i < populationState.Count; i++)
        {
            LocomotionType locomotion = populationState.Locomotion[i];
            if (locomotion == LocomotionType.Amoeboid || locomotion == LocomotionType.Flagellum)
            {
                return true;
            }
        }

        return false;
    }

    bool HasActiveSteeringAgentsThisStep()
    {
        if (activeSteeringPresenceCacheStep == simulationStepCount)
        {
            return activeSteeringPresenceCached;
        }

        activeSteeringPresenceCacheStep = simulationStepCount;
        activeSteeringPresenceCached = HasAnyActiveSteeringAgents();
        return activeSteeringPresenceCached;
    }

    void RebuildPreySpatialBins(int resolution, ReplicatorPopulationState state)
    {
        preyAgentsBySpatialBin.Clear();
        int count = Mathf.Min(agents.Count, state != null ? state.Count : 0);
        for (int i = 0; i < count; i++)
        {
            if (state.Metabolism[i] == MetabolismType.Predation)
            {
                continue;
            }

            int cellIndex = PlanetGridIndexing.DirectionToCellIndex(state.Position[i].normalized, resolution);
            int layerIndex = ReplicatorPredationSystem.ResolvePredationLayerIndex(
                planetResourceMap,
                cellIndex,
                state.CurrentOceanLayerIndex[i]);
            long spatialKey = ReplicatorPredationSystem.BuildSpatialBinKey(cellIndex, layerIndex);
            if (!preyAgentsBySpatialBin.TryGetValue(spatialKey, out List<int> preyIndices))
            {
                preyIndices = new List<int>(4);
                preyAgentsBySpatialBin[spatialKey] = preyIndices;
            }

            preyIndices.Add(i);
        }
    }

    void SampleScentDiagnostics()
    {
        if (planetResourceMap == null || planetResourceMap.dissolvedOrganicLeak == null || planetResourceMap.toxicProteolyticWaste == null)
        {
            avgToxicProteolyticWasteDebug = 0f;
            avgDissolvedOrganicLeakDebug = 0f;
            return;
        }

        float[] dissolvedOrganicLeak = planetResourceMap.dissolvedOrganicLeak;
        float[] toxicProteolyticWaste = planetResourceMap.toxicProteolyticWaste;
        int cellCount = dissolvedOrganicLeak.Length;
        if (cellCount == 0)
        {
            avgToxicProteolyticWasteDebug = 0f;
            avgDissolvedOrganicLeakDebug = 0f;
            return;
        }

        int samples = Mathf.Min(32, cellCount);
        int stride = Mathf.Max(1, cellCount / samples);
        float leakSum = 0f;
        float wasteSum = 0f;
        int sampled = 0;
        for (int cell = 0; cell < cellCount && sampled < samples; cell += stride)
        {
            leakSum += dissolvedOrganicLeak[cell];
            wasteSum += toxicProteolyticWaste[cell];
            sampled++;
        }

        float invSampleCount = sampled > 0 ? 1f / sampled : 0f;
        avgDissolvedOrganicLeakDebug = leakSum * invSampleCount;
        avgToxicProteolyticWasteDebug = wasteSum * invSampleCount;
    }

    bool IsPredator(Replicator agent)
    {
        return agent != null && agent.metabolism == MetabolismType.Predation;
    }

    bool IsMotile(Replicator agent)
    {
        if (agent == null)
        {
            return false;
        }

        return agent.locomotion == LocomotionType.Amoeboid || agent.locomotion == LocomotionType.Flagellum;
    }

    internal void RunPredationPass(float simulationDeltaTime)
    {
        if (planetGenerator == null)
        {
            return;
        }

        if (!HasPredatorsThisStep())
        {
            return;
        }

        int resolution = GetSimulationResolution();
        populationState.EnsureMatchesAgentCount(agents);
        RebuildPreySpatialBins(resolution, populationState);

        ReplicatorPredationSystem.Settings settings = new ReplicatorPredationSystem.Settings
        {
            EnablePredators = enablePredators,
            UseScentPredation = useScentPredation,
            AdjacentLayerSearchDepth = Mathf.Max(0, predatorAdjacentLayerSearchDepth),
            PredatorBiteOrganicC = predatorBiteOrganicC,
            PredatorBiteEnergy = predatorBiteEnergy,
            PredatorAssimilationFraction = predatorAssimilationFraction,
            PredatorAttackCooldownSeconds = predatorAttackCooldownSeconds,
            PredatorEnergyPerC = predatorEnergyPerC,
            MaxOrganicCStore = maxOrganicCStore,
            PredatorKillEnergyThreshold = predatorKillEnergyThreshold,
        };

        predationSystem.RunPredationPass(
            agents,
            populationState,
            settings,
            simulationDeltaTime,
            resolution,
            planetResourceMap,
            preyAgentsBySpatialBin,
            RegisterDeathCause,
            DepositDeathOrganicC,
            DepositPredationOrganicCAtLocation,
            ref predationKillsWindow);
    }

    internal void UpdateRunAndTumbleLocomotion(bool populationStatePrimed, float simulationDeltaTime, double currentSimulationTimeSeconds)
    {
        if (!ShouldRecomputeSteeringThisStep())
        {
            using (SteeringThrottleSkipMarker.Auto())
            {
                return;
            }
        }

        steeringSystem.UpdateRunAndTumbleLocomotion(
            agents,
            populationState,
            planetGenerator,
            planetResourceMap,
            CreateSteeringSettings(),
            simulationDeltaTime,
            (float)currentSimulationTimeSeconds,
            populationStatePrimed,
            ref steeringDebugState);
    }

    bool ShouldRecomputeSteeringThisStep()
    {
        bool scentPredationActive = useScentPredation && planetResourceMap != null && planetResourceMap.enableScentFields;
        bool predatorsForceFullRateSteering = enablePredators && HasPredatorsThisStep() && (scentPredationActive || enableFear);
        bool activeSteeringForceFullRate = HasActiveSteeringAgentsThisStep();
        bool forceFullRateSteering = predatorsForceFullRateSteering || activeSteeringForceFullRate;
        int interval = GetSteeringRecomputeInterval(Mathf.Max(1, runtimeSimulationStepsPerFrame), forceFullRateSteering);
        debugCurrentSteeringRecomputeInterval = interval;
        debugPredatorsForceFullRateSteering = predatorsForceFullRateSteering;
        debugActiveSteeringForceFullRate = activeSteeringForceFullRate;
        debugScentPredationActiveForSteering = scentPredationActive;
        int phase = steeringRecomputeCounter++;
        return interval <= 1 || (phase % interval) == 0;
    }

    static int GetSteeringRecomputeInterval(int stepsPerFrame, bool forceFullRateSteering)
    {
        if (forceFullRateSteering)
        {
            return 1;
        }

        if (stepsPerFrame >= 50)
        {
            return 8;
        }

        if (stepsPerFrame >= 20)
        {
            return 4;
        }

        if (stepsPerFrame >= 5)
        {
            return 2;
        }

        return 1;
    }

    internal bool PreparePopulationStateForLocomotion()
    {
        if (agents.Count == 0)
        {
            return false;
        }

        using (PopulationStatePrepareForLocomotionMarker.Auto())
        {
            populationState.EnsureMatchesAgentCount(agents);
        }

        return true;
    }

    internal void ValidateSessileMovement()
    {
        debugTelemetry.ValidateSessileMovement(
            debugSessileMovement,
            debugSessileMovementWindowSeconds,
            debugSessileMovementEpsilon,
            agents,
            this);
    }


    ReplicatorSteeringSystem.Settings CreateSteeringSettings()
    {
        return new ReplicatorSteeringSystem.Settings
        {
            SteerTempWeight = steerTempWeight,
            SteerFoodWeight = steerFoodWeight,
            UseScentPredation = ShouldProcessPredatorScent(),
            DissolvedOrganicLeakSteerWeight = dissolvedOrganicLeakSteerWeight,
            ToxicProteolyticWasteSteerWeight = toxicProteolyticWasteSteerWeight,
            ScentScoreSaturation = scentScoreSaturation,
            SteerGoodCO2 = steerGoodCO2,
            SteerGoodH2S = steerGoodH2S,
            SteerGoodH2 = steerGoodH2,
            SteerGoodOrganicC = steerGoodOrganicC,
            SteerGoodO2 = steerGoodO2,
            BaseTumbleProbability = baseTumbleProbability,
            MinTumbleProbability = minTumbleProbability,
            MaxTumbleProbability = maxTumbleProbability,
            TumbleDecreaseOnImproving = tumbleDecreaseOnImproving,
            TumbleIncreaseOnWorsening = tumbleIncreaseOnWorsening,
            ActiveMovementMetabolismSuitabilityEnabled = activeMovementMetabolismSuitabilityEnabled,
            MovementSuitabilityMemoryBlend = movementSuitabilityMemoryBlend,
            MovementSuitabilityImprovementThreshold = movementSuitabilityImprovementThreshold,
            MovementSuitabilityWorseningThreshold = movementSuitabilityWorseningThreshold,
            MovementTumbleChanceWhenWorse = movementTumbleChanceWhenWorse,
            MovementTumbleChanceWhenBetter = movementTumbleChanceWhenBetter,
            MovementTumbleChanceNeutral = movementTumbleChanceNeutral,
            AnaerobeO2InhibitionEnabled = anaerobeO2InhibitionEnabled,
            AnaerobeO2ComfortMax = anaerobeO2ComfortMax,
            AnaerobeO2StressMax = anaerobeO2StressMax,
            AnaerobeO2MinEfficiencyMethanogenesis = anaerobeO2MinEfficiencyMethanogenesis,
            AnaerobeO2MinEfficiencyFermentation = anaerobeO2MinEfficiencyFermentation,
            AnaerobeO2MinEfficiencyHydrogenotrophy = anaerobeO2MinEfficiencyHydrogenotrophy,
            AnaerobeO2MinEfficiencySulfurChemosynthesis = anaerobeO2MinEfficiencySulfurChemosynthesis,
            AnaerobeO2InhibitionAffectsHydrogenotrophy = anaerobeO2InhibitionAffectsHydrogenotrophy,
            AnaerobeO2InhibitionAffectsSulfurChemosynthesis = anaerobeO2InhibitionAffectsSulfurChemosynthesis,
            AnaerobeO2InhibitionAffectsFermentation = anaerobeO2InhibitionAffectsFermentation,
            AnaerobeO2InhibitionAffectsMethanogenesis = anaerobeO2InhibitionAffectsMethanogenesis,
            FlagellumTurnAngleMax = flagellumTurnAngleMax,
            AmoeboidTurnAngleMax = amoeboidTurnAngleMax,
            AmoeboidRunNoiseStrength = amoeboidRunNoiseStrength,
            FlagellumSenseInterval = flagellumSenseInterval,
            AmoeboidSenseInterval = amoeboidSenseInterval,
            FlagellumSenseIntervalJitter = flagellumSenseIntervalJitter,
            AmoeboidSenseIntervalJitter = amoeboidSenseIntervalJitter,
            EnableRunAndTumbleDebug = enableRunAndTumbleDebug,
            RunAndTumbleDebugWindowSeconds = runAndTumbleDebugWindowSeconds
        };
    }

    internal void UpdateLifecycle(float simulationDeltaTime)
    {
        int resolution = GetSimulationResolution();
        lifecycleSystem.UpdateLifecycle(
            agents,
            populationState,
            simulationDeltaTime,
            reproductionRate,
            enableCarbonLimitedDivision,
            divisionEnergyCost,
            replicationEnergyCost,
            divisionBiomassMultiple,
            divisionCarbonSplitToChild,
            maxOrganicCStore,
            resolution,
            (dir, cellIndex) => planetResourceMap.GetTemperature(dir, cellIndex),
            CalculateAgentColor,
            SpawnAgentFromPopulation,
            DepositDeathOrganicC,
            RegisterDeathCause,
            CanAttemptReplicationInCurrentHabitat,
            out averageOrganicCStore,
            out divisionEligibleAgentCount);
    }


    internal void TickMetabolism(float simulationDeltaTime)
    {
        float tick = Mathf.Max(0.01f, metabolismTickSeconds);
        metabolismTickTimer += simulationDeltaTime;

        while (metabolismTickTimer >= tick)
        {
            metabolismTickTimer -= tick;
            MetabolismTick(tick);
        }
    }

    void MetabolismTick(float dtTick)
    {
        var settings = new ReplicatorMetabolismSystem.Settings
        {
            BasalEnergyCostPerSecond = basalEnergyCostPerSecond,
            EnergyForFullSpeed = energyForFullSpeed,
            AerobicO2PerC = aerobicO2PerC,
            AerobicEnergyPerC = aerobicEnergyPerC,
            MaxOrganicCStore = maxOrganicCStore,
            PhotosynthesisCo2PerTickAtFullInsolation = photosynthesisCo2PerTickAtFullInsolation,
            PhotosynthesisEnergyPerCo2 = photosynthesisEnergyPerCo2,
            PhotosynthStoreFraction = photosynthStoreFraction,
            NightRespirationCPerTick = nightRespirationCPerTick,
            PhotosynthDarkAnoxicEnabled = photosynthDarkAnoxicEnabled,
            PhotosynthDarkAnoxicOrganicCUseRate = photosynthDarkAnoxicOrganicCUseRate,
            PhotosynthDarkAnoxicEnergyYieldMultiplier = photosynthDarkAnoxicEnergyYieldMultiplier,
            PhotosynthDarkAnoxicMaxFractionOfBaseMaintenanceCovered = photosynthDarkAnoxicMaxFractionOfBaseMaintenanceCovered,
            PhotosynthDarkAnoxicStressMultiplier = photosynthDarkAnoxicStressMultiplier,
            PhotosynthDarkAnoxicCanReplicate = photosynthDarkAnoxicCanReplicate,
            PhotosynthDarkAnoxicCO2ReleaseFraction = photosynthDarkAnoxicCO2ReleaseFraction,
            PhotosynthDarkAnoxicH2ReleaseFraction = photosynthDarkAnoxicH2ReleaseFraction,
            PhotosynthDarkAnoxicOrganicLeakFraction = photosynthDarkAnoxicOrganicLeakFraction,
            SaproCPerTick = saproCPerTick,
            SaproAssimilationFraction = saproAssimilationFraction,
            SaproRespireStoreCPerTick = saproRespireStoreCPerTick,
            HydrogenotrophyCO2PerTick = hydrogenotrophyCO2PerTick,
            HydrogenotrophyH2PerTick = hydrogenotrophyH2PerTick,
            HydrogenotrophyEnergyPerTick = hydrogenotrophyEnergyPerTick,
            HydrogenotrophyStoreFraction = hydrogenotrophyStoreFraction,
            FermentationOrganicCPerTick = fermentationOrganicCPerTick,
            FermentationEnergyPerTick = fermentationEnergyPerTick,
            FermentationAssimilationFraction = fermentationAssimilationFraction,
            MethanogenesisCO2PerTick = methanogenesisCO2PerTick,
            MethanogenesisH2PerTick = methanogenesisH2PerTick,
            MethanogenesisEnergyPerTick = methanogenesisEnergyPerTick,
            MethanogenesisAssimilationFraction = methanogenesisAssimilationFraction,
            MethanotrophyCH4PerTick = methanotrophyCH4PerTick,
            MethanotrophyO2PerTick = methanotrophyO2PerTick,
            MethanotrophyEnergyPerTick = methanotrophyEnergyPerTick,
            MethanotrophyAssimilationFraction = methanotrophyAssimilationFraction,
            ChemosynthesisCo2NeedPerTick = chemosynthesisCo2NeedPerTick,
            ChemosynthesisH2sNeedPerTick = chemosynthesisH2sNeedPerTick,
            ChemosynthesisEnergyPerTick = chemosynthesisEnergyPerTick,
            ChemosynthStoreFraction = chemosynthStoreFraction,
            ChemoRespirationCPerTick = chemoRespirationCPerTick,
            PredatorBasalCostMultiplier = predatorBasalCostMultiplier,
            PredatorMoveSpeedMultiplier = predatorMoveSpeedMultiplier,
            AnaerobeO2InhibitionEnabled = anaerobeO2InhibitionEnabled,
            AnaerobeO2ComfortMax = anaerobeO2ComfortMax,
            AnaerobeO2StressMax = anaerobeO2StressMax,
            AnaerobeO2MinEfficiencyMethanogenesis = anaerobeO2MinEfficiencyMethanogenesis,
            AnaerobeO2MinEfficiencyFermentation = anaerobeO2MinEfficiencyFermentation,
            AnaerobeO2MinEfficiencyHydrogenotrophy = anaerobeO2MinEfficiencyHydrogenotrophy,
            AnaerobeO2MinEfficiencySulfurChemosynthesis = anaerobeO2MinEfficiencySulfurChemosynthesis,
            AnaerobeO2ReplicationMinEfficiency = anaerobeO2ReplicationMinEfficiency,
            AnaerobeO2DirectDamageEnabled = anaerobeO2DirectDamageEnabled,
            AnaerobeO2DirectDamageThreshold = anaerobeO2DirectDamageThreshold,
            AnaerobeO2DirectDeathSeconds = anaerobeO2DirectDeathSeconds,
            AnaerobeO2StressSpeedMultiplier = anaerobeO2StressSpeedMultiplier,
            AnaerobeO2InhibitionAffectsHydrogenotrophy = anaerobeO2InhibitionAffectsHydrogenotrophy,
            AnaerobeO2InhibitionAffectsSulfurChemosynthesis = anaerobeO2InhibitionAffectsSulfurChemosynthesis,
            AnaerobeO2InhibitionAffectsFermentation = anaerobeO2InhibitionAffectsFermentation,
            AnaerobeO2InhibitionAffectsMethanogenesis = anaerobeO2InhibitionAffectsMethanogenesis,
            TemperatureDormancyFloor = temperatureDormancyFloor,
            TemperatureReplicationMinEfficiency = temperatureReplicationMinEfficiency,
            TemperatureDirectDamageEnabled = temperatureDirectDamageEnabled,
            ExtremeColdDeathTempKelvin = extremeColdDeathTempKelvin,
            ExtremeHeatDeathTempKelvin = extremeHeatDeathTempKelvin,
            HeatDamageStartTempKelvin = heatDamageStartTempKelvin,
            ColdDamageStartTempKelvin = coldDamageStartTempKelvin,
            MinSpeedFactor = minSpeedFactor
        };

        metabolismSystem.MetabolismTick(
            agents,
            populationState,
            planetGenerator,
            planetResourceMap,
            settings,
            dtTick,
            ResolveEnergyDeathCauseAtIndex,
            DepositDeathOrganicC,
            RegisterDeathCause,
            out ReplicatorMetabolismSystem.DebugSnapshot debugSnapshot);

        debugChemoTempSum = debugSnapshot.ChemoTempSum;
        debugHydrogenTempSum = debugSnapshot.HydrogenTempSum;
        debugPhotoTempSum = debugSnapshot.PhotoTempSum;
        debugSaproTempSum = debugSnapshot.SaproTempSum;
        debugChemoTempCount = debugSnapshot.ChemoTempCount;
        debugHydrogenTempCount = debugSnapshot.HydrogenTempCount;
        debugPhotoTempCount = debugSnapshot.PhotoTempCount;
        debugSaproTempCount = debugSnapshot.SaproTempCount;
        debugChemoStressedCount = debugSnapshot.ChemoStressedCount;
        debugHydrogenStressedCount = debugSnapshot.HydrogenStressedCount;
        debugPhotoStressedCount = debugSnapshot.PhotoStressedCount;
        debugSaproStressedCount = debugSnapshot.SaproStressedCount;
        debugPhotosynthLightModeCount = debugSnapshot.PhotosynthLightModeCount;
        debugPhotosynthDarkAerobicModeCount = debugSnapshot.PhotosynthDarkAerobicModeCount;
        debugPhotosynthDarkAnoxicFallbackModeCount = debugSnapshot.PhotosynthDarkAnoxicFallbackModeCount;
        float fallbackCount = Mathf.Max(1, debugSnapshot.PhotosynthDarkAnoxicFallbackModeCount);
        debugPhotosynthDarkAnoxicOrganicCConsumedPerTick = debugSnapshot.PhotosynthDarkAnoxicOrganicCConsumed / fallbackCount;
        debugPhotosynthDarkAnoxicEnergyGeneratedPerTick = debugSnapshot.PhotosynthDarkAnoxicEnergyGenerated / fallbackCount;
        debugPhotosynthDarkAnoxicCO2ReleasedPerTick = debugSnapshot.PhotosynthDarkAnoxicCO2Released / fallbackCount;
        debugPhotosynthDarkAnoxicH2ReleasedPerTick = debugSnapshot.PhotosynthDarkAnoxicH2Released / fallbackCount;
        debugAnaerobeO2InhibitedCount = debugSnapshot.AnaerobeO2InhibitedCount;
        debugAnaerobeO2DirectDamageCount = debugSnapshot.AnaerobeO2DirectDamageCount;
        debugAnaerobeO2KilledCount = debugSnapshot.AnaerobeO2KilledCount;
        debugAnaerobeO2AverageInhibition = debugSnapshot.AnaerobeO2InhibitedCount > 0
            ? debugSnapshot.AnaerobeO2InhibitionSum / debugSnapshot.AnaerobeO2InhibitedCount
            : 0f;
        debugAnaerobeO2StressedAverageLocalO2 = debugSnapshot.AnaerobeO2InhibitedCount > 0
            ? debugSnapshot.AnaerobeO2StressedLocalO2Sum / debugSnapshot.AnaerobeO2InhibitedCount
            : 0f;
        debugAverageTemperatureEfficiency = debugSnapshot.TemperatureEfficiencyCount > 0
            ? debugSnapshot.TemperatureEfficiencySum / debugSnapshot.TemperatureEfficiencyCount
            : 0f;
        debugTemperatureLimitedCount = debugSnapshot.TemperatureLimitedCount;
        debugTemperatureHeatDamageCount = debugSnapshot.TemperatureHeatDamageCount;
        debugTemperatureColdDormantCount = debugSnapshot.TemperatureColdDormantCount;
    }




    void DepositPredationOrganicCAtLocation(Replicator agent, float amount)
    {
        if (planetResourceMap == null || planetGenerator == null)
        {
            return;
        }

        float depositAmount = Mathf.Max(0f, amount);
        if (depositAmount <= 0f)
        {
            return;
        }

        int cellIndex = DirectionToSimulationCellIndex(agent.position.normalized);
        DepositOrganicCAtAgentLocation(agent, cellIndex, depositAmount);
    }

    void DepositDeathOrganicC(Replicator agent)
    {
        if (planetResourceMap == null || planetGenerator == null)
        {
            return;
        }

        float stored = Mathf.Max(0f, agent.organicCStore);
        if (stored <= 0f)
        {
            return;
        }

        int cellIndex = DirectionToSimulationCellIndex(agent.position.normalized);
        float depositAmount = stored;

        if (depositAmount > 0f)
        {
            DepositOrganicCAtAgentLocation(agent, cellIndex, depositAmount);
        }
    }

    // Marine-snow compatibility bridge:
    // - For ocean agents with valid layer data, inject dead/leaked OrganicC into that specific layer.
    // - If current layer is invalid, clamp preferred layer when available for ocean-local deposition.
    // - PlanetResourceMap marine snow then settles it layer-by-layer over time.
    // - If no valid layer is available (land/invalid), preserve prior aggregate Add() behavior.
    void DepositOrganicCAtAgentLocation(Replicator agent, int cellIndex, float amount)
    {
        float depositAmount = Mathf.Max(0f, amount);
        if (depositAmount <= 0f || cellIndex < 0)
        {
            return;
        }

        if (planetResourceMap.TryResolveLayeredOceanWriteLayer(
                cellIndex,
                agent.currentOceanLayerIndex,
                agent.preferredOceanLayerIndex,
                out int resolvedLayer))
        {
            planetResourceMap.AddResourceForCellLayer(
                ResourceType.OrganicC,
                cellIndex,
                resolvedLayer,
                depositAmount,
                PlanetResourceMap.AggregateCompatibilityCallsite.SpawningLifecycle);
            return;
        }

        // Compatibility fallback remains for land/non-ocean contexts and truly invalid cell/layer state.
        planetResourceMap.Add(
            ResourceType.OrganicC,
            cellIndex,
            depositAmount,
            PlanetResourceMap.AggregateCompatibilityCallsite.SpawningLifecycle);
    }

    internal void RunMovementJob(bool populationStatePrimed, float simulationDeltaTime, double currentSimulationTimeSeconds)
    {
        ReplicatorMovementSystem.Settings settings = new ReplicatorMovementSystem.Settings
        {
            MoveSpeed = moveSpeed,
            TurnSpeed = turnSpeed,
            AmoeboidTurnRate = amoeboidTurnRate,
            AmoeboidMoveSpeedMultiplier = amoeboidMoveSpeedMultiplier,
            FlagellumTurnRate = flagellumTurnRate,
            FlagellumMoveSpeedMultiplier = flagellumMoveSpeedMultiplier,
            FlagellumDriftSuppression = flagellumDriftSuppression,
            AnchoredDriftMultiplier = 0.1f,
            MinSpeedFactor = minSpeedFactor
        };

        movementSystem.RunMovementJob(
            agents,
            populationState,
            settings,
            planetGenerator,
            planetResourceMap,
            simulationDeltaTime,
            (float)currentSimulationTimeSeconds,
            populationStatePrimed);
    }

    void Reset()
    {
        if (planetGenerator == null)
        {
            planetGenerator = FindFirstObjectByType<PlanetGenerator>();
        }

        ResolvePlanetResourceMapReference();
    }

    void OnDestroy()
    {
        simulationPipeline?.ReleaseGeodesicEnvironment();
        geodesicBiology?.ReleasePassiveMovementStorage();
        populationState.Dispose();
        movementSystem.Dispose();
    }

    bool CanAttemptReplicationInCurrentHabitat(Replicator parent)
    {
        return CanAttemptReplicationInCurrentHabitat(parent, recordAttempt: true);
    }

    bool CanAttemptReplicationInCurrentHabitat(Replicator parent, bool recordAttempt)
    {
        if (parent == null)
        {
            return false;
        }

        bool isOcean = IsSeaLocation(parent.currentDirection);
        if (recordAttempt)
        {
            RecordReplicationHabitatAttempt(parent, isOcean);
        }
        if (parent.traits.replicateOnlyInSea && !isOcean)
        {
            RecordReplicationHabitatBlocked(parent);
            return false;
        }

        return true;
    }

    void RecordReplicationHabitatAttempt(Replicator parent, bool isOcean)
    {
        if (replicationHabitatTelemetry == null)
        {
            replicationHabitatTelemetry = new ReplicationHabitatTelemetry();
        }

        if (isOcean)
        {
            replicationHabitatTelemetry.OceanAttempts++;
        }
        else
        {
            replicationHabitatTelemetry.SurfaceAttempts++;
        }
    }

    void RecordReplicationHabitatBlocked(Replicator parent)
    {
        if (replicationHabitatTelemetry == null)
        {
            replicationHabitatTelemetry = new ReplicationHabitatTelemetry();
        }

        replicationHabitatTelemetry.BlockedByHabitat++;
        replicationHabitatTelemetry.SurfaceRejected++;
        replicationHabitatTelemetry.RepresentativeParentCell = DirectionToSimulationCellIndex(parent.currentDirection.normalized);
        replicationHabitatTelemetry.RepresentativeParentMetabolism = parent.metabolism;

        if (debugVentPlumeDiagnostics)
        {
            Debug.Log($"[ReplicationHabitatBlocked] blockedByHabitat={replicationHabitatTelemetry.BlockedByHabitat} cell={replicationHabitatTelemetry.RepresentativeParentCell} metabolism={parent.metabolism} currentLayer={parent.currentOceanLayerIndex} preferredLayer={parent.preferredOceanLayerIndex} replicateOnlyInSea={parent.traits.replicateOnlyInSea}");
        }
    }

    bool SpawnAgentFromPopulation(Replicator parent, out Replicator childAgent)
    {
        childAgent = null;

        if (agents.Count >= maxPopulation) return false;

        if (!CanAttemptReplicationInCurrentHabitat(parent, recordAttempt: false))
        {
            return false;
        }

        Vector3 randomDir = parent.currentDirection + UnityEngine.Random.insideUnitSphere * spawnSpread;
        randomDir = randomDir.normalized;

        MetabolismType childMetabolism = parent.metabolism;
        if (UnityEngine.Random.value < Mathf.Clamp01(metabolismMutationChance))
        {
            if (parent.metabolism == MetabolismType.Hydrogenotrophy)
            {
                if (planetGenerator != null
                    && planetGenerator.PhotosynthesisUnlocked
                    && IsInsolatedLocation(parent.currentDirection)
                    && UnityEngine.Random.value < Mathf.Clamp01(hydrogenToPhotosynthesisMutationChance))
                {
                    TrySetGatedMetabolism(parent, MetabolismType.Photosynthesis, ref childMetabolism);
                }
                else if (UnityEngine.Random.value < Mathf.Clamp01(hydrogenToSulfurMutationChance))
                {
                    TrySetGatedMetabolism(parent, MetabolismType.SulfurChemosynthesis, ref childMetabolism);
                }
                else if (UnityEngine.Random.value < Mathf.Clamp01(hydrogenToFermentationMutationChance))
                {
                    TrySetGatedMetabolism(parent, MetabolismType.Fermentation, ref childMetabolism);
                }
            }
            else if (parent.metabolism == MetabolismType.Fermentation
                && UnityEngine.Random.value < Mathf.Clamp01(fermentationToMethanogenesisMutationChance))
            {
                TrySetGatedMetabolism(parent, MetabolismType.Methanogenesis, ref childMetabolism);
            }
            else if (allowReverseMetabolismMutation)
            {
                TrySetGatedMetabolism(parent, MetabolismType.Hydrogenotrophy, ref childMetabolism);
            }
        }

        bool methanotrophyUnlockedByLocalOxygen = false;
        if (childMetabolism != MetabolismType.Methanotrophy
            && parent.metabolism == MetabolismType.Hydrogenotrophy
            && UnityEngine.Random.value < Mathf.Clamp01(hydrogenToMethanotrophyMutationChance)
            && CanMutateToMethanotrophy(parent, out methanotrophyUnlockedByLocalOxygen))
        {
            TrySetGatedMetabolism(parent, MetabolismType.Methanotrophy, ref childMetabolism);
        }

        bool saprotrophyUnlockedByLocalOxygen = false;
        if (childMetabolism != MetabolismType.Saprotrophy
            && childMetabolism != MetabolismType.Predation
            && UnityEngine.Random.value < Mathf.Clamp01(parent.metabolism == MetabolismType.Hydrogenotrophy ? hydrogenToSaprotrophyMutationChance : saprotrophyMutationChance)
            && CanMutateToSaprotrophy(parent, out saprotrophyUnlockedByLocalOxygen))
        {
            TrySetGatedMetabolism(parent, MetabolismType.Saprotrophy, ref childMetabolism);
        }

        if (enablePredators
            && childMetabolism == MetabolismType.Saprotrophy
            && parent.metabolism == MetabolismType.Saprotrophy
            && UnityEngine.Random.value < Mathf.Clamp01(predatorMutationChance))
        {
            RecordMetabolismGateAttempt(MetabolismType.Predation);
            if (CanMutateToPredation(parent))
            {
                childMetabolism = MetabolismType.Predation;
                RecordMetabolismGateAllowed(MetabolismType.Predation);
            }
            else
            {
                RecordMetabolismGateBlocked(MetabolismType.Predation, MetabolismMutationGateBlockReason.PredationGateFailed);
            }
        }

        LocomotionType childLocomotion = ResolveInheritedLocomotion(parent);
        float childLocomotionSkill = ResolveInheritedLocomotionSkill(parent);

        // Reproduction should happen at/near the parent's current habitat.
        // `spawnOnlyInSea` is intended for initial/spontaneous seeding, while
        // `replicateOnlyInSea` controls whether a parent is allowed to divide on land.
        bool spawned = SpawnAgentAtDirection(randomDir, parent.traits, parent, childMetabolism, childLocomotion, childLocomotionSkill, out childAgent, enforceSpawnOnlyInSeaTrait: false);
        if (!spawned || !debugVentPlumeDiagnostics)
        {
            return spawned;
        }

        float globalO2 = planetResourceMap != null ? Mathf.Max(0f, planetResourceMap.debugGlobalO2) : 0f;
        if (globalO2 >= minGlobalO2)
        {
            return true;
        }

        if (childMetabolism == MetabolismType.Saprotrophy && saprotrophyUnlockedByLocalOxygen)
        {
            Debug.Log($"[LocalO2Spawn] Saprotrophy spawn allowed by local O2 at cell-layer habitat despite low global O2 ({globalO2:0.0000} < {minGlobalO2:0.0000}).");
        }
        else if (childMetabolism == MetabolismType.Methanotrophy && methanotrophyUnlockedByLocalOxygen)
        {
            Debug.Log($"[LocalO2Spawn] Methanotrophy spawn allowed by local O2 at cell-layer habitat despite low global O2 ({globalO2:0.0000} < {minGlobalO2:0.0000}).");
        }

        return true;
    }

    bool IsSaprotrophyUnlocked()
    {
        return planetGenerator != null && planetGenerator.SaprotrophyUnlocked;
    }

    void TrySetGatedMetabolism(Replicator parent, MetabolismType targetMetabolism, ref MetabolismType childMetabolism)
    {
        RecordMetabolismGateAttempt(targetMetabolism);
        if (PassesMetabolismMutationGate(parent, targetMetabolism, out MetabolismMutationGateBlockReason blockReason))
        {
            childMetabolism = targetMetabolism;
            RecordMetabolismGateAllowed(targetMetabolism);
        }
        else
        {
            RecordMetabolismGateBlocked(targetMetabolism, blockReason);
        }
    }

    bool PassesMetabolismMutationGate(Replicator parent, MetabolismType targetMetabolism, out MetabolismMutationGateBlockReason blockReason)
    {
        blockReason = MetabolismMutationGateBlockReason.None;
        if (parent == null || planetResourceMap == null)
        {
            blockReason = MetabolismMutationGateBlockReason.UnsupportedTransition;
            return false;
        }

        if (!GetMutationGateRequirements(targetMetabolism, out MetabolismMutationGateRequirements requirements))
        {
            blockReason = targetMetabolism == MetabolismType.Predation
                ? MetabolismMutationGateBlockReason.PredationGateUnavailable
                : MetabolismMutationGateBlockReason.UnsupportedTransition;
            return false;
        }

        if (!requirements.HasReactionDefinition)
        {
            blockReason = MetabolismMutationGateBlockReason.MissingReactionDefinition;
            return false;
        }

        int cellIndex = DirectionToSimulationCellIndex(parent.currentDirection.normalized);
        if (cellIndex < 0)
        {
            blockReason = MetabolismMutationGateBlockReason.UnsupportedTransition;
            return false;
        }

        int layerIndex = ResolveMutationGateLayer(parent, targetMetabolism, cellIndex);
        if (requirements.RequiredResources != null)
        {
            for (int i = 0; i < requirements.RequiredResources.Length; i++)
            {
                ResourceType resource = requirements.RequiredResources[i];
                if (resource == ResourceType.OrganicC && requirements.RequiresOrganicCStoreFallback && HasSufficientInheritedOrganicCStore(parent))
                {
                    continue;
                }

                if (!HasRequiredLocalResource(resource, cellIndex, layerIndex))
                {
                    blockReason = GetMissingResourceBlockReason(resource);
                    return false;
                }
            }
        }

        if (requirements.RequiresLight && GetLocalMutationGateLight(parent.currentDirection.normalized, cellIndex, layerIndex) < Mathf.Max(0f, mutationGateMinLight))
        {
            blockReason = MetabolismMutationGateBlockReason.MissingLight;
            return false;
        }

        if (requirements.RequiresLowO2)
        {
            float localO2 = GetLocalHabitatResource(ResourceType.O2, cellIndex, layerIndex, parent.preferredOceanLayerIndex);
            if (localO2 > GetAreaNormalizedLocalThreshold(mutationGateMaxO2ForAnaerobes))
            {
                blockReason = MetabolismMutationGateBlockReason.TooMuchO2;
                return false;
            }
        }

        return true;
    }

    void RecordMetabolismGateAttempt(MetabolismType target)
    {
        EnsureMetabolismMutationGateTelemetry();
        metabolismMutationGateTelemetry.TotalAttempts++;
        IncrementTelemetryCounter(metabolismMutationGateTelemetry.AttemptsByTarget, (int)target);
    }

    void RecordMetabolismGateAllowed(MetabolismType target)
    {
        EnsureMetabolismMutationGateTelemetry();
        metabolismMutationGateTelemetry.Allowed++;
        IncrementTelemetryCounter(metabolismMutationGateTelemetry.AllowedByTarget, (int)target);
    }

    void RecordMetabolismGateBlocked(MetabolismType target, MetabolismMutationGateBlockReason reason)
    {
        EnsureMetabolismMutationGateTelemetry();
        metabolismMutationGateTelemetry.Blocked++;
        IncrementTelemetryCounter(metabolismMutationGateTelemetry.BlockedByTarget, (int)target);
        IncrementTelemetryCounter(metabolismMutationGateTelemetry.BlockedByReason, (int)reason);
        IncrementTelemetryCounter(metabolismMutationGateTelemetry.BlockedByTargetAndReason, GetMutationGatePairIndex(target, reason));
        RefreshTopMetabolismMutationGateCounters();
    }

    void EnsureMetabolismMutationGateTelemetry()
    {
        if (metabolismMutationGateTelemetry == null)
        {
            metabolismMutationGateTelemetry = new MetabolismMutationGateTelemetry();
        }

        int metabolismCount = MetabolismTypeCount;
        int reasonCount = MutationGateBlockReasonCount;
        EnsureTelemetryArray(ref metabolismMutationGateTelemetry.AttemptsByTarget, metabolismCount);
        EnsureTelemetryArray(ref metabolismMutationGateTelemetry.AllowedByTarget, metabolismCount);
        EnsureTelemetryArray(ref metabolismMutationGateTelemetry.BlockedByTarget, metabolismCount);
        EnsureTelemetryArray(ref metabolismMutationGateTelemetry.BlockedByReason, reasonCount);
        EnsureTelemetryArray(ref metabolismMutationGateTelemetry.BlockedByTargetAndReason, metabolismCount * reasonCount);
    }

    [ContextMenu("Reset Metabolism Mutation Gate Telemetry")]
    void ResetMetabolismMutationGateTelemetry()
    {
        metabolismMutationGateTelemetry = new MetabolismMutationGateTelemetry();
        topBlockedMutationGateTarget = default;
        topBlockedMutationGateTargetCount = 0;
        topMutationGateBlockReason = MetabolismMutationGateBlockReason.None;
        topMutationGateBlockReasonCount = 0;
        topBlockedMutationGatePairTarget = default;
        topBlockedMutationGatePairReason = MetabolismMutationGateBlockReason.None;
        topBlockedMutationGatePairCount = 0;
        EnsureMetabolismMutationGateTelemetry();
    }

    void RefreshTopMetabolismMutationGateCounters()
    {
        EnsureMetabolismMutationGateTelemetry();
        topBlockedMutationGateTargetCount = GetTopTelemetryCounter(metabolismMutationGateTelemetry.BlockedByTarget, out int targetIndex);
        topBlockedMutationGateTarget = Enum.IsDefined(typeof(MetabolismType), targetIndex) ? (MetabolismType)targetIndex : default;
        topMutationGateBlockReasonCount = GetTopTelemetryCounter(metabolismMutationGateTelemetry.BlockedByReason, out int reasonIndex);
        topMutationGateBlockReason = Enum.IsDefined(typeof(MetabolismMutationGateBlockReason), reasonIndex) ? (MetabolismMutationGateBlockReason)reasonIndex : MetabolismMutationGateBlockReason.None;

        topBlockedMutationGatePairCount = GetTopTelemetryCounter(metabolismMutationGateTelemetry.BlockedByTargetAndReason, out int pairIndex);
        DecodeMutationGatePairIndex(pairIndex, out topBlockedMutationGatePairTarget, out topBlockedMutationGatePairReason);
    }

    int GetMutationGatePairIndex(MetabolismType target, MetabolismMutationGateBlockReason reason)
    {
        int reasonCount = MutationGateBlockReasonCount;
        return ((int)target * reasonCount) + (int)reason;
    }

    void DecodeMutationGatePairIndex(int pairIndex, out MetabolismType target, out MetabolismMutationGateBlockReason reason)
    {
        int reasonCount = MutationGateBlockReasonCount;
        int targetIndex = reasonCount > 0 ? pairIndex / reasonCount : 0;
        int reasonIndex = reasonCount > 0 ? pairIndex % reasonCount : 0;
        target = Enum.IsDefined(typeof(MetabolismType), targetIndex) ? (MetabolismType)targetIndex : default;
        reason = Enum.IsDefined(typeof(MetabolismMutationGateBlockReason), reasonIndex) ? (MetabolismMutationGateBlockReason)reasonIndex : MetabolismMutationGateBlockReason.None;
    }

    static void EnsureTelemetryArray(ref int[] values, int length)
    {
        if (values == null || values.Length != length)
        {
            values = new int[length];
        }
    }

    static void IncrementTelemetryCounter(int[] values, int index)
    {
        if (values != null && index >= 0 && index < values.Length)
        {
            values[index]++;
        }
    }

    static int GetTopTelemetryCounter(int[] values, out int index)
    {
        index = 0;
        int top = 0;
        if (values == null)
        {
            return 0;
        }

        for (int i = 0; i < values.Length; i++)
        {
            if (values[i] > top)
            {
                top = values[i];
                index = i;
            }
        }

        return top;
    }

    static MetabolismMutationGateBlockReason GetMissingResourceBlockReason(ResourceType resource)
    {
        switch (resource)
        {
            case ResourceType.H2S: return MetabolismMutationGateBlockReason.MissingH2S;
            case ResourceType.CO2: return MetabolismMutationGateBlockReason.MissingCO2;
            case ResourceType.H2: return MetabolismMutationGateBlockReason.MissingH2;
            case ResourceType.OrganicC: return MetabolismMutationGateBlockReason.MissingOrganicC;
            case ResourceType.O2: return MetabolismMutationGateBlockReason.MissingO2;
            case ResourceType.CH4: return MetabolismMutationGateBlockReason.MissingCH4;
            default: return MetabolismMutationGateBlockReason.UnsupportedTransition;
        }
    }

    bool GetMutationGateRequirements(MetabolismType targetMetabolism, out MetabolismMutationGateRequirements requirements)
    {
        TryGetReactionDerivedMutationGateRequirements(targetMetabolism, out requirements);

        switch (targetMetabolism)
        {
            case MetabolismType.SulfurChemosynthesis:
                requirements.RequiredResources = new[] { ResourceType.H2S, ResourceType.CO2 };
                requirements.RequiresLight = false;
                requirements.RequiresLowO2 = false;
                requirements.HasReactionDefinition = true;
                requirements.Notes = "Explicit productive-input overlay; mutation gate ignores outputs.";
                return true;
            case MetabolismType.Fermentation:
                requirements.RequiredResources = new[] { ResourceType.OrganicC };
                requirements.RequiresLight = false;
                requirements.RequiresLowO2 = false;
                requirements.RequiresOrganicCStoreFallback = true;
                requirements.HasReactionDefinition = true;
                requirements.Notes = "OrganicC can be local detritus or inherited stored carbon.";
                return true;
            case MetabolismType.Methanogenesis:
                requirements.RequiredResources = new[] { ResourceType.CO2, ResourceType.H2 };
                requirements.RequiresLight = false;
                requirements.RequiresLowO2 = true;
                requirements.HasReactionDefinition = true;
                requirements.Notes = "Anaerobic overlay prevents high-O2 methanogenesis mutation.";
                return true;
            case MetabolismType.Photosynthesis:
                requirements.RequiredResources = new[] { ResourceType.CO2 };
                requirements.RequiresLight = true;
                requirements.RequiresLowO2 = false;
                requirements.HasReactionDefinition = true;
                requirements.Notes = "Light-reaction overlay prevents dark-maintenance O2 from becoming a mutation input.";
                return true;
            case MetabolismType.Methanotrophy:
                requirements.RequiredResources = new[] { ResourceType.CH4, ResourceType.O2 };
                requirements.RequiresLight = false;
                requirements.RequiresLowO2 = false;
                requirements.HasReactionDefinition = true;
                return true;
            case MetabolismType.Saprotrophy:
                requirements.RequiredResources = new[] { ResourceType.OrganicC, ResourceType.O2 };
                requirements.RequiresLight = false;
                requirements.RequiresLowO2 = false;
                requirements.HasReactionDefinition = true;
                return true;
            case MetabolismType.Hydrogenotrophy:
                requirements.RequiredResources = new[] { ResourceType.H2, ResourceType.CO2 };
                requirements.RequiresLight = false;
                requirements.RequiresLowO2 = false;
                requirements.HasReactionDefinition = true;
                return true;
            case MetabolismType.Predation:
                // TODO: add prey-density gating when a cheap local prey/population density field is available.
                requirements = default;
                return false;
            default:
                return requirements.RequiredResources != null;
        }
    }

    bool TryGetReactionDerivedMutationGateRequirements(MetabolismType targetMetabolism, out MetabolismMutationGateRequirements requirements)
    {
        requirements = default;
        if (!ReactionDefinitionRegistry.TryGetPackage(targetMetabolism, out ReactionPackageDefinition package)
            || package.OrderedReactions == null
            || package.OrderedReactions.Length == 0)
        {
            return false;
        }

        ReactionDefinition productiveReaction = package.OrderedReactions[0];
        var resources = new List<ResourceType>();
        if (productiveReaction.Inputs != null)
        {
            for (int i = 0; i < productiveReaction.Inputs.Length; i++)
            {
                ResourceType resource = productiveReaction.Inputs[i].Resource;
                if (!resources.Contains(resource))
                {
                    resources.Add(resource);
                }
            }
        }

        requirements.RequiredResources = resources.ToArray();
        requirements.RequiresLight = (productiveReaction.ModifierFlags & ReactionModifierFlags.RequiresLight) != 0;
        requirements.HasReactionDefinition = true;
        requirements.Notes = "Derived from first productive reaction input list.";
        return requirements.RequiredResources.Length > 0 || requirements.RequiresLight;
    }

    bool HasRequiredLocalResource(ResourceType resource, int cellIndex, int layerIndex)
    {
        float threshold = GetMutationGateResourceThreshold(resource);
        if (threshold <= 0f)
        {
            return true;
        }

        return GetLocalHabitatResource(resource, cellIndex, layerIndex) >= GetAreaNormalizedLocalThreshold(threshold);
    }

    float GetMutationGateResourceThreshold(ResourceType resource)
    {
        switch (resource)
        {
            case ResourceType.H2S: return mutationGateMinH2S;
            case ResourceType.CO2: return mutationGateMinCO2;
            case ResourceType.H2: return mutationGateMinH2;
            case ResourceType.O2: return mutationGateMinO2ForAerobes;
            case ResourceType.OrganicC: return mutationGateMinOrganicC;
            case ResourceType.CH4: return mutationGateMinCH4;
            default: return 0f;
        }
    }

    bool HasSufficientInheritedOrganicCStore(Replicator parent)
    {
        if (parent == null)
        {
            return false;
        }

        float inheritedStore = Mathf.Max(0f, parent.organicCStore) * Mathf.Clamp01(divisionCarbonSplitToChild);
        return inheritedStore >= Mathf.Max(0f, mutationGateMinOrganicC);
    }

    int ResolveMutationGateLayer(Replicator parent, MetabolismType targetMetabolism, int cellIndex)
    {
        if (planetResourceMap == null || cellIndex < 0 || !planetResourceMap.IsOceanCell(cellIndex))
        {
            return parent != null ? parent.currentOceanLayerIndex : -1;
        }

        if (targetMetabolism == MetabolismType.Photosynthesis)
        {
            int topLayer = planetResourceMap.GetOceanTopLayerIndex(cellIndex);
            if (topLayer >= 0)
            {
                return topLayer;
            }
        }

        if (targetMetabolism == MetabolismType.Hydrogenotrophy
            || targetMetabolism == MetabolismType.SulfurChemosynthesis
            || targetMetabolism == MetabolismType.Methanogenesis)
        {
            int bottomLayer = planetResourceMap.GetOceanBottomLayerIndex(cellIndex);
            if (bottomLayer >= 0)
            {
                return bottomLayer;
            }
        }

        int currentLayer = parent != null ? planetResourceMap.ClampOceanLayerIndex(cellIndex, parent.currentOceanLayerIndex) : -1;
        return currentLayer >= 0 ? currentLayer : (parent != null ? parent.preferredOceanLayerIndex : -1);
    }

    float GetLocalMutationGateLight(Vector3 direction, int cellIndex, int layerIndex)
    {
        if (planetResourceMap == null)
        {
            return 0f;
        }

        float surfaceInsolation = planetResourceMap.GetInsolation(direction.normalized);
        return planetResourceMap.GetLayeredLightForCell(cellIndex, layerIndex, surfaceInsolation);
    }

    bool CanMutateToPredation(Replicator parent)
    {
        if (!enablePredators || !IsSaprotrophyUnlocked() || parent == null)
        {
            return false;
        }

        if (!predatorRequiresMotility)
        {
            return true;
        }

        return IsMotile(parent);
    }

    LocomotionType ResolveInheritedLocomotion(Replicator parent)
    {
        LocomotionType locomotion = parent != null ? parent.locomotion : LocomotionType.PassiveDrift;

        if (parent == null || UnityEngine.Random.value >= Mathf.Clamp01(locomotionMutationChance))
        {
            return locomotion;
        }

        bool mutateToAnchored = UnityEngine.Random.value < Mathf.Clamp01(locomotionAnchoredMutationChance);

        if (mutateToAnchored)
        {
            bool canMutateToAnchored = parent != null && CanMutateToAnchored(parent);
            if (canMutateToAnchored && (locomotion != LocomotionType.Anchored))
            {
                return LocomotionType.Anchored;
            }

            if (locomotion == LocomotionType.Anchored
                && allowAnchoredToAmoeboidMutation
                && UnityEngine.Random.value < Mathf.Clamp01(anchoredToAmoeboidMutationChance))
            {
                return LocomotionType.Amoeboid;
            }
        }

        if (UnityEngine.Random.value < Mathf.Clamp01(locomotionUpgradeChance))
        {
            if (locomotion == LocomotionType.PassiveDrift)
            {
                return LocomotionType.Amoeboid;
            }

            if (locomotion == LocomotionType.Amoeboid)
            {
                return LocomotionType.Flagellum;
            }
        }

        return locomotion;
    }

    bool CanMutateToAnchored(Replicator replicator)
    {
        if (replicator == null || planetResourceMap == null)
        {
            return true;
        }

        int cellIndex = DirectionToSimulationCellIndex(replicator.currentDirection);
        if (cellIndex < 0 || !planetResourceMap.IsOceanCell(cellIndex))
        {
            return true;
        }

        int bottomLayer = planetResourceMap.GetOceanBottomLayerIndex(cellIndex);
        if (bottomLayer < 0)
        {
            return true;
        }

        int currentLayer = planetResourceMap.ClampOceanLayerIndex(cellIndex, replicator.currentOceanLayerIndex);
        return currentLayer == bottomLayer;
    }

    float ResolveInheritedLocomotionSkill(Replicator parent)
    {
        if (parent == null)
        {
            return 0f;
        }

        return Mathf.Clamp01(parent.locomotionSkill);
    }

    bool IsInsolatedLocation(Vector3 direction)
    {
        if (planetResourceMap == null)
        {
            return false;
        }

        return planetResourceMap.GetInsolation(direction.normalized) > 0f;
    }

    bool CanMutateToSaprotrophy(Replicator parent, out bool unlockedByLocalOxygen)
    {
        unlockedByLocalOxygen = false;
        if (!IsSaprotrophyUnlocked() || planetResourceMap == null || parent == null)
        {
            return false;
        }

        int cellIndex = DirectionToSimulationCellIndex(parent.currentDirection.normalized);
        int preferredLayerIndex = parent.preferredOceanLayerIndex;

        float globalO2 = planetResourceMap.debugGlobalO2;
        float localO2Threshold = GetAreaNormalizedLocalThreshold(minLocalO2);
        float localO2 = GetLocalHabitatResource(ResourceType.O2, cellIndex, parent.currentOceanLayerIndex, preferredLayerIndex);
        bool hasLocalO2 = localO2 > localO2Threshold;
        bool hasLocalOrganicC = IsOrganicCLocallyAvailable(cellIndex, parent.currentOceanLayerIndex, preferredLayerIndex, minLocalOrganicC);
        unlockedByLocalOxygen = hasLocalO2;

        if (!hasLocalO2 || !hasLocalOrganicC)
        {
            string reason = !hasLocalO2 ? "MissingLocalLayerO2" : "MissingLocalOrganicC";
            Debug.Log($"[SaprotrophyMutationBlocked] cell={cellIndex} currentLayer={parent.currentOceanLayerIndex} preferredLayer={preferredLayerIndex} localLayerO2={localO2:0.0000} globalAtmosphereO2={globalO2:0.0000} reason={reason}");
        }

        return hasLocalO2 && hasLocalOrganicC;
    }

    bool CanMutateToMethanotrophy(Replicator parent, out bool unlockedByLocalOxygen)
    {
        unlockedByLocalOxygen = false;
        if (planetResourceMap == null || parent == null)
        {
            return false;
        }

        int cellIndex = DirectionToSimulationCellIndex(parent.currentDirection.normalized);
        int preferredLayerIndex = parent.preferredOceanLayerIndex;

        float globalO2 = planetResourceMap.debugGlobalO2;
        bool hasLocalO2 = IsOxygenLocallyAvailable(cellIndex, parent.currentOceanLayerIndex, preferredLayerIndex, minLocalO2);
        unlockedByLocalOxygen = globalO2 <= minGlobalO2 && hasLocalO2;

        if (unlockedByLocalOxygen)
        {
            float localO2Threshold = GetAreaNormalizedLocalThreshold(minLocalO2);
            float localO2 = GetLocalHabitatResource(ResourceType.O2, cellIndex, parent.currentOceanLayerIndex, preferredLayerIndex);
            Debug.Log($"[LocalO2Mutation] Methanotrophy mutation became eligible due to local O2 (global O2 {globalO2:0.0000} <= {minGlobalO2:0.0000}). Local O2: {localO2:0.0000}, threshold(area-normalized): {localO2Threshold:0.0000}");
        }

        return hasLocalO2;
    }

    bool IsOxygenLocallyAvailable(int habitatCellIndex, int habitatOceanLayerIndex, int fallbackOceanLayerIndex, float minimumAmount)
    {
        // O2-dependent mutation gates must use only the organism's local cell/layer.
        // Global atmospheric O2 is diagnostic context elsewhere, not an eligibility source.
        float localO2Threshold = GetAreaNormalizedLocalThreshold(minimumAmount);
        return GetLocalHabitatResource(ResourceType.O2, habitatCellIndex, habitatOceanLayerIndex, fallbackOceanLayerIndex) > localO2Threshold;
    }

    bool IsOrganicCLocallyAvailable(int habitatCellIndex, int habitatOceanLayerIndex, int fallbackOceanLayerIndex, float minimumAmount)
    {
        // Organic C spawn/unlock gate is also area-normalized from reference resolution.
        float localOrganicThreshold = GetAreaNormalizedLocalThreshold(minimumAmount);
        return GetLocalHabitatResource(ResourceType.OrganicC, habitatCellIndex, habitatOceanLayerIndex, fallbackOceanLayerIndex) > localOrganicThreshold;
    }

    float GetLocalHabitatResource(ResourceType resourceType, Vector3 habitatDirection, int habitatOceanLayerIndex)
    {
        if (planetResourceMap == null || planetGenerator == null)
        {
            return 0f;
        }

        Vector3 normalizedDir = habitatDirection.normalized;
        int cellIndex = DirectionToSimulationCellIndex(normalizedDir);
        if (cellIndex < 0)
        {
            return 0f;
        }

        return GetLocalHabitatResource(resourceType, cellIndex, habitatOceanLayerIndex);
    }

    float GetLocalHabitatResource(ResourceType resourceType, int habitatCellIndex, int habitatOceanLayerIndex, int fallbackOceanLayerIndex = -1)
    {
        if (planetResourceMap == null || habitatCellIndex < 0)
        {
            return 0f;
        }

        int cellIndex = habitatCellIndex;
        if (!planetResourceMap.IsOceanCell(cellIndex))
        {
            return planetResourceMap.Get(resourceType, cellIndex, PlanetResourceMap.AggregateCompatibilityCallsite.SpawningLifecycle);
        }

        int clampedLayer = planetResourceMap.ClampOceanLayerIndex(cellIndex, habitatOceanLayerIndex);
        if (clampedLayer < 0 && fallbackOceanLayerIndex >= 0)
        {
            // Prefer an explicit fallback layer (usually preferred/inherited habitat layer)
            // before aggregate reads when ocean context is already known.
            clampedLayer = planetResourceMap.ClampOceanLayerIndex(cellIndex, fallbackOceanLayerIndex);
        }

        if (clampedLayer < 0)
        {
            // Intentional compatibility fallback for land/non-ocean/invalid layer contexts.
            return planetResourceMap.Get(resourceType, cellIndex, PlanetResourceMap.AggregateCompatibilityCallsite.SpawningLifecycle);
        }

        return planetResourceMap.GetResourceForCellLayer(
            resourceType,
            cellIndex,
            clampedLayer,
            PlanetResourceMap.AggregateCompatibilityCallsite.SpawningLifecycle);
    }

    float EstimateGlobalOrganicC()
    {
        if (planetResourceMap == null || planetGenerator == null)
        {
            return 0f;
        }

        int cellCount = GetSimulationCellCount();
        if (cellCount <= 0)
        {
            return 0f;
        }

        float totalOrganicC = 0f;
        for (int cell = 0; cell < cellCount; cell++)
        {
            totalOrganicC += planetResourceMap.Get(
                ResourceType.OrganicC,
                cell,
                PlanetResourceMap.AggregateCompatibilityCallsite.DebugTelemetry);
        }

        return totalOrganicC / cellCount;
    }

    bool SpawnAgentAtRandomLocation()
    {
        if (agents.Count >= maxPopulation) return false;
        Vector3 dir = GetSpawnDirectionCandidate();
        return SpawnAgentAtDirection(dir, CreateDefaultTraits(), null, MetabolismType.Hydrogenotrophy, LocomotionType.PassiveDrift, 0f, out _, enforceSpawnOnlyInSeaTrait: true);
    }

    bool SpawnAgentAtDirection(Vector3 direction, Replicator.Traits traits, Replicator parent, MetabolismType metabolism, LocomotionType locomotion, float locomotionSkill, out Replicator spawnedAgent, bool enforceSpawnOnlyInSeaTrait = true)
    {
        spawnedAgent = null;

        if (agents.Count >= maxPopulation) return false;

        Vector3 randomDir = direction.normalized;

        if (enforceSpawnOnlyInSeaTrait && traits.spawnOnlyInSea)
        {
            if (!TryFindSeaDirection(randomDir, out randomDir))
            {
                return false;
            }
        }

        Vector3 spawnPosition;
        Quaternion spawnRotation;

        float height = GetSurfaceHeight(randomDir);
        spawnPosition = randomDir * height;
        spawnRotation = Quaternion.FromToRotation(Vector3.up, randomDir);
        spawnRotation *= Quaternion.Euler(0, UnityEngine.Random.Range(0f, 360f), 0);

        float newLifespan = UnityEngine.Random.Range(minLifespan, maxLifespan);
        float movementSeed = UnityEngine.Random.Range(-1000f, 1000f);
        Replicator newAgent = new Replicator(spawnPosition, spawnRotation, newLifespan, baseAgentColor, traits, movementSeed, metabolism, locomotion, locomotionSkill);
        newAgent.age = parent == null ? UnityEngine.Random.Range(0f, newLifespan * 0.5f) : 0f;
        newAgent.energy = parent == null ? UnityEngine.Random.Range(0.1f, 0.5f) : Mathf.Max(0.1f, parent.energy * 0.5f);
        newAgent.size = 1f;

        AssignTemperatureTraits(newAgent, parent, metabolism);
        newAgent.moveDirection = randomDir;
        newAgent.desiredMoveDir = randomDir;
        newAgent.tumbleProbability = Mathf.Clamp(baseTumbleProbability, minTumbleProbability, maxTumbleProbability);
        newAgent.lastHabitatValue = 0f;
        newAgent.nextSenseTime = 0f;
        ResolveSpawnLayers(newAgent, parent, metabolism, randomDir);

        float baselineTarget = Mathf.Max(0.0001f, defaultBiomassTarget);
        if (parent == null)
        {
            newAgent.biomassTarget = baselineTarget;
        }
        else
        {
            float inheritedTarget = Mathf.Max(0.0001f, parent.biomassTarget);
            if (inheritedTarget <= 0f)
            {
                inheritedTarget = baselineTarget;
            }

            if (UnityEngine.Random.value < Mathf.Clamp01(biomassMutationChance))
            {
                float mutationScale = Mathf.Max(0f, biomassMutationScale);
                float mutationFactor = 1f + UnityEngine.Random.Range(-mutationScale, mutationScale);
                inheritedTarget *= Mathf.Max(0.1f, mutationFactor);
            }

            newAgent.biomassTarget = Mathf.Max(0.0001f, inheritedTarget);
        }

        agents.Add(newAgent);
        populationState.AddAgentFromReplicatorData(newAgent);
        spawnedAgent = newAgent;
        return true;
    }

    void ResolveSpawnLayers(Replicator agent, Replicator parent, MetabolismType metabolism, Vector3 spawnDirection)
    {
        if (agent == null || planetResourceMap == null || planetGenerator == null)
        {
            return;
        }

        int cellIndex = DirectionToSimulationCellIndex(spawnDirection.normalized);
        if (cellIndex < 0 || !planetResourceMap.IsOceanCell(cellIndex))
        {
            agent.currentOceanLayerIndex = -1;
            agent.preferredOceanLayerIndex = -1;
            return;
        }

        int bottomLayer = planetResourceMap.GetOceanBottomLayerIndex(cellIndex);
        int topLayer = planetResourceMap.GetOceanTopLayerIndex(cellIndex);
        if (bottomLayer < 0 || topLayer < 0)
        {
            agent.currentOceanLayerIndex = -1;
            agent.preferredOceanLayerIndex = -1;
            return;
        }

        int spawnLayer;
        if (parent == null && metabolism == MetabolismType.Hydrogenotrophy)
        {
            // Transitional compatibility: spontaneous seeders stay vent-adjacent at the ocean floor,
            // while richer layered habitat scoring continues to be handled by normal exploration.
            spawnLayer = bottomLayer;
        }
        else if (metabolism == MetabolismType.Photosynthesis)
        {
            spawnLayer = topLayer;
        }
        else if (metabolism == MetabolismType.Hydrogenotrophy
                 || metabolism == MetabolismType.SulfurChemosynthesis
                 || metabolism == MetabolismType.Methanogenesis)
        {
            spawnLayer = bottomLayer;
        }
        else if (parent != null)
        {
            spawnLayer = planetResourceMap.ClampOceanLayerIndex(cellIndex, parent.currentOceanLayerIndex);
            if (spawnLayer < 0)
            {
                spawnLayer = planetResourceMap.ClampOceanLayerIndex(cellIndex, parent.preferredOceanLayerIndex);
            }

            if (spawnLayer < 0)
            {
                // Transitional compatibility: preferred layer is still treated as a local exploration bias,
                // never as an omniscient depth plan. Clamp to this spawn cell only.
                spawnLayer = planetResourceMap.ClampOceanLayerIndex(cellIndex, agent.preferredOceanLayerIndex);
            }
        }
        else
        {
            spawnLayer = planetResourceMap.ClampOceanLayerIndex(cellIndex, agent.preferredOceanLayerIndex);
        }

        if (spawnLayer < 0)
        {
            spawnLayer = bottomLayer;
        }

        agent.currentOceanLayerIndex = spawnLayer;
        // Keep preferred aligned with concrete spawn habitat for compatibility until Preferred is removed/reworked.
        agent.preferredOceanLayerIndex = spawnLayer;
    }

    int ResolveHydrogenotrophySpawnLayer(int cellIndex)
    {
        if (planetResourceMap == null || cellIndex < 0 || !planetResourceMap.IsOceanCell(cellIndex))
        {
            return -1;
        }

        return planetResourceMap.GetOceanBottomLayerIndex(cellIndex);
    }

    float GetTemperatureForHabitatLayer(Vector3 direction, int cellIndex, int habitatOceanLayerIndex)
    {
        if (planetResourceMap == null)
        {
            return 0f;
        }

        float baseTemperature = planetResourceMap.GetTemperature(direction, cellIndex);
        if (habitatOceanLayerIndex < 0 || !planetResourceMap.IsOceanCell(cellIndex))
        {
            return baseTemperature;
        }

        int clampedLayer = planetResourceMap.ClampOceanLayerIndex(cellIndex, habitatOceanLayerIndex);
        if (clampedLayer < 0)
        {
            return baseTemperature;
        }

        float offset = planetResourceMap.GetLayerTemperatureOffset(cellIndex, clampedLayer);
        return Mathf.Max(0f, baseTemperature + offset);
    }

    void AssignTemperatureTraits(Replicator agent, Replicator parent, MetabolismType metabolism)
    {
        Vector2 baseRange = GetTempRangeForMetabolism(metabolism);
        float baseMin = Mathf.Min(baseRange.x, baseRange.y);
        float baseMax = Mathf.Max(baseRange.x, baseRange.y);

        float mutationChance = Mathf.Clamp01(tempMutationChance);
        float scale = Mathf.Abs(tempMutationScale);

        if (parent == null)
        {
            // Entire metabolism range is the optimal band
            agent.optimalTempMin = baseMin;
            agent.optimalTempMax = baseMax;

            agent.lethalTempMargin = Mathf.Max(1f, defaultLethalMargin);
            return;
        }

        bool metabolismChanged = parent.metabolism != metabolism;

        if (metabolismChanged)
        {
            // Rebase onto the new metabolism's range so newly-mutated children don't
            // inherit a temperature niche that belongs to another metabolism.
            agent.optimalTempMin = baseMin;
            agent.optimalTempMax = baseMax;
            agent.lethalTempMargin = Mathf.Max(1f, defaultLethalMargin);
        }
        else
        {
            // Inherit within the same metabolism.
            agent.optimalTempMin = parent.optimalTempMin;
            agent.optimalTempMax = parent.optimalTempMax;
            agent.lethalTempMargin = Mathf.Max(1f, parent.lethalTempMargin);
        }

        // Mutate the band edges slightly
        if (UnityEngine.Random.value < mutationChance)
            agent.optimalTempMin += UnityEngine.Random.Range(-scale, scale);

        if (UnityEngine.Random.value < mutationChance)
            agent.optimalTempMax += UnityEngine.Random.Range(-scale, scale);

        // Ensure ordering and minimum band width
        if (agent.optimalTempMin > agent.optimalTempMax)
        {
            float t = agent.optimalTempMin;
            agent.optimalTempMin = agent.optimalTempMax;
            agent.optimalTempMax = t;
        }

        float minWidth = 2f; // Kelvin
        if (agent.optimalTempMax - agent.optimalTempMin < minWidth)
        {
            float center = 0.5f * (agent.optimalTempMin + agent.optimalTempMax);
            agent.optimalTempMin = center - 0.5f * minWidth;
            agent.optimalTempMax = center + 0.5f * minWidth;
        }

        // Keep inherited/mutated temperatures in a physically sensible Kelvin range.
        agent.optimalTempMin = Mathf.Clamp(agent.optimalTempMin, 150f, 500f);
        agent.optimalTempMax = Mathf.Clamp(agent.optimalTempMax, 150f, 500f);

        if (UnityEngine.Random.value < mutationChance)
            agent.lethalTempMargin = Mathf.Max(1f, agent.lethalTempMargin + UnityEngine.Random.Range(-scale, scale));
    }

    Vector2 GetTempRangeForMetabolism(MetabolismType metabolism)
    {
        if (metabolism == MetabolismType.Hydrogenotrophy)
        {
            return hydrogenTempRange;
        }

        if (metabolism == MetabolismType.Photosynthesis)
        {
            return photoTempRange;
        }

        if (metabolism == MetabolismType.Saprotrophy)
        {
            return saproTempRange;
        }

        if (metabolism == MetabolismType.Predation)
        {
            return predatorTempRange;
        }

        if (metabolism == MetabolismType.Fermentation)
        {
            return fermentationTempRange;
        }

        if (metabolism == MetabolismType.Methanogenesis)
        {
            return methanogenesisTempRange;
        }

        if (metabolism == MetabolismType.Methanotrophy)
        {
            return methanotrophyTempRange;
        }

        return sulfurChemoTempRange;
    }

    Replicator.Traits CreateDefaultTraits()
    {
        return new Replicator.Traits(
            defaultSpawnOnlyInSea,
            defaultReplicateOnlyInSea,
            defaultMoveOnlyInSea,
            Mathf.Max(0.01f, defaultSurfaceMoveSpeedMultiplier)
        );
    }

    bool TryFindSeaDirection(Vector3 preferredDirection, out Vector3 seaDirection)
    {
        const int maxAttempts = 12;

        Vector3 candidate = preferredDirection.normalized;
        if (IsSeaLocation(candidate))
        {
            seaDirection = candidate;
            return true;
        }

        for (int i = 0; i < maxAttempts; i++)
        {
            candidate = UnityEngine.Random.onUnitSphere;
            if (IsSeaLocation(candidate))
            {
                seaDirection = candidate;
                return true;
            }
        }

        seaDirection = preferredDirection.normalized;
        return !planetGenerator.OceanEnabled;
    }

    float GetSurfaceHeight(Vector3 direction)
    {
        // Forwarded intentionally: PlanetGenerator remains authoritative for terrain surface radius.
        return planetGenerator.GetSurfaceRadius(direction) + 0.05f;
    }


    internal static readonly Color32 MethanogenBaseColor = new Color32(0x78, 0x38, 0xDE, 0xFF);
    internal static readonly Color32 MethanotrophBaseColor = new Color32(0xFF, 0x9C, 0xD6, 0xFF);

    // The instanced shader consumes raw vectors in the project's linear colour space.
    internal static readonly Color MethanogenRenderColor = ((Color)MethanogenBaseColor).linear;
    internal static readonly Color MethanotrophRenderColor = ((Color)MethanotrophBaseColor).linear;

    static Color GetMetabolismBaseColor(MetabolismType metabolism, Color methanogen, Color methanotroph)
    {
        switch (metabolism)
        {
            case MetabolismType.Photosynthesis: return Color.green;
            case MetabolismType.Saprotrophy: return Color.blue;
            case MetabolismType.Predation: return Color.red;
            case MetabolismType.Hydrogenotrophy: return new Color(0.86f, 1f, 0.98f);
            case MetabolismType.Fermentation: return Color.orangeRed;
            case MetabolismType.Methanogenesis: return methanogen;
            case MetabolismType.Methanotrophy: return methanotroph;
            default: return Color.yellow;
        }
    }
    Color CalculateAgentColor(float age, float lifeRemaining, float energy, MetabolismType metabolism) =>
        CalculateAgentColor(age, lifeRemaining, energy, metabolism,
            new GeodesicBiologyRuntime.LifecycleColorSettings(colorByEnergy, energyVisualMultiplier,
                MethanogenRenderColor, MethanotrophRenderColor));

    private static float LifecycleColorLerp(float from, float to, float t)
    {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && ENABLE_MONO)
        // Match Mono's wider intermediate arithmetic when this runs under Burst.
        return (float)(from + ((double)to - from) * Mathf.Clamp01(t));
#else
        return Mathf.Lerp(from, to, t);
#endif
    }

    internal static Color CalculateAgentColor(float age, float lifeRemaining, float energy, MetabolismType metabolism,
        GeodesicBiologyRuntime.LifecycleColorSettings settings)
    {
        float intensity = 1.0f;
        float alpha = 1.0f;

        if (lifeRemaining < 3.0f)
        {
            float t = Mathf.Clamp01(lifeRemaining / 3.0f);
            intensity = LifecycleColorLerp(0.01f, 1.0f, t);
            alpha = LifecycleColorLerp(0f, 1.0f, t);
        }
        else if (age < 1.5f)
        {
            float t = age / 1.5f;
            intensity = LifecycleColorLerp(8.0f, 1.0f, t);
        }

        if (settings.ByEnergy)
        {
            float energyScale = Mathf.Clamp01(energy * settings.EnergyMultiplier);
            intensity *= LifecycleColorLerp(0.2f, 1.5f, energyScale);
        }

        // Keep these two colours below HDR overdrive during the newborn and energy boosts.
        if (intensity > 1f && (metabolism == MetabolismType.Methanogenesis || metabolism == MetabolismType.Methanotrophy))
            intensity = 1f;

        Color finalColor = GetMetabolismBaseColor(metabolism, settings.Methanogen, settings.Methanotroph) * intensity;
        finalColor.a = alpha;
        return finalColor;
    }

    internal ReplicatorRenderSystem.RenderWork TakeRenderWork() => renderSystem.TakeRenderWork();

    internal delegate void ObserveVisibilityBatch(ReplicatorPopulationState state, System.ReadOnlySpan<Matrix4x4> matrices);
    internal void SetVisibilityBatchObserver(ObserveVisibilityBatch observer) =>
        renderSystem.VisibilityBatchObserver = observer == null ? null : matrices => observer(populationState, matrices);

    internal VisualPreparationExecutionMode VisualPreparationMode
    {
        get => renderSystem.PreparationMode;
        set => renderSystem.PreparationMode = value;
    }

    internal bool CaptureAgentMotionSnapshot(float seconds)
    {
        if (geodesicBiology == null || planetGenerator == null || agents.Count == 0 || agents.Count != populationState.Count)
            return false;
        renderSystem.CaptureMotionSnapshot(agents, populationState, planetGenerator.transform.worldToLocalMatrix,
            geodesicBiology.PresentationTravelLimit(LocomotionType.PassiveDrift, seconds),
            geodesicBiology.PresentationTravelLimit(LocomotionType.Amoeboid, seconds),
            geodesicBiology.PresentationTravelLimit(LocomotionType.Flagellum, seconds));
        return true;
    }

    internal void RenderAgents(float motionFraction = 1f)
    {
        renderSystem.ProfileBatches = performanceAnalyzer != null && performanceAnalyzer.RenderBatchProfilingActive;
        renderSystem.TrackPreparation = performanceAnalyzer != null && performanceAnalyzer.isActiveAndEnabled;
        renderSystem.RenderAgents(
            agents,
            populationState,
            replicatorMesh,
            replicatorMaterial,
            geodesicBiology != null && movementDiagnostics.Enabled ? movementDiagnostics : null,
            geodesicBiology != null, visualGrowthSettings, divisionBiomassMultiple,
            planetGenerator != null ? planetGenerator.transform : null, motionFraction);
        minimumVisualDiameter = renderSystem.MinimumVisualDiameter;
        averageVisualDiameter = renderSystem.AverageVisualDiameter;
        maximumVisualDiameter = renderSystem.MaximumVisualDiameter;
        currentlyDividing = renderSystem.CurrentlyDividing;
        invalidVisualStateCorrections = renderSystem.InvalidVisualStateCorrections + (geodesicBiology?.VisualStateCorrections ?? 0);
        replacedDivisionTransitions = geodesicBiology?.ReplacedDivisionTransitions ?? 0;
        constrainedDaughterSeparations = geodesicBiology?.ConstrainedDaughterSeparations ?? 0;
        failedDaughterSeparations = geodesicBiology?.FailedDaughterSeparations ?? 0;
        movementDiagnostics.LogIfDue(this);
    }

    private void ResetVisualGrowthReadouts()
    {
        renderSystem.ResetVisualDiagnostics();
        geodesicBiology?.ResetVisualDiagnostics();
        minimumVisualDiameter = averageVisualDiameter = maximumVisualDiameter = 0f;
        currentlyDividing = 0;
        invalidVisualStateCorrections = 0;
        replacedDivisionTransitions = constrainedDaughterSeparations = failedDaughterSeparations = 0;
        divisionParentFound = divisionDaughterFound = false;
        divisionParentVisual = divisionDaughterVisual = default;
    }

    private void OnDrawGizmos() => movementDiagnostics?.DrawSelectedTrail();

    [ContextMenu("Movement Diagnostics/Frame Selected Organism")]
    private void FrameMovementDiagnosticOrganism() => movementDiagnostics?.FrameSelectedOrganism();
}
