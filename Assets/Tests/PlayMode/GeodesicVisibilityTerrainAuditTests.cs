using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using static GeodesicVisibilityGeometry;
using Object = UnityEngine.Object;

public sealed class GeodesicVisibilityTerrainAuditTests
{
    [Serializable]
    private sealed class Evidence
    {
        public int seed, baseVertices, baseTriangles, liveVertices, liveTriangles;
        public int baseUnpairedEdges, baseWindingMismatches, liveUnpairedEdges, liveNonManifoldEdges, liveWindingMismatches, testedRays;
        public bool foundUncoveredRadialRay, foundGeometricBoundary;
        public double rayX, rayY, rayZ, angularOffset, witnessOutsideMargin, boundaryClearance;
        public Vector3 boundaryStart, boundaryEnd;
        public string liveMesh, shader, unityContext;
        public int renderQueue;
        public bool rendererEnabled;
    }

    [UnityTest]
    public IEnumerator AuditGeneratedTerrain()
    {
        const string scenePath = "Assets/PlanetScene.unity";
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        string configPath = Environment.GetEnvironmentVariable("SIMULAVIT_VISIBILITY_TERRAIN_CONFIG");
        string output = Environment.GetEnvironmentVariable("SIMULAVIT_TEST_OUTPUT");
        if (string.IsNullOrEmpty(configPath)) Assert.Ignore("Supply a resolved config in SIMULAVIT_VISIBILITY_TERRAIN_CONFIG.");
        Assert.That(File.Exists(configPath), Is.True, "Use an archived resolved config.");
        Assert.That(Directory.Exists(output), Is.True, "Use the local launcher so the audit has its own output directory.");
        Assert.That(SceneManager.GetSceneByPath(scenePath).isLoaded, Is.False);
        Scene previous = SceneManager.GetActiveScene();
        var savedRandom = UnityEngine.Random.state;
        yield return SceneManager.LoadSceneAsync(scenePath, LoadSceneMode.Additive);
        Scene scene = SceneManager.GetSceneByPath(scenePath);
        var startup = Object.FindFirstObjectByType<SimulationStartupController>();
        var planet = Object.FindFirstObjectByType<PlanetGenerator>();
        try
        {
            Assert.That(startup.gameObject.scene, Is.EqualTo(scene));
            Assert.That(planet.gameObject.scene, Is.EqualTo(scene));
            typeof(SimulationStartupController).GetField("saveStartupConfigOnStart", fields).SetValue(startup, false);
            Assert.That(SceneManager.SetActiveScene(scene), Is.True);
            while (!startup.HasEnteredStartupMenu) yield return null;
            var config = SimulationStartupController.DeserializeSavedConfig(File.ReadAllText(configPath), startup.SceneStartupDefaults);
            Assert.That(config.gridType, Is.EqualTo(PlanetGridType.GeodesicIcosphere));
            Assert.That(config.useRandomSeed, Is.False);
            var apply = typeof(SimulationStartupController).GetMethod("ApplyConfigStages", fields);
            var stages = (IEnumerable<PlanetGenerationProgress>)apply.Invoke(startup, new object[] { config });
            using (var steps = stages.GetEnumerator())
            {
                while (!planet.IsPlanetInitialized && steps.MoveNext()) yield return null;
            }
            Assert.That(planet.IsPlanetInitialized, Is.True);
            planet.DiscardGeodesicSnapshot();
            var rivers = planet.GetComponent<GeodesicRiverSystem>();
            var original = (Mesh)typeof(GeodesicRiverSystem).GetField("sourceTerrainMesh", fields).GetValue(rivers);
            var renderer = planet.GetComponent<MeshRenderer>();
            Mesh actual = planet.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(actual, Is.Not.SameAs(original));
            var evidence = Audit(original, actual);
            evidence.seed = config.planetSeed;
            evidence.liveMesh = actual.name;
            evidence.shader = renderer.sharedMaterial.shader.name;
            evidence.renderQueue = renderer.sharedMaterial.renderQueue;
            evidence.rendererEnabled = renderer.enabled && !renderer.forceRenderingOff;
            evidence.unityContext = Application.platform.ToString();
            File.WriteAllText(Path.Combine(output, "terrain-coverage.json"), JsonUtility.ToJson(evidence, true));
            Assert.That(evidence.baseUnpairedEdges, Is.Zero, "Control, the source sphere is closed by index.");
            Assert.That(evidence.baseWindingMismatches, Is.Zero, "Control, each source edge must cancel.");
            Assert.That(evidence.liveUnpairedEdges, Is.Positive, "Exercise the split terrain path.");
            Assert.That(evidence.shader, Is.EqualTo("SimulaVit/GeodesicVertexColorURP"));
            Assert.That(evidence.renderQueue, Is.EqualTo(2000));
            Assert.That(evidence.rendererEnabled, Is.True);
        }
        finally
        {
            if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            if (scene.IsValid() && scene.isLoaded) SceneManager.UnloadSceneAsync(scene);
            UnityEngine.Random.state = savedRandom;
        }
        while (scene.isLoaded) yield return null;
    }

    private static Evidence Audit(Mesh original, Mesh actual)
    {
        var vertices = actual.vertices;
        var indices = actual.triangles;
        var points = Array.ConvertAll(vertices, position => new Point(position));
        var welded = new Dictionary<Vector3, int>(vertices.Length);
        var ids = new int[vertices.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            if (!welded.TryGetValue(vertices[i], out int id)) welded.Add(vertices[i], id = i);
            ids[i] = id;
        }
        var baseEdges = Edges(original.triangles, null);
        var edges = Edges(indices, ids);
        var boundary = edges.Where(edge => edge.Value.Winding != 0)
            .Select(edge => (a: (int)(edge.Key >> 32), b: (int)(uint)edge.Key)).ToArray();
        var evidence = new Evidence
        {
            baseVertices = original.vertexCount, baseTriangles = (int)original.GetIndexCount(0) / 3,
            liveVertices = actual.vertexCount, liveTriangles = indices.Length / 3,
            baseUnpairedEdges = baseEdges.Count(edge => edge.Value.Count != 2),
            baseWindingMismatches = baseEdges.Count(edge => edge.Value.Winding != 0),
            liveUnpairedEdges = edges.Count(edge => edge.Value.Count == 1),
            liveNonManifoldEdges = edges.Count(edge => edge.Value.Count > 2),
            liveWindingMismatches = boundary.Length
        };
        // A midpoint separated from every other non-cancelled edge cannot
        // belong to a coincident split, even where vertex indices disagree.
        // Cap the quadratic test on meshes with many seam edges.
        const int boundaryLimit = 64;
        const double boundaryGuard = 1e-9;
        var witnesses = new List<(double clearance, Point midpoint, Point normal)>();
        foreach (var edge in boundary.Take(boundaryLimit))
        {
            Point start = points[edge.a], end = points[edge.b];
            var midpoint = new Point((start.X + end.X) * .5, (start.Y + end.Y) * .5, (start.Z + end.Z) * .5);
            double nearestSquared = double.PositiveInfinity;
            foreach (var other in boundary)
            {
                if (edge == other) continue;
                Point from = points[other.a], delta = points[other.b] - from, relative = midpoint - from;
                double fraction = Math.Clamp(relative.Dot(delta) / delta.LengthSquared, 0, 1);
                nearestSquared = Math.Min(nearestSquared, (relative - delta * fraction).LengthSquared);
            }
            double separation = Math.Sqrt(nearestSquared);
            if (!double.IsFinite(separation) || separation <= boundaryGuard) continue;
            if (separation > evidence.boundaryClearance)
            {
                evidence.foundGeometricBoundary = true;
                evidence.boundaryStart = vertices[edge.a];
                evidence.boundaryEnd = vertices[edge.b];
                evidence.boundaryClearance = separation;
            }
            var normal = start.Cross(end);
            if (normal.LengthSquared > 1e-20) witnesses.Add((separation, Unit(midpoint), Unit(normal)));
        }

        // Closure and angular opacity are distinct. Try both sides of a few
        // boundaries and require a positive ray to miss every emitted triangle.
        double[] offsets = { 1e-9, -1e-9, 1e-7, -1e-7, 1e-6, -1e-6, 1e-5, -1e-5 };
        foreach (var witness in witnesses.OrderByDescending(w => w.clearance).Take(4))
        foreach (double offset in offsets)
        {
            Point direction = Unit(witness.midpoint - witness.normal * offset);
            evidence.testedRays++;
            if (TryFindClearRadialRay(points, indices, direction, out double margin))
            {
                evidence.foundUncoveredRadialRay = true;
                evidence.rayX = direction.X;
                evidence.rayY = direction.Y;
                evidence.rayZ = direction.Z;
                evidence.angularOffset = Math.Abs(offset);
                evidence.witnessOutsideMargin = margin;
                return evidence;
            }
        }
        return evidence;
    }

    private static Dictionary<ulong, (int Count, int Winding)> Edges(int[] indices, int[] ids)
    {
        var edges = new Dictionary<ulong, (int Count, int Winding)>(indices.Length / 2);
        for (int i = 0; i < indices.Length; i += 3)
            for (int k = 0; k < 3; k++)
            {
                int a = indices[i + k], b = indices[i + (k + 1) % 3];
                if (ids != null) { a = ids[a]; b = ids[b]; }
                if (a == b) continue;
                ulong key = ((ulong)(uint)Math.Min(a, b) << 32) | (uint)Math.Max(a, b);
                edges.TryGetValue(key, out var seen);
                edges[key] = (seen.Count + 1, seen.Winding + (a < b ? 1 : -1));
            }
        return edges;
    }

    private static bool TryFindClearRadialRay(Point[] positions, int[] indices, Point ray, out double clearance)
    {
        // Each triangle spans a positive cone. One confidently negative and
        // one confidently positive edge determinant excludes the ray for either
        // winding, including triangles nearly coplanar with the origin.
        const double determinantGuard = 1e-12;
        clearance = double.PositiveInfinity;
        for (int i = 0; i < indices.Length; i += 3)
        {
            Point a = positions[indices[i]], b = positions[indices[i + 1]], c = positions[indices[i + 2]];
            double ab = a.Cross(b).Dot(ray), bc = b.Cross(c).Dot(ray), ca = c.Cross(a).Dot(ray);
            double min = Math.Min(ab, Math.Min(bc, ca)), max = Math.Max(ab, Math.Max(bc, ca));
            if (min < -determinantGuard && max > determinantGuard)
            {
                clearance = Math.Min(clearance, Math.Min(-min, max));
                continue;
            }
            var normal = (b - a).Cross(c - a);
            double plane = normal.Dot(a), direction = normal.Dot(ray);
            if ((plane < -determinantGuard && direction > determinantGuard) ||
                (plane > determinantGuard && direction < -determinantGuard))
            {
                clearance = Math.Min(clearance, Math.Min(Math.Abs(plane), Math.Abs(direction)));
                continue;
            }
            return false;
        }
        return true;
    }

    private static Point Unit(Point p) => p * (1 / Math.Sqrt(p.LengthSquared));
}
