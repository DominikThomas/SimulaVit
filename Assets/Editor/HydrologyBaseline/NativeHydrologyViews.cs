using System;
using System.IO;
using System.Linq;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Render the live campaign preview with the existing Unity/URP screenshot helper.
internal sealed class NativeHydrologyViews
{
    internal const GeodesicCoastalOverlay Overlays = GeodesicCoastalOverlay.Isolated |
        GeodesicCoastalOverlay.MissingContact | GeodesicCoastalOverlay.Corridors | GeodesicCoastalOverlay.Carving;

    [Serializable]
    private sealed class Plan
    {
        public string experiment, displacedHash, topologyHash, oceanMaskHash;
        public bool matchedVariants;
        public int matchedSeed;
        public Site[] sites;
    }

    [Serializable]
    private sealed class Site
    {
        public string name;
        public Vector3 focus, witness;
        public float distance;
    }

    private readonly Plan plan;

    private NativeHydrologyViews(Plan plan) => this.plan = plan;

    internal static NativeHydrologyViews Load(string path)
    {
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            throw new InvalidOperationException("Coastal view capture requires a graphics device.");
        var plan = CoastalAuditCampaign.Read<Plan>(path);
        if (plan?.sites == null || plan.sites.Length == 0 || plan.sites.Any(s =>
                string.IsNullOrEmpty(s.name) || s.name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                s.focus.sqrMagnitude < 1f || !(s.distance > 0f) || !float.IsFinite(s.distance)))
            throw new InvalidDataException("Invalid native hydrology view plan.");
        return new NativeHydrologyViews(plan);
    }

    internal void Capture(string experiment, PlanetGenerator planet, Scene scene,
        GeodesicCoastalAuditResult result, string directory)
    {
        if (plan.matchedVariants ? result.seed != plan.matchedSeed : plan.experiment != experiment) return;
        if ((!plan.matchedVariants && (result.displacedHash != plan.displacedHash || result.topologyHash != plan.topologyHash)) ||
            result.oceanMaskHash != plan.oceanMaskHash)
            throw new InvalidOperationException("Visual replay differs from the measured terrain, topology or ocean mask.");
        var camera = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Camera>(true))
            .Single(c => c.CompareTag("MainCamera"));
        var daylight = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Light>(true))
            .FirstOrDefault(light => light.type == LightType.Directional && light.gameObject.name == "Directional Light");
        var overlay = planet.transform.Find("Coastal terrain audit");
        if (overlay == null) throw new InvalidOperationException("Native coastal overlay was not generated.");
        var shader = Shader.Find("SimulaVit/GeodesicVertexColorURP");
        if (shader == null) throw new InvalidOperationException("Native audit shader was not loaded.");
        directory = Path.Combine(directory, "views");
        Directory.CreateDirectory(directory);
        CoastalAuditCampaign.WriteJson(Path.Combine(directory, "sites.json"), plan);

        camera.fieldOfView = 35f;
        camera.nearClipPlane = .01f;
        camera.scene = scene;
        camera.overrideSceneCullingMask = EditorSceneManager.GetSceneCullingMask(scene);
        camera.useOcclusionCulling = false;
        camera.enabled = false;
        int changedPairs = 0;
        foreach (var site in plan.sites)
        {
            Vector3 direction = planet.transform.TransformDirection(site.focus.normalized);
            Vector3 up = Mathf.Abs(direction.y) < .95f ? Vector3.up : Vector3.forward;
            if (daylight != null)
            {
                // Use the scene's daylight, with a fixed sun angle relative to the
                // selected site for both arms and both overlay states.
                Vector3 sunward = (direction + Vector3.Cross(direction, up).normalized * .55f).normalized;
                daylight.transform.rotation = Quaternion.LookRotation(-sunward, up);
                daylight.enabled = true;
            }
            camera.transform.SetPositionAndRotation(planet.transform.TransformPoint(site.focus) + direction * site.distance,
                Quaternion.LookRotation(-direction, up));
            string normal = Path.Combine(directory, site.name + "-normal.png");
            string diagnostic = Path.Combine(directory, site.name + "-audit.png");
            overlay.gameObject.SetActive(false);
            RiverUphillDebugCapture.Image(camera, normal);
            overlay.gameObject.SetActive(true);
            using var witness = new GeodesicCoastalOverlayView(planet, shader, GeodesicCoastalOverlay.Unresolved);
            if (site.witness != Vector3.zero)
                witness.Markers(GeodesicCoastalOverlay.Unresolved, new[] { site.witness }, result.renderSubdivision, result.sea);
            RiverUphillDebugCapture.Image(camera, diagnostic);
            if (!File.ReadAllBytes(normal).SequenceEqual(File.ReadAllBytes(diagnostic))) changedPairs++;
        }
        if (changedPairs == 0) throw new InvalidOperationException("No view showed a rendered diagnostic overlay.");
    }
}
