using System;
using Unity.Burst;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;

[Serializable]
internal sealed class GeodesicBenchmarkEnvironment
{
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

    public static GeodesicBenchmarkEnvironment Read(Camera camera, ReplicatorManager manager)
    {
        int quality = QualitySettings.GetQualityLevel();
        Resolution display = Screen.currentResolution;
        var pipeline = GraphicsSettings.currentRenderPipeline;
        return new GeodesicBenchmarkEnvironment
        {
            unityVersion = Application.unityVersion,
            context = Application.isEditor ? "Editor PlayMode" : "Standalone test Player",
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
            screenWidth = Screen.width, screenHeight = Screen.height, gameViewWidth = camera.pixelWidth, gameViewHeight = camera.pixelHeight,
            displayWidth = display.width, displayHeight = display.height, displayRefreshHz = display.refreshRateRatio.value,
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

    public bool MatchesWindow(Camera camera, ReplicatorManager manager, int requestedSpeed) =>
        camera.isActiveAndEnabled && manager.enableRendering && manager.SimulationSpeedMultiplier == requestedSpeed &&
        camera.pixelWidth == gameViewWidth && camera.pixelHeight == gameViewHeight && Screen.width == screenWidth && Screen.height == screenHeight &&
        QualitySettings.GetQualityLevel() == qualityIndex && QualitySettings.vSyncCount == vSyncCount && Application.targetFrameRate == targetFrameRate &&
        Application.isFocused == applicationFocused && Profiler.enabled == profilerEnabled && Time.timeScale == timeScale &&
        camera.transform.position == cameraPosition && camera.transform.rotation == cameraRotation;
}
