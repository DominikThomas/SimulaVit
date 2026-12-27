using System;
using Unity.Burst;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;

[Serializable]
internal sealed class GeodesicBenchmarkEnvironment
{
    public const string Rendered = "Rendered", Headless = "Headless";
    public const string Adaptive = "RenderedFrameCapped", Fixed = "FixedStep1Over30";
    public const string PolicyVariable = "SIMULAVIT_BENCHMARK_ENVIRONMENT";
    public const string OutputVariable = "SIMULAVIT_BENCHMARK_OUTPUT";

    public static string ParseSelection(string selection) => selection switch
    {
        null or "" or Rendered => Rendered,
        Headless => Headless,
        _ => throw new ArgumentException($"Unknown benchmark environment '{selection}'.")
    };

    internal static bool SupportsRenderedProfiling(bool headless, bool editor, bool batchMode,
        RuntimePlatform platform, GraphicsDeviceType graphicsDevice, bool supportsInstancing) =>
        !headless && graphicsDevice != GraphicsDeviceType.Null && supportsInstancing &&
        (editor ? !batchMode : platform == RuntimePlatform.WindowsPlayer);

    public string measurementEnvironment, timestepPolicy, environmentUpdates;
    public int jobWorkers;
    public float fixedSimulationStep;
    public string unityVersion, context, platform, scriptingBackend, operatingSystem, processor, graphicsDevice, graphicsApi;
    public string graphicsDriver, quality, renderPipeline, colorSpace, fullScreenMode;
    public bool development, batchMode, burstEnabled, profilerEnabled, applicationFocused, renderAgents, cameraHdr, cameraMsaa;
    public bool cameraOrthographic;
    public int cpuThreads, ramMiB, vramMiB, screenWidth, screenHeight, displayWidth, displayHeight, gameViewWidth, gameViewHeight;
    public int vSyncCount, targetFrameRate, qualityIndex, antiAliasing;
    public float bufferWidthScale, bufferHeightScale, timeScale, fixedDelta, maxDelta, captureDelta;
    public float cameraFieldOfView, cameraOrthographicSize, cameraNear, cameraFar;
    public double displayRefreshHz;
    public Vector3 cameraPosition;
    public Quaternion cameraRotation;
    public int cameraLayerMask;

    public static GeodesicBenchmarkEnvironment Read(Camera camera, ReplicatorManager manager, bool headless)
    {
        int quality = QualitySettings.GetQualityLevel();
        Resolution display = headless ? default : Screen.currentResolution;
        var pipeline = GraphicsSettings.currentRenderPipeline;
        return new GeodesicBenchmarkEnvironment
        {
            measurementEnvironment = headless ? Headless : Rendered, timestepPolicy = headless ? Fixed : Adaptive,
            environmentUpdates = "Normal Unity Update loop driven by authoritative simulation clock",
            jobWorkers = Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount,
            fixedSimulationStep = headless ? ReplicatorSimulationPipeline.BenchmarkStepSeconds : 0,
            unityVersion = Application.unityVersion,
            context = SimulationPerformanceAnalyzer.BenchmarkExecutionContext,
            platform = Application.platform.ToString(),
#if ENABLE_IL2CPP
            scriptingBackend = "IL2CPP",
#else
            scriptingBackend = "Mono",
#endif
            operatingSystem = SystemInfo.operatingSystem, processor = SystemInfo.processorType, cpuThreads = SystemInfo.processorCount,
            ramMiB = SystemInfo.systemMemorySize, vramMiB = SystemInfo.graphicsMemorySize, graphicsDevice = SystemInfo.graphicsDeviceName,
            graphicsApi = SystemInfo.graphicsDeviceType.ToString(), graphicsDriver = SystemInfo.graphicsDeviceVersion,
            development = Debug.isDebugBuild, batchMode = Application.isBatchMode,
            burstEnabled = BurstCompiler.IsEnabled, profilerEnabled = Profiler.enabled, applicationFocused = Application.isFocused,
            screenWidth = headless ? 0 : Screen.width, screenHeight = headless ? 0 : Screen.height,
            gameViewWidth = headless ? 0 : camera.pixelWidth, gameViewHeight = headless ? 0 : camera.pixelHeight,
            displayWidth = display.width, displayHeight = display.height, displayRefreshHz = headless ? 0 : display.refreshRateRatio.value,
            fullScreenMode = Screen.fullScreenMode.ToString(), targetFrameRate = Application.targetFrameRate,
            vSyncCount = QualitySettings.vSyncCount, qualityIndex = quality, quality = QualitySettings.names[quality],
            antiAliasing = QualitySettings.antiAliasing, colorSpace = QualitySettings.activeColorSpace.ToString(),
            renderPipeline = pipeline == null ? "Built-in" : pipeline.name,
            bufferWidthScale = ScalableBufferManager.widthScaleFactor, bufferHeightScale = ScalableBufferManager.heightScaleFactor,
            timeScale = Time.timeScale, fixedDelta = Time.fixedDeltaTime, maxDelta = Time.maximumDeltaTime, captureDelta = Time.captureDeltaTime,
            cameraPosition = camera.transform.position, cameraRotation = camera.transform.rotation, cameraLayerMask = camera.cullingMask,
            cameraFieldOfView = camera.fieldOfView, cameraOrthographic = camera.orthographic, cameraOrthographicSize = camera.orthographicSize,
            cameraNear = camera.nearClipPlane, cameraFar = camera.farClipPlane, cameraHdr = camera.allowHDR, cameraMsaa = camera.allowMSAA,
            renderAgents = manager.enableRendering
        };
    }

    public bool MatchesWindow(Camera camera, ReplicatorManager manager, int requestedSpeed) => measurementEnvironment == Headless
        ? !camera.isActiveAndEnabled && !manager.enableRendering && manager.SimulationSpeedMultiplier == requestedSpeed &&
            SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null && Profiler.enabled == profilerEnabled && Time.timeScale == timeScale
        :
        camera.isActiveAndEnabled && manager.enableRendering && manager.SimulationSpeedMultiplier == requestedSpeed &&
        camera.pixelWidth == gameViewWidth && camera.pixelHeight == gameViewHeight && Screen.width == screenWidth && Screen.height == screenHeight &&
        QualitySettings.GetQualityLevel() == qualityIndex && QualitySettings.vSyncCount == vSyncCount && Application.targetFrameRate == targetFrameRate &&
        Application.isFocused == applicationFocused && Profiler.enabled == profilerEnabled && Time.timeScale == timeScale &&
        camera.transform.position == cameraPosition && camera.transform.rotation == cameraRotation;
}
