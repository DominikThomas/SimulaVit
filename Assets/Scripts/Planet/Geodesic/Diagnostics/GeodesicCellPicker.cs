using System.Collections.Generic;
using System.Text;
using UnityEngine;
using Unity.Profiling;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class GeodesicCellPicker : MonoBehaviour
{
    private static readonly ProfilerMarker DynamicRefreshMarker = new ProfilerMarker("GeodesicCellPicker.DynamicRefresh");
    [Header("Picking")]
    public Camera pickingCamera;
    [Tooltip("Optional collider for the generated geodesic sphere. If omitted, the picker searches this object and its children.")]
    [SerializeField] private Collider pickingCollider;
    [Tooltip("Used only when no suitable collider is available.")]
    [SerializeField] private bool useAnalyticSphereFallback = true;
    [Tooltip("Fallback world-space radius used only when no collider or renderer bounds can provide a radius.")]
    [SerializeField] private float fallbackSphereRadius = 10f;

    [Header("Selection Display")]
    [SerializeField] private bool showSelectionPopup = true;
    [SerializeField] private bool logSuccessfulSelection = true;
    [Tooltip("Current runtime popup rectangle in IMGUI screen-local coordinates.")]
    [SerializeField] private Rect popupRect = new Rect(18f, 18f, 380f, 540f);

    [Header("Diagnostic Popup UI")]
    [Tooltip("Default popup width as a fraction of the current Game view width.")]
    [Range(0.2f, 0.6f)]
    [SerializeField] private float popupWidthFraction = 0.32f;
    [Tooltip("Default popup height as a fraction of the current Game view height.")]
    [Range(0.3f, 0.75f)]
    [SerializeField] private float popupHeightFraction = 0.55f;
    [Tooltip("Maximum popup width as a fraction of the current Game view width.")]
    [Range(0.25f, 0.8f)]
    [SerializeField] private float popupMaximumWidthFraction = 0.45f;
    [Tooltip("Maximum popup height as a fraction of the current Game view height.")]
    [Range(0.4f, 0.9f)]
    [SerializeField] private float popupMaximumHeightFraction = 0.8f;
    [Tooltip("Smallest allowed popup width in pixels before screen-margin clamping.")]
    [Min(220f)]
    [SerializeField] private float minimumPopupWidth = 300f;
    [Tooltip("Smallest allowed popup height in pixels before screen-margin clamping.")]
    [Min(160f)]
    [SerializeField] private float minimumPopupHeight = 220f;
    [Tooltip("Minimum distance in pixels between the popup and each Game view edge.")]
    [Range(0f, 64f)]
    [SerializeField] private float popupScreenMargin = 18f;
    [Tooltip("Additional bounded multiplier for picker-specific popup font and spacing.")]
    [Range(0.85f, 1.25f)]
    [SerializeField] private float popupFontScale = 1f;
    [Tooltip("Preserve dragged popup position between selected cells when possible.")]
    [SerializeField] private bool rememberPopupPosition = true;
    [Tooltip("Unscaled-time interval between dynamic simulation-value refreshes while the popup is visible.")]
    [Min(0.05f)]
    [Range(0.25f, 1f)]
    [SerializeField] private float popupDynamicRefreshInterval = 0.5f;

    [Header("Selected Cell (Runtime Debug)")]
    public int selectedCellIndex = -1;
    public int selectedNeighborCount;
    public bool selectedIsPentagon;
    public float selectedUnitArea;
    public int[] selectedNeighborIndices = System.Array.Empty<int>();

    private GeodesicGridTopology topology;
    private PlanetGenerator planetGenerator;
    private GeodesicOceanLayerDomain oceanLayerDomain;
    private GeodesicSurfaceTemperatureField temperatureField;
    private GeodesicOceanTemperatureField oceanTemperatureField;
    private GeodesicOceanResourceField oceanResourceField;
    private GeodesicOceanSedimentField oceanSedimentField;
    private GeodesicOceanSedimentVisual oceanSedimentVisual;
    private GeodesicExperiencedTemperatureField experiencedTemperatureField;
    private GeodesicAtmosphereField atmosphereField;
    private GeodesicAirSeaGasExchange airSeaGasExchange;
    private Vector3 selectedWorldPosition;
    private Vector3 selectedLocalPosition;
    private ReplicatorManager temperatureDisplayAuthority;
    private string selectedLayeredOceanLog = ", layeredOcean=unavailable";
    private string selectedLayeredOceanPopup = "unavailable";
    private string selectedCompactLayeredOceanPopup = "unavailable";
    private string selectedCompactPopup = string.Empty;
    private string selectedDetailedPopup = string.Empty;
    private string selectedCompactStaticHeader = string.Empty;
    private string selectedCompactStaticOcean = string.Empty;
    private string selectedDetailedStaticPopup = string.Empty;
    private float popupDynamicRefreshElapsed;
    private bool temperatureDisplayRefreshRequested;
    private bool showDetailedDebug;
    private bool warnedMissingCamera;
    private bool warnedNoPickSurface;
    private const string MissingEnvironmentValue = "—";
    private static readonly string[] EnvironmentHeaders = { "Layer", "Temp.", "CO₂", "O₂", "CH₄", "H₂", "H₂S", "Fe²⁺", "Organic C" };
    private readonly List<string[]> environmentRows = new List<string[]>();
    private readonly float[] environmentColumnWidths = new float[EnvironmentHeaders.Length];
    private string atmosphereSummary = string.Empty;
    private string environmentDebug = string.Empty;
    private Vector2 environmentScrollPosition;
    private Vector2 popupScrollPosition;
    private int lastScreenWidth;
    private int lastScreenHeight;
    private bool popupPositionInitialized;
    private GUIStyle popupLabelStyle;
    private GUIStyle popupHeaderStyle;
    private GUIStyle popupSectionStyle;
    private GUIStyle popupSummaryStyle;
    private GUIStyle popupWindowStyle;
    private GUIStyle popupButtonStyle;
    private float cachedUiScale = -1f;
    private readonly StringBuilder neighborBuilder = new StringBuilder(96);
    private GUIStyle environmentCellStyle;
    private GUIStyle environmentHeaderStyle;
    private bool environmentWidthsDirty;
    private readonly StringBuilder detailedDynamicBuilder = new StringBuilder(1536);

    private void Awake()
    {
        ResolvePickingCollider();
        ResolveAuthoritativePlanetComponents();
        SetTemperatureDisplayAuthority(planetGenerator != null ? planetGenerator.ReplicatorManager : null);
    }

    private void ResolveAuthoritativePlanetComponents()
    {
        planetGenerator = GetComponent<PlanetGenerator>();
        oceanLayerDomain = GetComponent<GeodesicOceanLayerDomain>();
        temperatureField = GetComponent<GeodesicSurfaceTemperatureField>();
        oceanTemperatureField = GetComponent<GeodesicOceanTemperatureField>();
        oceanResourceField = GetComponent<GeodesicOceanResourceField>();
        oceanSedimentField = GetComponent<GeodesicOceanSedimentField>();
        oceanSedimentVisual = GetComponent<GeodesicOceanSedimentVisual>();
        experiencedTemperatureField = GetComponent<GeodesicExperiencedTemperatureField>();
        atmosphereField = GetComponent<GeodesicAtmosphereField>();
        airSeaGasExchange = GetComponent<GeodesicAirSeaGasExchange>();
    }

    private bool TryGetResourceFieldStatus(int cellIndex, out string status)
    {
        if (planetGenerator == null || oceanLayerDomain == null || oceanResourceField == null || !ReferenceEquals(oceanResourceField.gameObject, gameObject)) ResolveAuthoritativePlanetComponents();
        if (oceanResourceField == null) { status = "Resources unavailable: component missing"; return false; }
        if (!oceanResourceField.IsInitialized) { status = "Resources unavailable: field not initialized"; return false; }
        GeodesicOceanLayerGrid grid = oceanLayerDomain != null ? oceanLayerDomain.Grid : null;
        if (grid == null || !ReferenceEquals(oceanResourceField.SourceGrid, grid)) { status = "Resources unavailable: source grid mismatch"; return false; }
        if (cellIndex < 0 || cellIndex >= grid.CellCount || grid.ActiveLayerCountByCell[cellIndex] == 0) { status = "Resources unavailable: node inactive"; return false; }
        status = string.Empty; return true;
    }

    private void OnEnable() => SubscribeToTemperatureDisplayAuthority();
    private void OnDisable() => UnsubscribeFromTemperatureDisplayAuthority();
    private void OnDestroy() => UnsubscribeFromTemperatureDisplayAuthority();

    public void SetTemperatureDisplayAuthority(ReplicatorManager authority)
    {
        if (ReferenceEquals(temperatureDisplayAuthority, authority)) { SubscribeToTemperatureDisplayAuthority(); return; }
        UnsubscribeFromTemperatureDisplayAuthority();
        temperatureDisplayAuthority = authority;
        SubscribeToTemperatureDisplayAuthority();
    }

    private void SubscribeToTemperatureDisplayAuthority()
    {
        if (!isActiveAndEnabled || temperatureDisplayAuthority == null) return;
        temperatureDisplayAuthority.TemperatureDisplayUnitChanged -= OnTemperatureDisplayUnitChanged;
        temperatureDisplayAuthority.TemperatureDisplayUnitChanged += OnTemperatureDisplayUnitChanged;
    }

    private void UnsubscribeFromTemperatureDisplayAuthority()
    {
        if (temperatureDisplayAuthority != null) temperatureDisplayAuthority.TemperatureDisplayUnitChanged -= OnTemperatureDisplayUnitChanged;
    }

    private void OnTemperatureDisplayUnitChanged(TemperatureDisplayUnit unit) => temperatureDisplayRefreshRequested = true;

    public void SetTopology(GeodesicGridTopology t)
    {
        topology = t;
        ResolvePickingCollider();
        ResolveAuthoritativePlanetComponents();
        ClearSelection();
    }

    public void ClearSelection()
    {
        selectedCellIndex = -1;
        selectedLocalPosition = default;
        selectedNeighborCount = 0;
        selectedIsPentagon = false;
        selectedUnitArea = 0f;
        selectedNeighborIndices = System.Array.Empty<int>();
        selectedLayeredOceanLog = ", layeredOcean=unavailable";
        selectedLayeredOceanPopup = "unavailable";
        selectedCompactLayeredOceanPopup = "unavailable";
        selectedCompactPopup = string.Empty;
        selectedDetailedPopup = string.Empty;
        environmentRows.Clear();
        atmosphereSummary = string.Empty;
        environmentDebug = string.Empty;
        selectedCompactStaticHeader = string.Empty;
        selectedCompactStaticOcean = string.Empty;
        selectedDetailedStaticPopup = string.Empty;
        popupDynamicRefreshElapsed = 0f;
        showDetailedDebug = false;
        popupScrollPosition = Vector2.zero;
        environmentScrollPosition = Vector2.zero;
    }

    private void Update()
    {
        if (SimulationStartupController.IsStartupBlockingHud) return;

        if (temperatureDisplayRefreshRequested)
        {
            temperatureDisplayRefreshRequested = false;
            RefreshDynamicPopupText(true);
        }
        else
        {
            RefreshDynamicPopupText();
        }

#if ENABLE_INPUT_SYSTEM
        Pointer pointer = Pointer.current;
        if (pointer == null || !pointer.press.wasPressedThisFrame)
        {
            return;
        }

        Vector2 pointerPosition = pointer.position.ReadValue();
        if (IsScreenPositionInsidePopup(pointerPosition))
        {
            return;
        }

        Pick(pointerPosition);
#else
        if (!Input.GetMouseButtonDown(0))
        {
            return;
        }

        Vector2 mousePosition = Input.mousePosition;
        if (IsScreenPositionInsidePopup(mousePosition))
        {
            return;
        }

        Pick(mousePosition);
#endif
    }

    public bool Pick(Vector2 screenPosition)
    {
        if (topology == null || topology.CellCount == 0)
        {
            return false;
        }

        Camera cam = pickingCamera != null ? pickingCamera : Camera.main;
        if (cam == null)
        {
            if (!warnedMissingCamera)
            {
                Debug.LogWarning(
                    "[GeodesicCellPicker] No pickingCamera is assigned and Camera.main could not be found.",
                    this);
                warnedMissingCamera = true;
            }

            return false;
        }

        Ray ray = cam.ScreenPointToRay(screenPosition);

        if (!TryGetPlanetHit(ray, out Vector3 worldHitPoint))
        {
            return false;
        }

        selectedWorldPosition = worldHitPoint;
        selectedLocalPosition = transform.InverseTransformPoint(worldHitPoint);
        Vector3 localDirection = transform.InverseTransformPoint(worldHitPoint).normalized;
        int selected = SelectNearest(localDirection);
        return selected >= 0;
    }

    private bool TryGetPlanetHit(Ray ray, out Vector3 worldHitPoint)
    {
        ResolvePickingCollider();

        if (pickingCollider != null &&
            pickingCollider.Raycast(ray, out RaycastHit colliderHit, Mathf.Infinity))
        {
            worldHitPoint = colliderHit.point;
            return true;
        }

        // A general raycast is useful when the generated collider is on another child
        // and has not yet been found or assigned.
        if (Physics.Raycast(ray, out RaycastHit physicsHit, Mathf.Infinity))
        {
            Transform hitTransform = physicsHit.collider != null
                ? physicsHit.collider.transform
                : null;

            if (hitTransform == transform || (hitTransform != null && hitTransform.IsChildOf(transform)))
            {
                pickingCollider = physicsHit.collider;
                worldHitPoint = physicsHit.point;
                return true;
            }
        }

        if (useAnalyticSphereFallback &&
            TryIntersectFallbackSphere(ray, out worldHitPoint))
        {
            return true;
        }

        worldHitPoint = default;

        if (!warnedNoPickSurface)
        {
            Debug.LogWarning(
                "[GeodesicCellPicker] Click did not hit the geodesic planet. " +
                "Assign the generated MeshCollider/SphereCollider to pickingCollider, " +
                "or ensure the generated sphere has a Renderer so the analytic fallback can estimate its radius. " +
                "The analytic sphere fallback is approximate for displaced geodesic terrain; prefer the refreshed MeshCollider.",
                this);
            warnedNoPickSurface = true;
        }

        return false;
    }

    private bool TryIntersectFallbackSphere(Ray ray, out Vector3 worldHitPoint)
    {
        Vector3 center = transform.position;
        float radius = ResolveWorldSphereRadius();

        if (radius <= 0f)
        {
            worldHitPoint = default;
            return false;
        }

        Vector3 toOrigin = ray.origin - center;
        float b = Vector3.Dot(toOrigin, ray.direction);
        float c = Vector3.Dot(toOrigin, toOrigin) - radius * radius;
        float discriminant = b * b - c;

        if (discriminant < 0f)
        {
            worldHitPoint = default;
            return false;
        }

        float root = Mathf.Sqrt(discriminant);
        float t = -b - root;

        if (t < 0f)
        {
            t = -b + root;
        }

        if (t < 0f)
        {
            worldHitPoint = default;
            return false;
        }

        worldHitPoint = ray.GetPoint(t);
        return true;
    }

    private float ResolveWorldSphereRadius()
    {
        if (pickingCollider is SphereCollider sphereCollider)
        {
            float scale = Mathf.Max(
                Mathf.Abs(sphereCollider.transform.lossyScale.x),
                Mathf.Abs(sphereCollider.transform.lossyScale.y),
                Mathf.Abs(sphereCollider.transform.lossyScale.z));

            return Mathf.Max(0f, sphereCollider.radius * scale);
        }

        if (pickingCollider != null)
        {
            return Mathf.Max(
                pickingCollider.bounds.extents.x,
                pickingCollider.bounds.extents.y,
                pickingCollider.bounds.extents.z);
        }

        if (planetGenerator != null)
        {
            float transformScale = Mathf.Max(
                Mathf.Abs(transform.lossyScale.x),
                Mathf.Abs(transform.lossyScale.y),
                Mathf.Abs(transform.lossyScale.z));
            return planetGenerator.MaximumSurfaceRadius * transformScale;
        }

        Renderer renderer = GetComponent<Renderer>();
        if (renderer != null)
        {
            return Mathf.Max(
                renderer.bounds.extents.x,
                renderer.bounds.extents.y,
                renderer.bounds.extents.z);
        }

        float fallbackTransformScale = Mathf.Max(
            Mathf.Abs(transform.lossyScale.x),
            Mathf.Abs(transform.lossyScale.y),
            Mathf.Abs(transform.lossyScale.z));

        return Mathf.Max(0f, fallbackSphereRadius * fallbackTransformScale);
    }

    private void ResolvePickingCollider()
    {
        if (pickingCollider != null)
        {
            return;
        }

        pickingCollider = GetComponent<Collider>();
        if (pickingCollider == null)
        {
            pickingCollider = GetComponentInChildren<Collider>();
        }
    }

    public int SelectNearest(Vector3 direction)
    {
        if (topology == null || topology.CellCount == 0)
        {
            ClearSelection();
            return -1;
        }

        Vector3 normalizedDirection = direction.normalized;
        float bestDot = -2f;
        int bestIndex = -1;

        for (int index = 0; index < topology.CellCount; index++)
        {
            float dot = Vector3.Dot(normalizedDirection, topology.CellDirections[index]);

            if (dot > bestDot + 1e-7f ||
                (Mathf.Abs(dot - bestDot) <= 1e-7f &&
                 (bestIndex < 0 || index < bestIndex)))
            {
                bestDot = dot;
                bestIndex = index;
            }
        }

        Apply(bestIndex);

        if (logSuccessfulSelection && bestIndex >= 0)
        {
            string terrainDiagnostics = string.Empty;
            if (planetGenerator != null)
            {
                Vector3 centreDirection = topology.CellDirections[selectedCellIndex];
                PlanetTerrainSample terrainSample = planetGenerator.EvaluateGeodesicTerrainSample(centreDirection);
                terrainDiagnostics = $", classification={planetGenerator.GetGeodesicCellSurfaceClassification(selectedCellIndex)}, {planetGenerator.GetGeodesicLakeCellDiagnostics(selectedCellIndex)}, terrainBelowSeaLevel={planetGenerator.IsGeodesicCellBelowSeaLevel(selectedCellIndex)}, oceanConnected={planetGenerator.IsGeodesicCellOcean(selectedCellIndex)}, potentialLakeBasin={planetGenerator.IsGeodesicCellPotentialLakeBasin(selectedCellIndex)}, coastalLand={planetGenerator.IsGeodesicCellCoastalLand(selectedCellIndex)}, coastline={planetGenerator.IsGeodesicCellCoastline(selectedCellIndex)}, terrainHeight={terrainSample.HeightOffset:F6}, mountainMask={terrainSample.MountainMask:F4}, ridge={terrainSample.RidgeValue:F4}, continent={terrainSample.ContinentValue:F4}, rawTerrainRadius={planetGenerator.GetGeodesicCellRawTerrainRadius(selectedCellIndex):F6}, finalSeafloorRadius={planetGenerator.GetGeodesicCellSeafloorRadius(selectedCellIndex):F6}, finalSurfaceRadius={planetGenerator.GetSurfaceRadiusAtDirection(centreDirection):F6}, seaLevelRadius={planetGenerator.GeodesicSeaLevelRadius:F6}, baseDepth={planetGenerator.GetGeodesicCellBaseWaterDepth(selectedCellIndex):F6}, finalBathymetryDepth={planetGenerator.GetGeodesicCellWaterDepth(selectedCellIndex):F6}, distanceToShore={(planetGenerator.IsGeodesicOceanWorldActive ? "N/A — OceanWorld" : planetGenerator.GetGeodesicCellDistanceToShore(selectedCellIndex).ToString("F6"))}, depth01={planetGenerator.GetGeodesicCellNormalizedDepth(selectedCellIndex):F3}, bathymetryRegion={planetGenerator.GetGeodesicCellBathymetryRegion(selectedCellIndex)}, basinNoiseContribution={planetGenerator.GetGeodesicCellBasinNoiseContribution(selectedCellIndex):F4}, oceanNeighborCount={planetGenerator.GetGeodesicOceanNeighborCount(selectedCellIndex)}, continentalInfluence01={planetGenerator.GetGeodesicCellContinentalInfluence01(selectedCellIndex):F3}, coastType={planetGenerator.GetGeodesicCellCoastType(selectedCellIndex)}, landComponentId={(planetGenerator.GetGeodesicCellLandComponentId(selectedCellIndex) >= 0 ? planetGenerator.GetGeodesicCellLandComponentId(selectedCellIndex).ToString() : "None")}, shelfProfile={planetGenerator.GetGeodesicCellShelfProfileType(selectedCellIndex)}, continentalShelfInfluence={planetGenerator.GetGeodesicCellContinentalShelfInfluence01(selectedCellIndex):F3}, oceanicIslandInfluence={planetGenerator.GetGeodesicCellOceanicIslandShelfInfluence01(selectedCellIndex):F3}, shelfWidthMul={planetGenerator.GetGeodesicCellLocalShelfWidthMultiplier(selectedCellIndex):F3}, continentalProfileWidthDeg={planetGenerator.GetGeodesicCellContinentalProfileShelfWidthDegrees(selectedCellIndex):F3}, finalShelfWidthDeg={planetGenerator.GetGeodesicCellFinalShelfWidthDegrees(selectedCellIndex):F3}, localShelfDepth={planetGenerator.GetGeodesicCellLocalShelfDepth(selectedCellIndex):F5}, approxCellSpacingDeg={planetGenerator.GetGeodesicCellApproxCellSpacingDegrees(selectedCellIndex):F3}, oceanicRelief(ridge/plateau/seamount/total)={planetGenerator.GetGeodesicCellRidgeContribution(selectedCellIndex):F5}/{planetGenerator.GetGeodesicCellPlateauContribution(selectedCellIndex):F5}/{planetGenerator.GetGeodesicCellSeamountContribution(selectedCellIndex):F5}/{planetGenerator.GetGeodesicCellTotalOceanicReliefContribution(selectedCellIndex):F5}{selectedLayeredOceanLog}";
            }

            Debug.Log(
                $"[GeodesicCellPicker] Selected cell={selectedCellIndex}, " +
                $"neighbors={selectedNeighborCount}, pentagon={selectedIsPentagon}, " +
                $"unitArea={selectedUnitArea:F8}{terrainDiagnostics}.",
                this);
        }

        return bestIndex;
    }

    private void Apply(int index)
    {
        selectedCellIndex = index;

        if (index < 0)
        {
            ClearSelection();
            return;
        }

        selectedNeighborCount = topology.NeighborCounts[index];
        selectedIsPentagon = topology.IsPentagon[index];
        selectedUnitArea = topology.UnitCellAreas[index];

        selectedNeighborIndices = new int[selectedNeighborCount];
        for (int slot = 0; slot < selectedNeighborCount; slot++)
        {
            selectedNeighborIndices[slot] = topology.Neighbors6[index * 6 + slot];
        }

        CacheSelectedLayeredOceanDiagnostics(index);
        showDetailedDebug = false;
        popupDynamicRefreshElapsed = 0f;
        CacheSelectedStaticPopupText(index);
        RefreshDynamicPopupText(true);

        popupScrollPosition = Vector2.zero;
        environmentScrollPosition = Vector2.zero;
        EnsurePopupRect(true);
    }

    private void CacheSelectedLayeredOceanDiagnostics(int cellIndex)
    {
        GeodesicOceanLayerGrid grid = oceanLayerDomain != null ? oceanLayerDomain.Grid : null;
        if (grid == null || cellIndex < 0 || cellIndex >= grid.CellCount)
        {
            selectedLayeredOceanLog = ", layeredOcean=unavailable";
            selectedLayeredOceanPopup = "unavailable";
            selectedCompactLayeredOceanPopup = "unavailable";
            return;
        }

        int activeCount = grid.ActiveLayerCountByCell[cellIndex];
        int topLayer = grid.GetTopLayerIndex(cellIndex);
        int bottomLayer = grid.GetBottomLayerIndex(cellIndex);
        float localDepth = grid.SourceOceanMask[cellIndex]
            ? Mathf.Max(0f, grid.OceanSurfaceRadius - grid.SourceSeafloorRadius[cellIndex])
            : 0f;
        float normalizedDepth = grid.MaximumOceanDepth > 0f
            ? Mathf.Clamp01(localDepth / grid.MaximumOceanDepth)
            : 0f;

        var log = new StringBuilder(320);
        var popup = new StringBuilder(320);
        var compactPopup = new StringBuilder(192);
        log.Append(", oceanLayerActiveCount=").Append(activeCount)
            .Append(", topLayerIndex=").Append(topLayer)
            .Append(", bottomLayerIndex=").Append(bottomLayer)
            .Append(", oceanLayerLocalDepth=").Append(localDepth.ToString("F6"))
            .Append(", oceanLayerNormalizedDepth=").Append(normalizedDepth.ToString("F3"));
        popup.Append("oceanLayerActiveCount=").Append(activeCount)
            .Append("\ntopLayerIndex=").Append(topLayer)
            .Append("\nbottomLayerIndex=").Append(bottomLayer)
            .Append("\nlocalOceanDepth=").Append(localDepth.ToString("F6"))
            .Append("\nnormalizedDepth=").Append(normalizedDepth.ToString("F3"));
        compactPopup.Append("Active layers: ").Append(activeCount);
        for (int layer = 0; layer < activeCount; layer++)
        {
            int node = grid.GetNodeIndex(cellIndex, layer);
            int horizontalDegree = GetHorizontalLayerDegree(grid, node);
            int verticalDegree = GetVerticalLayerDegree(grid, node);
            float centerDepth = grid.OceanSurfaceRadius - grid.LayerCenterRadius[node];
            log.Append(", layer[").Append(layer).Append("]={thickness=").Append(grid.LayerThickness[node].ToString("F6"))
                .Append(", geometricVolumeUnity3=").Append(grid.LayerVolume[node].ToString("G6")).Append(", physicalVolumeKm3=").Append(grid.PhysicalLayerVolumeKm3[node].ToString("G6"))
                .Append(", centerDepth=").Append(centerDepth.ToString("F6"))
                .Append(", horizontalDegree=").Append(horizontalDegree)
                .Append(", verticalDegree=").Append(verticalDegree).Append('}');
            popup.Append("\nlayer ").Append(layer)
                .Append(": thickness=").Append(grid.LayerThickness[node].ToString("F6"))
                .Append(", geometricVolumeUnity3=").Append(grid.LayerVolume[node].ToString("G6")).Append(", physicalVolumeKm3=").Append(grid.PhysicalLayerVolumeKm3[node].ToString("G6"))
                .Append(", centerDepth=").Append(centerDepth.ToString("F6"))
                .Append(", H/V degree=").Append(horizontalDegree).Append('/').Append(verticalDegree);
        }

        selectedLayeredOceanLog = log.ToString();
        selectedLayeredOceanPopup = popup.ToString();
        selectedCompactLayeredOceanPopup = compactPopup.ToString();
    }

    private void CacheSelectedStaticPopupText(int cellIndex)
    {
        if (planetGenerator == null)
        {
            selectedCompactStaticHeader = $"Cell index: {cellIndex}\nType: {(selectedIsPentagon ? "Pentagon" : "Hexagon")}";
            selectedCompactStaticOcean = string.Empty;
            selectedDetailedStaticPopup = selectedCompactStaticHeader;
            selectedCompactPopup = selectedCompactStaticHeader;
            selectedDetailedPopup = selectedDetailedStaticPopup;
            return;
        }

        bool ocean = planetGenerator.IsGeodesicCellOcean(cellIndex);
        float height = planetGenerator.GetCellTerrainHeight(cellIndex);
        float surfaceRadius = planetGenerator.GetCellSurfaceRadius(cellIndex);
        float rawRadius = planetGenerator.GetGeodesicCellRawTerrainRadius(cellIndex);
        float baseDepth = planetGenerator.GetGeodesicCellBaseWaterDepth(cellIndex);
        float finalDepth = planetGenerator.GetGeodesicCellWaterDepth(cellIndex);
        float radialDisplacement = surfaceRadius - rawRadius;
        PlanetTerrainSample sample = planetGenerator.EvaluateGeodesicTerrainSample(topology.CellDirections[cellIndex]);
        var compactHeader = new StringBuilder(128);
        compactHeader.Append("Cell index: ").Append(cellIndex)
            .Append("\nClassification: ").Append(planetGenerator.GetGeodesicCellSurfaceClassification(cellIndex))
            .Append("\nType: ").Append(selectedIsPentagon ? "Pentagon" : "Hexagon");
        selectedCompactStaticHeader = compactHeader.ToString();
        selectedCompactStaticOcean = string.Empty;
        if (ocean)
        {
            var compactOcean = new StringBuilder(256);
            compactOcean.Append("\n\nOcean\nLocal ocean depth: ").Append(finalDepth.ToString("F5"))
                .Append("\nNormalized depth: ").Append(planetGenerator.GetGeodesicCellNormalizedDepth(cellIndex).ToString("F3"))
                .Append("\nBathymetry region: ").Append(planetGenerator.GetGeodesicCellBathymetryRegion(cellIndex))
                .Append("\nDistance to shore: ").Append(planetGenerator.IsGeodesicOceanWorldActive ? "N/A — OceanWorld" : planetGenerator.GetGeodesicCellDistanceToShore(cellIndex).ToString("F5"))
                .Append("\n").Append(selectedCompactLayeredOceanPopup);
            selectedCompactStaticOcean = compactOcean.ToString();
        }

        float addedDepth = Mathf.Max(0f, finalDepth - baseDepth);
        var detailed = new StringBuilder(1800);
        detailed.Append("Cell\nIndex: ").Append(cellIndex).Append("\nType: ").Append(selectedIsPentagon ? "Pentagon" : "Hexagon")
            .Append("\nNeighbors: ").Append(selectedNeighborCount).Append("\nUnit area: ").Append(selectedUnitArea.ToString("F8"))
            .Append("\nPhysical area: ").Append((selectedUnitArea * planetGenerator.BasePlanetRadius * planetGenerator.BasePlanetRadius).ToString("F8"))
            .Append("\nNeighbor IDs: ").Append(BuildNeighborText())
            .Append("\n\nTerrain\nHeight: ").Append(height.ToString("F5")).Append("\nNormalized: ").Append(planetGenerator.GetCellNormalizedTerrainHeight(cellIndex).ToString("F3"))
            .Append("\nRaw radius: ").Append(rawRadius.ToString("F5")).Append("\nFinal radius: ").Append(surfaceRadius.ToString("F5"))
            .Append("\nContinent: ").Append(sample.ContinentValue.ToString("F3")).Append("\nMountain mask: ").Append(sample.MountainMask.ToString("F3")).Append("\nRidge: ").Append(sample.RidgeValue.ToString("F3"))
            .Append("\n\nLakes\n").Append(planetGenerator.GetGeodesicLakeCellDiagnostics(cellIndex)).Append("\nterrainBelowSeaLevel: ").Append(planetGenerator.IsGeodesicCellBelowSeaLevel(cellIndex)).Append("\noceanConnected: ").Append(ocean).Append("\npotentialLakeBasin: ").Append(planetGenerator.IsGeodesicCellPotentialLakeBasin(cellIndex)).Append("\nCoastal land: ").Append(planetGenerator.IsGeodesicCellCoastalLand(cellIndex)).Append("\n\nOcean\nClass: ").Append(planetGenerator.GetGeodesicCellOceanClassification(cellIndex)).Append("\nCoastline: ").Append(planetGenerator.IsGeodesicCellCoastline(cellIndex))
            .Append("\nSea level: ").Append(planetGenerator.GeodesicSeaLevelRadius.ToString("F5")).Append("\nOcean neighbors: ").Append(planetGenerator.GetGeodesicOceanNeighborCount(cellIndex))
            .Append("\nBase depth: ").Append(baseDepth.ToString("F5")).Append("\nFinal depth: ").Append(finalDepth.ToString("F5")).Append("\nDepth 01: ").Append(planetGenerator.GetGeodesicCellNormalizedDepth(cellIndex).ToString("F3"))
            .Append("\n\nLayered Ocean\nlayeredOcean: ").Append(selectedLayeredOceanPopup)
            .Append("\n\nBathymetry\nEnabled: ").Append(finalDepth > 0f || baseDepth > 0f || radialDisplacement < 0f).Append("\nRegion: ").Append(planetGenerator.GetGeodesicCellBathymetryRegion(cellIndex))
            .Append("\nDistance shore: ").Append(planetGenerator.IsGeodesicOceanWorldActive ? "N/A — OceanWorld" : planetGenerator.GetGeodesicCellDistanceToShore(cellIndex).ToString("F5"))
            .Append("\nAdded depth: ").Append(addedDepth.ToString("F5")).Append("\nRadial disp.: ").Append(radialDisplacement.ToString("F5")).Append("\nBasin noise: ").Append(planetGenerator.GetGeodesicCellBasinNoiseContribution(cellIndex).ToString("F4"))
            .Append("\nCoast type: ").Append(planetGenerator.GetGeodesicCellCoastType(cellIndex)).Append("\nShelf profile: ").Append(planetGenerator.GetGeodesicCellShelfProfileType(cellIndex)).Append("\nLand comp.: ").Append(planetGenerator.GetGeodesicCellLandComponentId(cellIndex))
            .Append("\nContinent 01: ").Append(planetGenerator.GetGeodesicCellContinentalInfluence01(cellIndex).ToString("F3")).Append("\nShelf infl.: ").Append(planetGenerator.GetGeodesicCellContinentalShelfInfluence01(cellIndex).ToString("F3")).Append("\nIsland infl.: ").Append(planetGenerator.GetGeodesicCellOceanicIslandShelfInfluence01(cellIndex).ToString("F3"))
            .Append("\nShelf width x: ").Append(planetGenerator.GetGeodesicCellLocalShelfWidthMultiplier(cellIndex).ToString("F3")).Append("\nCont. width°: ").Append(planetGenerator.GetGeodesicCellContinentalProfileShelfWidthDegrees(cellIndex).ToString("F3")).Append("\nFinal width°: ").Append(planetGenerator.GetGeodesicCellFinalShelfWidthDegrees(cellIndex).ToString("F3"))
            .Append("\nCell spacing°: ").Append(planetGenerator.GetGeodesicCellApproxCellSpacingDegrees(cellIndex).ToString("F3")).Append("\nShelf depth: ").Append(planetGenerator.GetGeodesicCellLocalShelfDepth(cellIndex).ToString("F5"))
            .Append("\nRidge relief: ").Append(planetGenerator.GetGeodesicCellRidgeContribution(cellIndex).ToString("F5")).Append("\nPlateau relief: ").Append(planetGenerator.GetGeodesicCellPlateauContribution(cellIndex).ToString("F5")).Append("\nSeamount relief: ").Append(planetGenerator.GetGeodesicCellSeamountContribution(cellIndex).ToString("F5")).Append("\nOcean relief: ").Append(planetGenerator.GetGeodesicCellTotalOceanicReliefContribution(cellIndex).ToString("F5"))
            .Append("\nModified: ").Append(!Mathf.Approximately(finalDepth, baseDepth) || !Mathf.Approximately(radialDisplacement, 0f));
        selectedDetailedStaticPopup = detailed.ToString();
        selectedCompactPopup = selectedCompactStaticHeader + "\nLocal temperature: unavailable\nIllumination / insolation: unavailable" + selectedCompactStaticOcean;
        selectedDetailedPopup = selectedDetailedStaticPopup + "\n\nSurface Temperature\nunavailable";
    }

    private void RefreshDynamicPopupText(bool force = false)
    {
        using (DynamicRefreshMarker.Auto())
        {
        if (!showSelectionPopup || selectedCellIndex < 0)
        {
            return;
        }

        popupDynamicRefreshElapsed += Time.unscaledDeltaTime;
        if (!force && popupDynamicRefreshElapsed < Mathf.Max(0.05f, popupDynamicRefreshInterval))
        {
            return;
        }

        popupDynamicRefreshElapsed = 0f;
        float kelvin = temperatureField != null ? temperatureField.GetCellTemperatureKelvin(selectedCellIndex) : float.NaN;
        TemperatureDisplayUnit displayUnit = temperatureDisplayAuthority != null ? temperatureDisplayAuthority.CurrentTemperatureDisplayUnit : TemperatureDisplayUnit.Kelvin;
        string temperatureText = float.IsFinite(kelvin) ? ReplicatorManager.FormatTemperature(kelvin, displayUnit) : MissingEnvironmentValue;
        GeodesicOceanLayerGrid localGrid = oceanLayerDomain != null ? oceanLayerDomain.Grid : null;
        if (localGrid != null && selectedCellIndex >= localGrid.CellCount)
            localGrid = null;
        RefreshEnvironment(localGrid, displayUnit, temperatureText);
        if (temperatureField == null || !temperatureField.IsInitialized)
        {
            selectedCompactPopup = selectedCompactStaticHeader + $"\nSelected surface temperature: {temperatureText}\nIllumination / insolation: unavailable" + selectedCompactStaticOcean;
            selectedDetailedPopup = selectedDetailedStaticPopup;
            return;
        }

        float insolation = temperatureField.GetCellInsolationCosine(selectedCellIndex);
        temperatureField.GetNeighborTemperatureStats(selectedCellIndex, out float neighborMin, out float neighborMean, out float neighborMax);
        bool hasActiveOceanLayer = localGrid != null && localGrid.ActiveLayerCountByCell[selectedCellIndex] > 0;
        int localLayer = hasActiveOceanLayer ? localGrid.GetBottomLayerIndex(selectedCellIndex) : 0;
        float localKelvin = kelvin;
        if (hasActiveOceanLayer && oceanTemperatureField != null && oceanTemperatureField.IsInitialized)
            localKelvin = oceanTemperatureField.GetLayerTemperatureKelvin(selectedCellIndex, localLayer);
        Vector3 selectedProbeWorld=selectedLocalPosition.sqrMagnitude>0f ? transform.TransformPoint(selectedLocalPosition) : selectedWorldPosition;
        Vector3 probeWorld=selectedProbeWorld;
        var thermalProbe=GeodesicVentTemperatureSample.Background(localKelvin);
        bool hasExperiencedTemperature=false;
        if(experiencedTemperatureField!=null && experiencedTemperatureField.IsInitialized) {
            if(hasActiveOceanLayer)
                hasExperiencedTemperature=experiencedTemperatureField.TryGetLayerProbe(selectedCellIndex,localLayer,selectedProbeWorld,out probeWorld,out thermalProbe);
            else hasExperiencedTemperature=experiencedTemperatureField.TrySampleTemperature(selectedCellIndex,0,selectedProbeWorld,kelvin,out thermalProbe);
        }
        string localTemperatureText=ReplicatorManager.FormatTemperature(localKelvin,displayUnit);
        string illumination = insolation > 0f ? "Day" : "Night";
        string compactDynamic = $"\nSelected surface temperature: {temperatureText}\nIllumination / insolation: {illumination} / {insolation:F4}";
        if(hasActiveOceanLayer) compactDynamic+=$"\nBottom L{localLayer} coarse: {localTemperatureText}";
        if(hasExperiencedTemperature) compactDynamic+=$"\nExperienced ({(hasActiveOceanLayer ? "bottom-center probe" : "clicked land point")}): {ReplicatorManager.FormatTemperature(thermalProbe.TemperatureKelvin,displayUnit)}";
        string detailedDynamic = $"\n\nSurface Temperature\nTemperature: {temperatureText}\nInsolation cosine: {insolation:F4}\nIllumination: {illumination}\nTarget equilibrium: {ReplicatorManager.FormatTemperature(temperatureField.GetCellTargetTemperatureKelvin(selectedCellIndex), displayUnit)}\nResponse multiplier: {temperatureField.GetCellEffectiveThermalResponseMultiplier(selectedCellIndex):F3}\nThermal category: {temperatureField.GetCellThermalCategory(selectedCellIndex)}\nNeighbor min/mean/max: {ReplicatorManager.FormatTemperature(neighborMin, displayUnit)} / {ReplicatorManager.FormatTemperature(neighborMean, displayUnit)} / {ReplicatorManager.FormatTemperature(neighborMax, displayUnit)}";
        selectedCompactPopup = selectedCompactStaticHeader + compactDynamic + selectedCompactStaticOcean;
        if(hasExperiencedTemperature)
            detailedDynamic+=$"\n\nExperienced Temperature — one position\nProbe: {(hasActiveOceanLayer ? "selected direction projected to bottom-layer center" : "clicked land surface")}, L{localLayer}\nWorld position: {probeWorld}\n{GeodesicExperiencedTemperatureField.DescribeTemperatureSample(thermalProbe,displayUnit)}\nMaximum thermal support: {experiencedTemperatureField.MaximumSupportRadius:G5} local U; falloff: {experiencedTemperatureField.VentMicrothermalRadius:G5} local U ({GeodesicPhysicalScale.LengthKilometres(experiencedTemperatureField.VentMicrothermalRadius):G5} horizontal km)";

        selectedDetailedPopup = selectedDetailedStaticPopup + detailedDynamic;
        }
    }

    private void RefreshEnvironment(GeodesicOceanLayerGrid grid, TemperatureDisplayUnit displayUnit, string surfaceTemperatureText)
    {
        bool atmosphereAvailable = atmosphereField != null && atmosphereField.IsInitialized;
        string pressure = atmosphereAvailable ? $"{atmosphereField.TotalPressureBar:G6} bar" : MissingEnvironmentValue;
        string nitrogen = atmosphereAvailable ? atmosphereField.GetPartialPressureBar(GeodesicAtmosphericGas.N2).ToString("G6") : MissingEnvironmentValue;
        atmosphereSummary = $"Atmosphere — global composition and pressure\nTotal pressure: {pressure} | N₂: {nitrogen}";

        environmentRows.Clear();
        environmentRows.Add(new[]
        {
            "Atm.", surfaceTemperatureText,
            GetAtmosphericResourceText(GeodesicAtmosphericGas.CO2),
            GetAtmosphericResourceText(GeodesicAtmosphericGas.O2),
            GetAtmosphericResourceText(GeodesicAtmosphericGas.CH4),
            GetAtmosphericResourceText(GeodesicAtmosphericGas.H2),
            GetAtmosphericResourceText(GeodesicAtmosphericGas.H2S),
            MissingEnvironmentValue, MissingEnvironmentValue
        });

        int layerCount = grid != null ? grid.ActiveLayerCountByCell[selectedCellIndex] : 0;
        string resourceStatus = string.Empty;
        bool resourcesAvailable = layerCount > 0 && TryGetResourceFieldStatus(selectedCellIndex, out resourceStatus);
        bool temperaturesAvailable = oceanTemperatureField != null && ReferenceEquals(oceanTemperatureField.SourceGrid, grid);
        for (int layer = 0; layer < layerCount; layer++)
        {
            environmentRows.Add(new[]
            {
                $"L{layer}",
                temperaturesAvailable && oceanTemperatureField.TryGetLayerTemperatureKelvin(selectedCellIndex, layer, out float kelvin)
                    ? ReplicatorManager.FormatTemperature(kelvin, displayUnit)
                    : MissingEnvironmentValue,
                GetResourceText(layer, GeodesicOceanResource.CO2, resourcesAvailable),
                GetResourceText(layer, GeodesicOceanResource.O2, resourcesAvailable),
                GetResourceText(layer, GeodesicOceanResource.CH4, resourcesAvailable),
                GetResourceText(layer, GeodesicOceanResource.H2, resourcesAvailable),
                GetResourceText(layer, GeodesicOceanResource.H2S, resourcesAvailable),
                GetResourceText(layer, GeodesicOceanResource.Fe2, resourcesAvailable),
                GetResourceText(layer, GeodesicOceanResource.OrganicC, resourcesAvailable)
            });
        }

        environmentWidthsDirty = true;
        environmentDebug = BuildOceanDebugText(grid, layerCount, resourceStatus) + BuildAtmosphereDebugText();
    }

    private string GetAtmosphericResourceText(GeodesicAtmosphericGas gas)
    {
        return atmosphereField != null && atmosphereField.IsInitialized
            ? FormatEnvironmentResource(atmosphereField.GetPartialPressureBar(gas))
            : MissingEnvironmentValue;
    }

    private string BuildAtmosphereDebugText()
    {
        if (atmosphereField == null || !atmosphereField.IsInitialized)
            return string.Empty;

        double halfLife = airSeaGasExchange != null ? airSeaGasExchange.EffectiveCommonHalfLifeSeconds : 0d;
        var text = new StringBuilder(640);
        text.Append("\n\nAtmosphere exchange diagnostics")
            .Append("\nAtmosphere inventory / bar (authoring): ").Append(atmosphereField.AtmosphereInventoryPerBarAuthoring.ToString("G9"))
            .Append("\nAtmosphere physical inventory / bar (concentration*km3): ").Append(atmosphereField.AtmosphereInventoryPerBar.ToString("G9"))
            .Append("\nEffective air-sea exchange half-life: ").Append(halfLife > 0d ? halfLife.ToString("G9") + " sim s" : "disabled (0)")
            .Append("\nExchange tick count: ").Append(atmosphereField.CompletedExchangeTicks);
        AppendAtmosphereTransfer(text, "CO2", GeodesicAtmosphericGas.CO2);
        AppendAtmosphereTransfer(text, "O2", GeodesicAtmosphericGas.O2);
        AppendAtmosphereTransfer(text, "CH4", GeodesicAtmosphericGas.CH4);
        AppendAtmosphereTransfer(text, "H2", GeodesicAtmosphericGas.H2);
        AppendAtmosphereTransfer(text, "H2S", GeodesicAtmosphericGas.H2S);
        return text.ToString();
    }

    private void AppendAtmosphereTransfer(StringBuilder text, string gas, GeodesicAtmosphericGas value)
    {
        GeodesicAirSeaExchangeDiagnostics exchange = airSeaGasExchange != null ? airSeaGasExchange.GetLastExchangeDiagnostics(value) : default;
        text.Append("\nCumulative net air-sea transfer ").Append(gas).Append(" (to ocean +): ")
            .Append(atmosphereField.GetCumulativeNetTransferToOcean(value).ToString("G9"))
            .Append("; last pressure bar ").Append(exchange.atmospherePressureBeforeBar.ToString("G6")).Append("->").Append(exchange.atmospherePressureAfterBar.ToString("G6"))
            .Append("; requested/applied inventory=").Append(exchange.requestedTransferToOceanInventory.ToString("G6")).Append('/').Append(exchange.appliedTransferToOceanInventory.ToString("G6"))
            .Append("; pressureDeltaBar=").Append(exchange.equivalentPressureDeltaBar.ToString("G6"))
            .Append("; atmosphere inventory=").Append(exchange.atmosphereInventoryBefore.ToString("G6")).Append("->").Append(exchange.atmosphereInventoryAfter.ToString("G6"))
            .Append("; donorClamps(atmosphere/ocean)=").Append(exchange.atmosphereDonorClampCount).Append('/').Append(exchange.oceanDonorClampCount);
    }

    private string BuildOceanDebugText(GeodesicOceanLayerGrid grid, int layerCount, string resourceStatus)
    {
        if (layerCount == 0) return string.Empty;

        StringBuilder text = detailedDynamicBuilder;
        text.Clear();
        text.Append("\nOcean layer diagnostics");
        if (resourceStatus.Length > 0) text.Append("\n").Append(resourceStatus);
        for (int layer = 0; layer < layerCount; layer++)
        {
            int node = grid.GetNodeIndex(selectedCellIndex, layer);
            float depth = grid.OceanSurfaceRadius - grid.LayerCenterRadius[node];
            text.Append($"\nL{layer}: depth {depth:F3} | authority GeodesicOceanTemperatureField");
        }
        for (int layer = layerCount; layer < grid.MaximumLayerCount; layer++)
            text.Append($"\nL{layer}: inactive");

        text.Append("\n\nSediment / precipitate (column inventory)");
        text.Append("\nS0: ").Append(oceanSedimentField != null && oceanSedimentField.IsInitialized ? oceanSedimentField.GetElementalSulfurInventory(selectedCellIndex).ToString("G6") : "--");
        text.Append("\nOxidized Fe(III): ").Append(oceanSedimentField != null && oceanSedimentField.IsInitialized ? oceanSedimentField.GetOxidizedIronInventory(selectedCellIndex).ToString("G6") : "--");
        text.Append("\nFeS: ").Append(oceanSedimentField != null && oceanSedimentField.IsInitialized ? oceanSedimentField.GetIronSulphideInventory(selectedCellIndex).ToString("G6") : "--");
        if (oceanSedimentVisual != null && oceanSedimentVisual.TryGetColumnTint(selectedCellIndex, out Vector3 weights, out float coverage, out int vertices))
        {
            text.Append($"\nColumn source weights S0 / Fe(III) / FeS: {weights.x:P1} / {weights.y:P1} / {weights.z:P1}")
                .Append($"\nColumn source coverage: {coverage:P1} | Contributing to render vertices: {vertices}")
                .Append($"\nDisplay floor / full tint: S0 {oceanSedimentVisual.SulfurTintFloor:G6}/{oceanSedimentVisual.SulfurFullTintReference:G6}, Fe(III) {oceanSedimentVisual.OxidizedIronTintFloor:G6}/{oceanSedimentVisual.OxidizedIronFullTintReference:G6}, FeS {oceanSedimentVisual.FeSTintFloor:G6}/{oceanSedimentVisual.IronSulphideFullTintReference:G6}")
                .Append($"\nTint uploaded to live terrain: yes | Applied revision: {oceanSedimentVisual.LastAppliedRevision} / {oceanSedimentField.VisualRevision}");
            if (oceanSedimentVisual.TryGetRenderedColumnTint(selectedCellIndex, out var rendered))
                text.Append($"\nUploaded mineral coverage (vertex mean) S0 / Fe(III) / FeS: {rendered.MeanMineralCoverage.x:P1} / {rendered.MeanMineralCoverage.y:P1} / {rendered.MeanMineralCoverage.z:P1}")
                    .Append($"\nUploaded coverage min / mean / max: {rendered.MinimumCoverage:P1} / {rendered.MeanCoverage:P1} / {rendered.MaximumCoverage:P1} | Local seabed vertices: {rendered.VertexCount}");
            else text.Append("\nUploaded coverage: no local seabed render vertices");
            text.Append($"\nTerrain tint rendering active: {oceanSedimentVisual.TerrainTintRenderingActive} | Coverage is before lighting and water blending");
        }
        else text.Append("\nTint uploaded to live terrain: no");
        return text.ToString();
    }

    private string GetResourceText(int layerIndex, GeodesicOceanResource resource, bool available)
    {
        return available && oceanResourceField.TryGetConcentration(selectedCellIndex, layerIndex, resource, out float concentration)
            ? FormatEnvironmentResource(concentration, 0.0001f)
            : MissingEnvironmentValue;
    }

    private static string FormatEnvironmentResource(double value, double fixedPointThreshold = 0.0001d)
    {
        if (!double.IsFinite(value)) return MissingEnvironmentValue;
        if (value == 0d) return "0";

        // Ocean concentrations arrive as floats, so their caller supplies a float-precision cutoff.
        return value.ToString(System.Math.Abs(value) >= fixedPointThreshold ? "0.####" : "0.00E+0");
    }

    private static int GetHorizontalLayerDegree(GeodesicOceanLayerGrid grid, int nodeIndex)
    {
        int degree = 0;
        for (int link = 0; link < grid.HorizontalLinkCount; link++)
        {
            if (grid.HorizontalNodeA[link] == nodeIndex || grid.HorizontalNodeB[link] == nodeIndex) degree++;
        }
        return degree;
    }

    private static int GetVerticalLayerDegree(GeodesicOceanLayerGrid grid, int nodeIndex)
    {
        int degree = 0;
        for (int link = 0; link < grid.VerticalLinkCount; link++)
        {
            if (grid.VerticalUpperNode[link] == nodeIndex || grid.VerticalLowerNode[link] == nodeIndex) degree++;
        }
        return degree;
    }

    private void OnGUI()
    {
        if (!showSelectionPopup || selectedCellIndex < 0)
        {
            return;
        }

        EnsurePopupRect(false);
        EnsurePopupStyles();

        popupRect = GUI.Window(
            GetInstanceID(),
            popupRect,
            DrawSelectionPopup,
            GUIContent.none,
            popupWindowStyle);
        popupRect = ClampPopupRect(popupRect);
    }

    private void DrawSelectionPopup(int windowId)
    {
        GUILayout.BeginVertical(GUILayout.ExpandHeight(true));
        DrawPopupHeader();

        popupScrollPosition = GUILayout.BeginScrollView(
            popupScrollPosition,
            false,
            true,
            GUIStyle.none,
            GUI.skin.verticalScrollbar,
            GUILayout.ExpandWidth(true),
            GUILayout.ExpandHeight(true));
        DrawDiagnostics();
        GUILayout.EndScrollView();

        DrawPopupFooter();
        GUILayout.EndVertical();

        float dragHeight = Mathf.Clamp(36f * GetUiScale(), 30f, 48f);
        GUI.DragWindow(new Rect(0f, 0f, popupRect.width, dragHeight));
    }

    private void DrawPopupHeader()
    {
        string type = selectedIsPentagon ? "Pentagon" : "Hexagon";
        string classification = planetGenerator != null ? planetGenerator.GetGeodesicCellSurfaceClassification(selectedCellIndex) : "Land";
        GUILayout.Label("Geodesic Cell Selection", popupHeaderStyle);
        GUILayout.Label($"Cell {selectedCellIndex} — {classification} — {type}", popupSummaryStyle);
        GUILayout.BeginHorizontal();
        if (GUILayout.Toggle(!showDetailedDebug, "Compact", popupButtonStyle) && showDetailedDebug)
        {
            showDetailedDebug = false;
            popupScrollPosition = Vector2.zero;
        }
        if (GUILayout.Toggle(showDetailedDebug, "Detailed Debug", popupButtonStyle) && !showDetailedDebug)
        {
            showDetailedDebug = true;
            popupScrollPosition = Vector2.zero;
        }
        GUILayout.EndHorizontal();
    }

    private void DrawDiagnostics()
    {
        GUILayout.Label(showDetailedDebug ? selectedDetailedPopup : selectedCompactPopup, popupLabelStyle);
        if (environmentRows.Count == 0) return;

        DrawEnvironment();
        if (showDetailedDebug && environmentDebug.Length > 0)
            GUILayout.Label(environmentDebug, popupLabelStyle);
    }

    private void DrawEnvironment()
    {
        DrawSection("Environment");
        GUILayout.Label(atmosphereSummary, popupLabelStyle);

        if (environmentWidthsDirty)
        {
            for (int column = 0; column < EnvironmentHeaders.Length; column++)
            {
                float width = environmentHeaderStyle.CalcSize(new GUIContent(EnvironmentHeaders[column])).x;
                foreach (string[] row in environmentRows)
                    width = Mathf.Max(width, environmentCellStyle.CalcSize(new GUIContent(row[column])).x);

                environmentColumnWidths[column] = Mathf.Ceil(width + 10f * cachedUiScale);
            }
            environmentWidthsDirty = false;
        }

        float tableWidth = 0f;
        foreach (float width in environmentColumnWidths)
            tableWidth += width;

        float rowHeight = Mathf.Ceil(Mathf.Max(environmentCellStyle.lineHeight, environmentHeaderStyle.lineHeight) + 4f * cachedUiScale);
        float tableHeight = rowHeight * (environmentRows.Count + 1);
        GUIStyle scrollbar = GUI.skin.horizontalScrollbar;
        float scrollbarHeight = scrollbar.fixedHeight + scrollbar.margin.top;
        Rect viewport = GUILayoutUtility.GetRect(0f, tableHeight + scrollbarHeight, GUILayout.ExpandWidth(true));

        // One scroll view clips the entire table, including the header row.
        environmentScrollPosition = GUI.BeginScrollView(viewport, environmentScrollPosition,
            new Rect(0f, 0f, tableWidth, tableHeight), false, false, scrollbar, GUIStyle.none);
        DrawEnvironmentRow(EnvironmentHeaders, 0f, rowHeight, environmentHeaderStyle);
        for (int row = 0; row < environmentRows.Count; row++)
            DrawEnvironmentRow(environmentRows[row], (row + 1) * rowHeight, rowHeight, environmentCellStyle);
        GUI.EndScrollView();
    }

    private void DrawEnvironmentRow(string[] cells, float y, float height, GUIStyle style)
    {
        float x = 0f;
        for (int column = 0; column < cells.Length; column++)
        {
            float width = environmentColumnWidths[column];
            GUI.Label(new Rect(x, y, width, height), cells[column], style);
            x += width;
        }
    }

    private void DrawPopupFooter()
    {
        GUILayout.BeginHorizontal();
        if (oceanSedimentVisual != null && oceanSedimentVisual.CanShowSeabed)
        {
            bool showSeabed = GUILayout.Toggle(oceanSedimentVisual.SeabedViewEnabled, "Seabed Sediment View", popupButtonStyle);
            oceanSedimentVisual.SetSeabedView(showSeabed);
        }
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Close", popupButtonStyle, GUILayout.Width(Mathf.Clamp(90f * GetUiScale(), 78f, 118f))))
        {
            ClearSelection();
        }
        GUILayout.EndHorizontal();
    }

    private void DrawSection(string title)
    {
        GUILayout.Space(Mathf.Clamp(6f * GetUiScale(), 4f, 9f));
        GUILayout.Label(title, popupSectionStyle);
    }

    private void DrawLine(string label, string value)
    {
        GUILayout.Label($"{label}: {value}", popupLabelStyle);
    }

    private string BuildNeighborText()
    {
        neighborBuilder.Clear();
        for (int i = 0; i < selectedNeighborIndices.Length; i++)
        {
            if (i > 0)
            {
                neighborBuilder.Append(", ");
            }

            neighborBuilder.Append(selectedNeighborIndices[i]);
        }

        return neighborBuilder.ToString();
    }

    private void EnsurePopupRect(bool selectedNewCell)
    {
        int screenWidth = Mathf.Max(1, Screen.width);
        int screenHeight = Mathf.Max(1, Screen.height);
        bool resolutionChanged = screenWidth != lastScreenWidth || screenHeight != lastScreenHeight;
        lastScreenWidth = screenWidth;
        lastScreenHeight = screenHeight;

        Vector2 size = CalculatePopupSize(screenWidth, screenHeight);
        if (!popupPositionInitialized || !rememberPopupPosition)
        {
            popupRect.x = popupScreenMargin;
            popupRect.y = popupScreenMargin;
            popupPositionInitialized = true;
        }

        if (resolutionChanged || selectedNewCell || !Mathf.Approximately(popupRect.width, size.x) || !Mathf.Approximately(popupRect.height, size.y))
        {
            popupRect.width = size.x;
            popupRect.height = size.y;
        }

        popupRect = ClampPopupRect(popupRect);
    }

    private Vector2 CalculatePopupSize(int screenWidth, int screenHeight)
    {
        float maxWidth = Mathf.Max(1f, screenWidth * Mathf.Clamp01(popupMaximumWidthFraction));
        float maxHeight = Mathf.Max(1f, screenHeight * Mathf.Clamp01(popupMaximumHeightFraction));
        float width = Mathf.Clamp(screenWidth * Mathf.Clamp01(popupWidthFraction), minimumPopupWidth, maxWidth);
        float height = Mathf.Clamp(screenHeight * Mathf.Clamp01(popupHeightFraction), minimumPopupHeight, maxHeight);
        float availableWidth = Mathf.Max(120f, screenWidth - (popupScreenMargin * 2f));
        float availableHeight = Mathf.Max(120f, screenHeight - (popupScreenMargin * 2f));
        return new Vector2(Mathf.Min(width, availableWidth), Mathf.Min(height, availableHeight));
    }

    private Rect ClampPopupRect(Rect rect)
    {
        float margin = Mathf.Max(0f, popupScreenMargin);
        float maxWidth = Mathf.Max(120f, Screen.width - (margin * 2f));
        float maxHeight = Mathf.Max(120f, Screen.height - (margin * 2f));
        rect.width = Mathf.Min(rect.width, maxWidth);
        rect.height = Mathf.Min(rect.height, maxHeight);
        rect.x = Mathf.Clamp(rect.x, margin, Mathf.Max(margin, Screen.width - margin - rect.width));
        rect.y = Mathf.Clamp(rect.y, margin, Mathf.Max(margin, Screen.height - margin - rect.height));
        return rect;
    }

    private bool IsScreenPositionInsidePopup(Vector2 screenPosition)
    {
        if (!showSelectionPopup || selectedCellIndex < 0)
        {
            return false;
        }

        Vector2 imguiPosition = new Vector2(screenPosition.x, Screen.height - screenPosition.y);
        return popupRect.Contains(imguiPosition);
    }

    private void EnsurePopupStyles()
    {
        float uiScale = GetUiScale();
        if (popupLabelStyle != null && Mathf.Approximately(cachedUiScale, uiScale))
        {
            return;
        }

        cachedUiScale = uiScale;
        int labelSize = Mathf.RoundToInt(13f * uiScale);
        int headerSize = Mathf.RoundToInt(16f * uiScale);
        int sectionSize = Mathf.RoundToInt(14f * uiScale);
        popupWindowStyle = new GUIStyle(GUI.skin.window)
        {
            padding = new RectOffset(Mathf.RoundToInt(10f * uiScale), Mathf.RoundToInt(10f * uiScale), Mathf.RoundToInt(8f * uiScale), Mathf.RoundToInt(8f * uiScale))
        };
        popupLabelStyle = new GUIStyle(GUI.skin.label) { fontSize = labelSize, wordWrap = true };
        environmentCellStyle = new GUIStyle(popupLabelStyle) { alignment = TextAnchor.MiddleCenter, wordWrap = false };
        environmentHeaderStyle = new GUIStyle(environmentCellStyle) { fontStyle = FontStyle.Bold };
        environmentWidthsDirty = true;
        popupHeaderStyle = new GUIStyle(GUI.skin.label) { fontSize = headerSize, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
        popupSectionStyle = new GUIStyle(GUI.skin.label) { fontSize = sectionSize, fontStyle = FontStyle.Bold };
        popupSummaryStyle = new GUIStyle(GUI.skin.label) { fontSize = labelSize, fontStyle = FontStyle.Italic, wordWrap = true };
        popupButtonStyle = new GUIStyle(GUI.skin.button) { fontSize = labelSize };
    }

    private float GetUiScale()
    {
        float resolutionScale = Mathf.Min(Screen.width / 1920f, Screen.height / 1080f);
        return Mathf.Clamp(resolutionScale * popupFontScale, 0.85f, 1.25f);
    }
}
