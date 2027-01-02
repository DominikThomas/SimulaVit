using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

public class ReplicatorHudPresenter
{
    private static readonly string MethanogenHudColor = "#" + ColorUtility.ToHtmlStringRGB(ReplicatorManager.MethanogenBaseColor);
    private static readonly string MethanotrophHudColor = "#" + ColorUtility.ToHtmlStringRGB(ReplicatorManager.MethanotrophBaseColor);

    private readonly int[] totalByLocomotion = new int[4];
    private readonly int[] chemosynthByLocomotion = new int[4];
    private readonly int[] hydrogenByLocomotion = new int[4];
    private readonly int[] photosynthByLocomotion = new int[4];
    private readonly int[] saprotrophByLocomotion = new int[4];
    private readonly int[] predatorByLocomotion = new int[4];
    private readonly int[] fermentByLocomotion = new int[4];
    private readonly int[] methanogenByLocomotion = new int[4];
    private readonly int[] methanotrophByLocomotion = new int[4];

    private List<Replicator> statisticsPopulation;
    private int statisticsFrame = -1;
    private int statisticsCount;
    internal const bool DefaultReuseFrameStatistics = true;
    internal bool ReuseFrameStatistics { get; set; } = DefaultReuseFrameStatistics;
    internal ReplicatorHudMeasurement Measurement { get; set; }

    internal void InvalidatePopulationStatistics()
    {
        statisticsFrame = -1;
        statisticsPopulation = null;
    }

    private GUIStyle hudStyle;
    private GUIStyle hudBackgroundStyle;
    private GUIStyle buttonStyle;

    private float hudMeanTempKelvin;
    private float hudMinTempKelvin;
    private float hudMaxTempKelvin;
    private float nextHudTempSampleTime;
    private GeodesicSurfaceTemperatureField geodesicTemperatureField;
    private GeodesicOceanResourceField geodesicOceanResourceField;
    private GeodesicAtmosphereField geodesicAtmosphereField;
    private PlanetGenerator geodesicResourcePlanetGenerator;

    private bool showMenu;
    private bool portraitShowReplicators;
    private bool showGeodesicAtmosphere;
    private bool initialized;

    private float guiScale = 1f;
    private float masterVolume = 1f;
    private string menuStatusMessage;
    private int lastEscapeToggleFrame = -1;
    private readonly GUIContent performanceCsvPath = new GUIContent();

    internal SimulationPerformanceAnalyzer PerformanceAnalyzer { get; set; }

    private const float ReferenceHeight = 1080f;
    private const float MinGuiScale = 1f;
    private const float MaxGuiScale = 2.5f;

    public void Draw(
        List<Replicator> agents,
        PlanetResourceMap planetResourceMap,
        int chemosynthAgentCount,
        int hydrogenotrophAgentCount,
        int photosynthAgentCount,
        int saprotrophAgentCount,
        int predatorAgentCount,
        int fermenterAgentCount,
        int methanogenAgentCount,
        int methanotrophAgentCount,
        ref TemperatureDisplayUnit temperatureDisplayUnit)
    {
        EnsureInitialized();

        if (Keyboard.current != null
            && Keyboard.current.escapeKey.wasPressedThisFrame
            && lastEscapeToggleFrame != Time.frameCount)
        {
            lastEscapeToggleFrame = Time.frameCount;
            ToggleMenu();
        }

        UpdateGuiScale();
        EnsureHudStyles();

        hudStyle.fontSize = Mathf.RoundToInt(14f * guiScale);
        buttonStyle.fontSize = Mathf.RoundToInt(13f * guiScale);

        int totalAgents = agents.Count;

        var measurement = Measurement;
        long statisticsStart = measurement != null ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        bool recounted = PreparePopulationStatistics(agents, Time.frameCount);
        measurement?.RecordStatistics(statisticsStart, recounted, totalAgents);
        long formattingStart = measurement != null ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        long formattingBytes = measurement?.ReadAllocatedBytes() ?? 0;

        PlanetGenerator hudGenerator = ResolveHudPlanetGenerator(planetResourceMap);
        bool geodesicWorld = hudGenerator != null && hudGenerator.CurrentGridType == PlanetGridType.GeodesicIcosphere;
        float globalCo2 = !geodesicWorld && planetResourceMap != null ? planetResourceMap.debugGlobalCO2 : 0f;
        float globalO2 = !geodesicWorld && planetResourceMap != null ? planetResourceMap.debugGlobalO2 : 0f;
        float globalCH4 = !geodesicWorld && planetResourceMap != null ? planetResourceMap.debugGlobalCH4 : 0f;

        float atmosphereTotal = Mathf.Max(0.0001f, globalCo2 + globalO2 + globalCH4);
        float co2Pct = (globalCo2 / atmosphereTotal) * 100f;
        float o2Pct = (globalO2 / atmosphereTotal) * 100f;
        float ch4Pct = (globalCH4 / atmosphereTotal) * 100f;

        SampleHudTemperatureStats(planetResourceMap);
        string dissolvedOceanText = BuildDissolvedOceanHudText(planetResourceMap);

        string atmosphereText = geodesicWorld
            ? "Environment — Geodesic\n" +
              (showGeodesicAtmosphere
                  ? BuildGeodesicAtmosphereHudText(hudGenerator)
                  : dissolvedOceanText +
                    $"Surface Temperature Mean: {ReplicatorManager.FormatTemperature(hudMeanTempKelvin, temperatureDisplayUnit)}\n" +
                    $"Surface Temperature Min: {ReplicatorManager.FormatTemperature(hudMinTempKelvin, temperatureDisplayUnit)}\n" +
                    $"Surface Temperature Max: {ReplicatorManager.FormatTemperature(hudMaxTempKelvin, temperatureDisplayUnit)}")
            : GetAtmosphereHudHeader(planetResourceMap) + "\n" +
              $"CO2: {globalCo2:0.000} ({co2Pct:0.0}%)\n" +
              $"O2: {globalO2:0.000} ({o2Pct:0.0}%)\n" +
              $"CH4: {globalCH4:0.000} ({ch4Pct:0.0}%)\n" +
              dissolvedOceanText +
              $"{(geodesicTemperatureField != null && geodesicTemperatureField.IsInitialized ? "Surface mean" : "Temp Mean")}: {ReplicatorManager.FormatTemperature(hudMeanTempKelvin, temperatureDisplayUnit)}\n" +
              $"{(geodesicTemperatureField != null && geodesicTemperatureField.IsInitialized ? "Surface min" : "Temp Min")}: {ReplicatorManager.FormatTemperature(hudMinTempKelvin, temperatureDisplayUnit)}\n" +
              $"{(geodesicTemperatureField != null && geodesicTemperatureField.IsInitialized ? "Surface max" : "Temp Max")}: {ReplicatorManager.FormatTemperature(hudMaxTempKelvin, temperatureDisplayUnit)}";

        float safeTotal = Mathf.Max(1f, totalAgents);
        string replicatorsText =
            "Replicators (Passive/Amoeboid/Flagellum/Anchored)\n" +
            $"Total: {FormatLocomotionCounts(totalByLocomotion)} ({FormatTotalCount(totalByLocomotion)})";

        // --- Build ALL metabolisms (including Hydrogen) ---
        var metabolisms = new List<(string label, string color, int count, string locomotion)>
        {
            ("Hydrogen", "#D9FFFF", hydrogenotrophAgentCount, FormatLocomotionCounts(hydrogenByLocomotion)),
            ("Sulfur", "#FFD54A", chemosynthAgentCount, FormatLocomotionCounts(chemosynthByLocomotion)),
            ("Photo", "#79E07E", photosynthAgentCount, FormatLocomotionCounts(photosynthByLocomotion)),
            ("Sapro", "#62B0FF", saprotrophAgentCount, FormatLocomotionCounts(saprotrophByLocomotion)),
            ("Predator", "#FF5A5A", predatorAgentCount, FormatLocomotionCounts(predatorByLocomotion)),
            ("Ferment", "#FF8C1A", fermenterAgentCount, FormatLocomotionCounts(fermentByLocomotion)),
            ("Methanogen", MethanogenHudColor, methanogenAgentCount, FormatLocomotionCounts(methanogenByLocomotion)),
            ("Methanotroph", MethanotrophHudColor, methanotrophAgentCount, FormatLocomotionCounts(methanotrophByLocomotion))
        };

        // --- Keep Hydrogen always, filter others ---
        var filtered = metabolisms
            .Where(m => m.label == "Hydrogen" || m.count > 0)
            .ToList();

        // --- Sort ALL by count (descending) ---
        filtered.Sort((a, b) => b.count.CompareTo(a.count));

        // --- Build text ---
        foreach (var m in filtered)
        {
            float percent = safeTotal > 0 ? 100f * m.count / safeTotal : 0f;

            replicatorsText +=
                $"\n<color={m.color}>{m.label}:</color> {m.locomotion} ({percent:0.0}%)";
        }

        measurement?.RecordFormatting(formattingStart, formattingBytes);
        long layoutStart = measurement != null ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        Matrix4x4 oldMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(new Vector3(guiScale, guiScale, 1f));

        float scaledScreenWidth = Screen.width / guiScale;
        float scaledScreenHeight = Screen.height / guiScale;
        bool isPortrait = Screen.height > Screen.width;

        float panelWidth = isPortrait
            ? Mathf.Clamp(scaledScreenWidth * 0.92f, 300f, 520f)
            : Mathf.Clamp(scaledScreenWidth * 0.22f, 360f, 700f);
        const float padding = 14f;
        const float lineHeight = 24f;
        const float edgeMargin = 24f;

        float rightX = scaledScreenWidth - panelWidth - edgeMargin;

        float contentWidth = panelWidth - 2f * padding;

        float atmosphereTextHeight = hudStyle.CalcHeight(new GUIContent(atmosphereText), contentWidth);
        float replicatorTextHeight = hudStyle.CalcHeight(new GUIContent(replicatorsText), contentWidth);

        float atmosphereHeight = atmosphereTextHeight + (padding * 2f);
        float replicatorHeight = replicatorTextHeight + (padding * 2f);

        measurement?.RecordLayout(layoutStart);
        long controlsStart = measurement != null ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        if (isPortrait)
        {
            DrawPortraitHud(
                rightX,
                edgeMargin,
                panelWidth,
                padding,
                lineHeight,
                atmosphereText,
                replicatorsText,
                atmosphereHeight,
                replicatorHeight,
                ref temperatureDisplayUnit);
        }
        else
        {
            Rect atmosphereRect = new Rect(rightX, edgeMargin, panelWidth, atmosphereHeight);
            GUI.Box(atmosphereRect, GUIContent.none, hudBackgroundStyle);
            GUI.Label(
                new Rect(
                    atmosphereRect.x + padding,
                    atmosphereRect.y + padding,
                    panelWidth - 2f * padding,
                    atmosphereHeight - 2f * padding),
                atmosphereText,
                hudStyle);
            if (geodesicWorld) DrawGeodesicEnvironmentTabs(atmosphereRect, padding, lineHeight);

            Rect tempUnitButtonRect = new Rect(rightX, atmosphereRect.yMax + 6f, panelWidth, lineHeight);
            if (GUI.Button(tempUnitButtonRect, $"Temp Unit: {GetTemperatureUnitLabel(temperatureDisplayUnit)}", buttonStyle))
            {
                temperatureDisplayUnit =
                    (TemperatureDisplayUnit)(((int)temperatureDisplayUnit + 1) % Enum.GetValues(typeof(TemperatureDisplayUnit)).Length);
            }

            Rect replicatorRect = new Rect(
                rightX,
                scaledScreenHeight - replicatorHeight - edgeMargin,
                panelWidth,
                replicatorHeight);

            GUI.Box(replicatorRect, GUIContent.none, hudBackgroundStyle);
            GUI.Label(
                new Rect(
                    replicatorRect.x + padding,
                    replicatorRect.y + padding,
                    panelWidth - 2f * padding,
                    replicatorHeight - 2f * padding),
                replicatorsText,
                hudStyle);
        }

        DrawMenu(scaledScreenWidth, scaledScreenHeight);

        GUI.matrix = oldMatrix;
        measurement?.RecordControls(controlsStart);
    }

    internal bool PreparePopulationStatistics(List<Replicator> agents, int frame)
    {
        if (ReuseFrameStatistics && statisticsFrame == frame && ReferenceEquals(statisticsPopulation, agents)
            && statisticsCount == agents.Count)
            return false;

        Array.Clear(totalByLocomotion, 0, totalByLocomotion.Length);
        Array.Clear(chemosynthByLocomotion, 0, chemosynthByLocomotion.Length);
        Array.Clear(hydrogenByLocomotion, 0, hydrogenByLocomotion.Length);
        Array.Clear(photosynthByLocomotion, 0, photosynthByLocomotion.Length);
        Array.Clear(saprotrophByLocomotion, 0, saprotrophByLocomotion.Length);
        Array.Clear(predatorByLocomotion, 0, predatorByLocomotion.Length);
        Array.Clear(fermentByLocomotion, 0, fermentByLocomotion.Length);
        Array.Clear(methanogenByLocomotion, 0, methanogenByLocomotion.Length);
        Array.Clear(methanotrophByLocomotion, 0, methanotrophByLocomotion.Length);

        for (int i = 0; i < agents.Count; i++)
        {
            int locomotionIndex = Mathf.Clamp((int)agents[i].locomotion, 0, totalByLocomotion.Length - 1);
            totalByLocomotion[locomotionIndex]++;

            if (agents[i].metabolism == MetabolismType.Hydrogenotrophy)
            {
                hydrogenByLocomotion[locomotionIndex]++;
            }
            else if (agents[i].metabolism == MetabolismType.Photosynthesis)
            {
                photosynthByLocomotion[locomotionIndex]++;
            }
            else if (agents[i].metabolism == MetabolismType.Saprotrophy)
            {
                saprotrophByLocomotion[locomotionIndex]++;
            }
            else if (agents[i].metabolism == MetabolismType.Predation)
            {
                predatorByLocomotion[locomotionIndex]++;
            }
            else if (agents[i].metabolism == MetabolismType.Fermentation)
            {
                fermentByLocomotion[locomotionIndex]++;
            }
            else if (agents[i].metabolism == MetabolismType.Methanogenesis)
            {
                methanogenByLocomotion[locomotionIndex]++;
            }
            else if (agents[i].metabolism == MetabolismType.Methanotrophy)
            {
                methanotrophByLocomotion[locomotionIndex]++;
            }
            else
            {
                chemosynthByLocomotion[locomotionIndex]++;
            }
        }

        if (ReuseFrameStatistics)
        {
            statisticsPopulation = agents;
            statisticsFrame = frame;
            statisticsCount = agents.Count;
        }
        return true;
    }

    internal int PopulationStatistic(LocomotionType locomotion, MetabolismType? metabolism = null)
    {
        int[] counts = metabolism switch
        {
            null => totalByLocomotion,
            MetabolismType.Hydrogenotrophy => hydrogenByLocomotion,
            MetabolismType.Photosynthesis => photosynthByLocomotion,
            MetabolismType.Saprotrophy => saprotrophByLocomotion,
            MetabolismType.Predation => predatorByLocomotion,
            MetabolismType.Fermentation => fermentByLocomotion,
            MetabolismType.Methanogenesis => methanogenByLocomotion,
            MetabolismType.Methanotrophy => methanotrophByLocomotion,
            _ => chemosynthByLocomotion
        };
        return counts[(int)locomotion];
    }

    private void EnsureInitialized()
    {
        if (initialized)
        {
            return;
        }

        initialized = true;
        masterVolume = EcologyPlayerStorage.IsIsolated ? 1f : PlayerPrefs.GetFloat("MasterVolume", 1f);
        AudioListener.volume = masterVolume;
    }

    private PlanetGenerator ResolveHudPlanetGenerator(PlanetResourceMap planetResourceMap)
    {
        if (geodesicResourcePlanetGenerator == null)
        {
            geodesicResourcePlanetGenerator = UnityEngine.Object.FindFirstObjectByType<PlanetGenerator>();
        }
        return geodesicResourcePlanetGenerator;
    }

    private string GetAtmosphereHudHeader(PlanetResourceMap planetResourceMap)
    {
        PlanetGenerator generator = ResolveHudPlanetGenerator(planetResourceMap);
        return generator != null && generator.CurrentGridType == PlanetGridType.GeodesicIcosphere
            ? "Atmosphere (global; geodesic coupling not migrated)"
            : "Atmosphere (global average)";
    }

    private string BuildDissolvedOceanHudText(PlanetResourceMap planetResourceMap)
    {
        PlanetGenerator generator = ResolveHudPlanetGenerator(planetResourceMap);
        if (generator == null || generator.CurrentGridType != PlanetGridType.GeodesicIcosphere)
        {
            float dissolvedFe2Total = planetResourceMap != null ? planetResourceMap.debugDissolvedFe2PlusTotal : 0f;
            float dissolvedFe2OceanMean = planetResourceMap != null ? planetResourceMap.debugDissolvedFe2PlusOceanMean : 0f;
            float dissolvedFe2RemainingPct = planetResourceMap != null ? planetResourceMap.debugDissolvedFe2PlusRemainingFraction * 100f : 0f;
            return $"Dissolved Fe2+: {dissolvedFe2OceanMean:0.000} avg / {dissolvedFe2Total:0.0} total ({dissolvedFe2RemainingPct:0.0}% rem)\n";
        }

        if (geodesicOceanResourceField == null || !ReferenceEquals(geodesicResourcePlanetGenerator, generator))
        {
            geodesicResourcePlanetGenerator = generator;
            geodesicOceanResourceField = generator.GetComponent<GeodesicOceanResourceField>();
        }

        if (geodesicOceanResourceField == null || !geodesicOceanResourceField.IsInitialized)
        {
            return "Ocean dissolved resources: unavailable\n";
        }

        return
            "Ocean dissolved resources (volume-weighted mean)\n" +
            $"CO2: {FormatOceanMean(GeodesicOceanResource.CO2)}\n" +
            $"O2: {FormatOceanMean(GeodesicOceanResource.O2)}\n" +
            $"CH4: {FormatOceanMean(GeodesicOceanResource.CH4)}\n" +
            $"H2: {FormatOceanMean(GeodesicOceanResource.H2)}\n" +
            $"H2S: {FormatOceanMean(GeodesicOceanResource.H2S)}\n" +
            $"Fe2: {FormatOceanMean(GeodesicOceanResource.Fe2)}\n" +
            $"OrganicC: {FormatOceanMean(GeodesicOceanResource.OrganicC)}\n";
    }

    private string FormatOceanMean(GeodesicOceanResource resource)
    {
        double concentration = geodesicOceanResourceField.GetVolumeWeightedMeanConcentration(resource);
        return concentration > 0d && concentration < 0.001d
            ? concentration.ToString("0.##e+0")
            : concentration.ToString("0.###");
    }

    private string BuildGeodesicAtmosphereHudText(PlanetGenerator generator)
    {
        if (geodesicAtmosphereField == null || !ReferenceEquals(geodesicAtmosphereField.gameObject, generator.gameObject))
            geodesicAtmosphereField = generator.GetComponent<GeodesicAtmosphereField>();
        if (geodesicAtmosphereField == null || !geodesicAtmosphereField.IsInitialized)
            return "Global atmosphere: unavailable";

        return
            $"Total pressure (bar): {geodesicAtmosphereField.TotalPressureBar:G6}\n" +
            $"N2 partial pressure: {geodesicAtmosphereField.GetPartialPressureBar(GeodesicAtmosphericGas.N2):G6}\n" +
            $"CO2 partial pressure: {geodesicAtmosphereField.GetPartialPressureBar(GeodesicAtmosphericGas.CO2):G6}\n" +
            $"O2 partial pressure: {geodesicAtmosphereField.GetPartialPressureBar(GeodesicAtmosphericGas.O2):G6}\n" +
            $"CH4 partial pressure: {geodesicAtmosphereField.GetPartialPressureBar(GeodesicAtmosphericGas.CH4):G6}\n" +
            $"H2 partial pressure: {geodesicAtmosphereField.GetPartialPressureBar(GeodesicAtmosphericGas.H2):G6}\n" +
            $"H2S partial pressure: {geodesicAtmosphereField.GetPartialPressureBar(GeodesicAtmosphericGas.H2S):G6}\n" +
            (geodesicTemperatureField != null && geodesicTemperatureField.IsInitialized
                ? $"Climate greenhouse: {geodesicTemperatureField.TotalGreenhouseDeltaKelvin:G4} K (CO2 {geodesicTemperatureField.CO2GreenhouseDeltaKelvin:G4}, CH4 {geodesicTemperatureField.CH4GreenhouseDeltaKelvin:G4})\nPressure inertia: {geodesicTemperatureField.PressureInertiaMultiplier:G4}x"
                : "Climate coupling: unavailable");
    }

    private void DrawGeodesicEnvironmentTabs(Rect panelRect, float padding, float lineHeight)
    {
        const float gap = 4f;
        const float oceanWidth = 58f;
        const float atmosphereWidth = 86f;
        float y = panelRect.y + padding;
        float atmosphereX = panelRect.xMax - padding - atmosphereWidth;
        if (GUI.Button(new Rect(atmosphereX - gap - oceanWidth, y, oceanWidth, lineHeight), "Ocean", buttonStyle))
            showGeodesicAtmosphere = false;
        if (GUI.Button(new Rect(atmosphereX, y, atmosphereWidth, lineHeight), "Atmosphere", buttonStyle))
            showGeodesicAtmosphere = true;
    }

    private void SampleHudTemperatureStats(PlanetResourceMap planetResourceMap)
    {
        if (geodesicTemperatureField == null)
        {
            geodesicTemperatureField = UnityEngine.Object.FindFirstObjectByType<GeodesicSurfaceTemperatureField>();
        }
        if (geodesicTemperatureField != null && geodesicTemperatureField.IsInitialized)
        {
            hudMeanTempKelvin = geodesicTemperatureField.AreaWeightedMeanTemperatureKelvin;
            hudMinTempKelvin = geodesicTemperatureField.MinimumTemperatureKelvin;
            hudMaxTempKelvin = geodesicTemperatureField.MaximumTemperatureKelvin;
            return;
        }
        if (planetResourceMap == null)
        {
            hudMeanTempKelvin = 0f;
            hudMinTempKelvin = 0f;
            hudMaxTempKelvin = 0f;
            return;
        }

        if (Time.unscaledTime < nextHudTempSampleTime)
        {
            return;
        }

        nextHudTempSampleTime = Time.unscaledTime + 0.5f;
        planetResourceMap.GetTemperatureStats(out hudMeanTempKelvin, out hudMinTempKelvin, out hudMaxTempKelvin);
    }

    private static string GetTemperatureUnitLabel(TemperatureDisplayUnit unit)
    {
        switch (unit)
        {
            case TemperatureDisplayUnit.Kelvin:
                return "K";
            case TemperatureDisplayUnit.Fahrenheit:
                return "°F";
            default:
                return "°C";
        }
    }

    private void EnsureHudStyles()
    {
        if (hudStyle != null && hudBackgroundStyle != null && buttonStyle != null)
        {
            return;
        }

        hudStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(14f * guiScale),
            richText = true,
            alignment = TextAnchor.UpperLeft
        };
        hudStyle.normal.textColor = Color.white;
        hudStyle.wordWrap = true;

        Texture2D backgroundTexture = new Texture2D(1, 1);
        backgroundTexture.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.55f));
        backgroundTexture.Apply();

        hudBackgroundStyle = new GUIStyle(GUI.skin.box);
        hudBackgroundStyle.normal.background = backgroundTexture;
        hudBackgroundStyle.padding = new RectOffset(8, 8, 8, 8);

        buttonStyle = new GUIStyle(GUI.skin.button)
        {
            fontSize = Mathf.RoundToInt(13f * guiScale),
            alignment = TextAnchor.MiddleCenter
        };
    }

    private static string FormatLocomotionCounts(int[] counts)
    {
        return $"{counts[0]}/{counts[1]}/{counts[2]}/{counts[3]}";
    }

    private static string FormatTotalCount(int[] counts)
    {
        return $"{counts[0] + counts[1] + counts[2] + counts[3]}";
    }


    private void UpdateGuiScale()
    {
        float scaleFromHeight = Screen.height / ReferenceHeight;
        guiScale = Mathf.Clamp(scaleFromHeight, MinGuiScale, MaxGuiScale);
    }

    internal void ToggleMenu()
    {
        showMenu = !showMenu;
        SetPauseState(showMenu);
    }

    private void DrawMenu(float scaledScreenWidth, float scaledScreenHeight)
    {
        if (!showMenu)
        {
            return;
        }

        const float width = 360f;
        const float baseHeight = 398f;
        const float contentWidth = width - 32f;
        performanceCsvPath.text = PerformanceAnalyzer != null ? PerformanceAnalyzer.ActiveCsvOutputPath : null;
        bool showCsvPath = !string.IsNullOrEmpty(performanceCsvPath.text);
        float csvPathHeight = showCsvPath ? hudStyle.CalcHeight(performanceCsvPath, contentWidth) : 0f;
        float height = baseHeight + (showCsvPath ? csvPathHeight + 36f : 0f);

        Rect rect = new Rect(
            (scaledScreenWidth - width) * 0.5f,
            (scaledScreenHeight - height) * 0.5f,
            width,
            height);

        GUI.Box(rect, "Menu", hudBackgroundStyle);

        float x = rect.x + 16f;
        float y = rect.y + 40f;

        GUI.Label(
            new Rect(x, y, contentWidth, 28f),
            $"Master Volume: {Mathf.RoundToInt(masterVolume * 100f)}%",
            hudStyle);

        y += 30f;

        float newVolume = GUI.HorizontalSlider(new Rect(x, y, contentWidth, 24f), masterVolume, 0f, 1f);
        if (!Mathf.Approximately(newVolume, masterVolume))
        {
            masterVolume = newVolume;
            AudioListener.volume = masterVolume;
            if (!EcologyPlayerStorage.IsIsolated)
            {
                PlayerPrefs.SetFloat("MasterVolume", masterVolume);
                PlayerPrefs.Save();
            }
        }

        y += 44f;

        if (GUI.Button(new Rect(x, y, contentWidth, 36f), "Resume", buttonStyle))
        {
            showMenu = false;
            SetPauseState(false);
        }

        y += 46f;

        if (GUI.Button(new Rect(x, y, contentWidth, 36f), "Save Simulation", buttonStyle))
        {
            SimulationSaveLoadService saveLoadService = ResolveSaveLoadService();
            if (saveLoadService != null)
            {
                string path = saveLoadService.SaveLatestManualSnapshot();
                menuStatusMessage = string.IsNullOrEmpty(path) ? saveLoadService.LastError ?? "Save failed." : $"Saved: {System.IO.Path.GetFileName(path)}";
            }
            else
            {
                menuStatusMessage = "Save service not found.";
                Debug.LogWarning("Save Simulation was clicked, but no SimulationSaveLoadService was found.");
            }
        }

        y += 46f;

        if (GUI.Button(new Rect(x, y, contentWidth, 36f), "Load Latest Save", buttonStyle))
        {
            SimulationSaveLoadService saveLoadService = ResolveSaveLoadService();
            if (saveLoadService != null)
            {
                menuStatusMessage = saveLoadService.LoadLatestSave()
                    ? "Simulation loaded." : saveLoadService.LastError ?? "Load failed.";
            }
            else
            {
                menuStatusMessage = "Save service not found.";
                Debug.LogWarning("Load Latest Save was clicked, but no SimulationSaveLoadService was found.");
            }
        }

        y += 46f;

        if (GUI.Button(new Rect(x, y, contentWidth, 36f), "Exit to Main Menu", buttonStyle))
        {
            showMenu = false;
            SetPauseState(false);

            SimulationStartupController startupController = UnityEngine.Object.FindFirstObjectByType<SimulationStartupController>();
            if (startupController != null)
            {
                startupController.ExitToMainMenu();
            }
            else
            {
                menuStatusMessage = "Startup controller not found.";
                Debug.LogWarning("Exit to Main Menu was clicked, but no SimulationStartupController was found.");
            }
        }

        y += 46f;

        if (GUI.Button(new Rect(x, y, contentWidth, 36f), "Exit Application", buttonStyle))
        {
            SetPauseState(false);
            QuitGame();
        }

        if (!string.IsNullOrEmpty(menuStatusMessage))
        {
            y += 42f;
            GUI.Label(new Rect(x, y, contentWidth, 40f), menuStatusMessage, hudStyle);
        }

        if (showCsvPath)
        {
            float pathY = rect.y + baseHeight - 8f;
            GUI.Label(new Rect(x, pathY, contentWidth, csvPathHeight), performanceCsvPath, hudStyle);
            if (GUI.Button(new Rect(x, pathY + csvPathHeight + 6f, contentWidth, 28f), "Copy performance CSV path", buttonStyle))
                GUIUtility.systemCopyBuffer = performanceCsvPath.text;
        }
    }

    private static SimulationSaveLoadService ResolveSaveLoadService()
    {
        SimulationSaveLoadService service = UnityEngine.Object.FindFirstObjectByType<SimulationSaveLoadService>();
        if (service != null)
        {
            return service;
        }

        ReplicatorManager manager = UnityEngine.Object.FindFirstObjectByType<ReplicatorManager>();
        return manager != null ? manager.gameObject.AddComponent<SimulationSaveLoadService>() : null;
    }

    private void DrawPortraitHud(
        float panelX,
        float panelY,
        float panelWidth,
        float padding,
        float lineHeight,
        string atmosphereText,
        string replicatorsText,
        float atmosphereHeight,
        float replicatorHeight,
        ref TemperatureDisplayUnit temperatureDisplayUnit)
    {
        float compactPanelHeight = Mathf.Min(
            Mathf.Max(atmosphereHeight, replicatorHeight),
            (Screen.height / guiScale) * 0.55f);
        string selectedText = portraitShowReplicators ? replicatorsText : atmosphereText;
        float contentHeight = hudStyle.CalcHeight(new GUIContent(selectedText), panelWidth - 2f * padding);
        float panelHeight = Mathf.Max(compactPanelHeight, contentHeight + (padding * 2f));

        Rect panelRect = new Rect(panelX, panelY, panelWidth, panelHeight);
        GUI.Box(panelRect, GUIContent.none, hudBackgroundStyle);
        GUI.Label(
            new Rect(
                panelRect.x + padding,
                panelRect.y + padding,
                panelWidth - 2f * padding,
                panelHeight - 2f * padding),
            selectedText,
            hudStyle);
        PlanetGenerator generator = ResolveHudPlanetGenerator(null);
        if (!portraitShowReplicators && generator != null && generator.CurrentGridType == PlanetGridType.GeodesicIcosphere)
            DrawGeodesicEnvironmentTabs(panelRect, padding, lineHeight);

        float controlsY = panelRect.yMax + 6f;
        float thirdWidth = (panelWidth - 12f) / 3f;
        if (GUI.Button(new Rect(panelX, controlsY, thirdWidth, lineHeight), "Atmosphere", buttonStyle))
        {
            portraitShowReplicators = false;
        }

        if (GUI.Button(new Rect(panelX + thirdWidth + 6f, controlsY, thirdWidth, lineHeight), "Replicators", buttonStyle))
        {
            portraitShowReplicators = true;
        }

        if (GUI.Button(new Rect(panelX + (thirdWidth + 6f) * 2f, controlsY, thirdWidth, lineHeight), $"Temp: {GetTemperatureUnitLabel(temperatureDisplayUnit)}", buttonStyle))
        {
            temperatureDisplayUnit =
                (TemperatureDisplayUnit)(((int)temperatureDisplayUnit + 1) % Enum.GetValues(typeof(TemperatureDisplayUnit)).Length);
        }
    }

    private static void SetPauseState(bool paused)
    {
        Time.timeScale = paused ? 0f : 1f;
    }

    private static void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
