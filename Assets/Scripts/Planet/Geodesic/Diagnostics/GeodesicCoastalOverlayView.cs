using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

internal sealed class GeodesicCoastalOverlayView : IDisposable
{
    internal static readonly (GeodesicCoastalOverlay Flag, string Label, Color32 Colour)[] Layers =
    {
        (GeodesicCoastalOverlay.Isolated, "Isolated submerged terrain (blue)", new Color32(90, 155, 255, 255)),
        (GeodesicCoastalOverlay.Classification, "Ocean classification disagreement (magenta)", new Color32(255, 65, 185, 255)),
        (GeodesicCoastalOverlay.Unresolved, "Unresolved river terminals (white)", new Color32(255, 255, 255, 255)),
        (GeodesicCoastalOverlay.MissingContact, "Ocean outlets with missing rendered contact (yellow)", new Color32(255, 226, 35, 255)),
        (GeodesicCoastalOverlay.Infill, "Geological infill (green)", new Color32(95, 220, 100, 255)),
        (GeodesicCoastalOverlay.Carving, "Valley cuts (cyan)", new Color32(30, 230, 230, 255)),
        (GeodesicCoastalOverlay.Corridors, "Sediment corridor terrain edits (orange / scarlet)", new Color32(255, 143, 30, 255)),
        (GeodesicCoastalOverlay.CoastalFill, "Coastal depression fill (mint)", new Color32(40, 255, 172, 255)),
        (GeodesicCoastalOverlay.CoastalCut, "Coastal breach cuts (violet)", new Color32(174, 98, 255, 255))
    };

    private readonly GameObject root;
    private readonly Material material;
    private readonly List<Mesh> meshes = new List<Mesh>();
    private readonly GeodesicCoastalOverlay selection;
    private readonly float radius;

    internal GeodesicCoastalOverlayView(PlanetGenerator planet, Shader shader, GeodesicCoastalOverlay selection)
    {
        this.selection = selection;
        radius = planet.BasePlanetRadius;
        root = new GameObject("Coastal terrain audit") { layer = planet.gameObject.layer };
        root.transform.SetParent(planet.transform, false);
        material = new Material(shader) { name = "Coastal audit colours" };
        material.SetFloat("_AmbientStrength", 1f);
        material.SetFloat("_DiffuseStrength", 0f);
    }

    internal void Terrain(GeodesicCoastalOverlay flag, GeodesicHydrologyTopology graph,
        float[] heights, Func<int, int> category, float minimumRadius = 0f)
    {
        if ((selection & flag) == 0) return;
        var layer = Array.Find(Layers, value => value.Flag == flag);
        var values = new int[graph.CellCount];
        for (int v = 0; v < values.Length; v++) values[v] = category(v);
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        var colours = new List<Color32>();
        float lift = radius * 0.000035f * (Array.IndexOf(Layers, layer) + 1);
        for (int i = 0; i < graph.Triangles.Length; i += 3)
        {
            for (int k = 0; k < 3; k++)
            {
                int vertex = graph.Triangles[i + k];
                if (values[vertex] == 0) continue;
                var a = Position(vertex);
                var b = Position(graph.Triangles[i + (k + 1) % 3]);
                var c = Position(graph.Triangles[i + (k + 2) % 3]);
                int start = vertices.Count;
                Add(a); Add((a + b) * .5f); Add((a + b + c) / 3f); Add((a + c) * .5f);
                triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
                triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);
                Color32 colour = values[vertex] < 0 ? new Color32(235, 49, 56, 255) : layer.Colour;
                for (int j = 0; j < 4; j++) colours.Add(colour);

                void Add(Vector3 position) => vertices.Add(position + position.normalized * lift);
            }
        }
        Publish(layer.Label, vertices, triangles, colours);

        Vector3 Position(int v) => graph.CellDirections[v] * Mathf.Max(heights[v], minimumRadius);
    }

    internal void Markers(GeodesicCoastalOverlay flag, IEnumerable<Vector3> positions, int subdivision, float sea)
    {
        if ((selection & flag) == 0) return;
        var layer = Array.Find(Layers, value => value.Flag == flag);
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        var colours = new List<Color32>();
        float size = radius * Mathf.Clamp(.12f / (1 << subdivision), .0015f, .008f);
        foreach (var position in positions)
        {
            Vector3 up = position.normalized;
            Vector3 side = Vector3.Cross(up, Mathf.Abs(up.y) < .9f ? Vector3.up : Vector3.right).normalized * size;
            Vector3 forward = Vector3.Cross(up, side).normalized * size;
            Vector3 center = up * (Mathf.Max(sea, position.magnitude) + size * .5f);
            int start = vertices.Count;
            vertices.Add(center + side);
            vertices.Add(center + forward);
            vertices.Add(center - side);
            vertices.Add(center - forward);
            triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
            triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);
            for (int k = 0; k < 4; k++) colours.Add(layer.Colour);
        }
        Publish(layer.Label, vertices, triangles, colours);
    }

    private void Publish(string name, List<Vector3> vertices, List<int> triangles, List<Color32> colours)
    {
        if (vertices.Count == 0) return;
        var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
        meshes.Add(mesh);
        mesh.SetVertices(vertices);
        mesh.SetColors(colours);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        var child = new GameObject(name) { layer = root.layer };
        child.transform.SetParent(root.transform, false);
        child.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = child.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    public void Dispose()
    {
        Release(root);
        foreach (var mesh in meshes) Release(mesh);
        Release(material);
    }

    private static void Release(Object value)
    {
        if (Application.isPlaying) Object.Destroy(value);
        else Object.DestroyImmediate(value);
    }
}
