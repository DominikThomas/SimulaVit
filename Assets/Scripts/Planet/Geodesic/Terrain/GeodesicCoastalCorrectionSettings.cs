using System;
using System.IO;
using UnityEngine;

public enum GeodesicCoastalCorrectionMode { Off, FillOnly, FillAndLimitedBreach }

[Serializable]
public struct GeodesicCoastalCorrectionSettings
{
    public const int MaximumRouteEdges = 16;
    public GeodesicCoastalCorrectionMode mode;
    public float diameter, distance, depth, barrier, lift, cut, area, grade;
    public int oceanEdges, blendEdges, routeEdges;

    public static GeodesicCoastalCorrectionSettings Defaults => new()
    {
        diameter = .02f, oceanEdges = 4, depth = .001f, barrier = .001f, lift = .002f, cut = .0005f,
        blendEdges = 2, routeEdges = 8, area = .002f, grade = .08f
    };

    internal bool Enabled => mode == GeodesicCoastalCorrectionMode.FillOnly || mode == GeodesicCoastalCorrectionMode.FillAndLimitedBreach;

    internal GeodesicCoastalCorrectionSettings Normalized()
    {
        var fallback = Defaults;
        return new GeodesicCoastalCorrectionSettings
        {
            mode = Enabled ? mode : GeodesicCoastalCorrectionMode.Off,
            diameter = Bound(diameter, fallback.diameter, .05f), distance = Bound(distance, 0f, .25f),
            depth = Bound(depth, fallback.depth, .005f), barrier = Bound(barrier, fallback.barrier, .005f),
            lift = Bound(lift, fallback.lift, .01f), cut = Bound(cut, fallback.cut, .002f),
            area = Bound(area, fallback.area, .01f), grade = Bound(grade, fallback.grade, .25f),
            oceanEdges = Mathf.Clamp(oceanEdges, 1, 8), blendEdges = Mathf.Clamp(blendEdges, 1, 3),
            routeEdges = Mathf.Clamp(routeEdges, 1, MaximumRouteEdges)
        };
    }

    internal void WriteKey(BinaryWriter writer)
    {
        // Off uses the existing key layout and keeps previously saved authority usable.
        if (!Enabled) return;
        writer.Write("coastal-depression-correction-v1");
        writer.Write((int)mode);
        writer.Write(diameter); writer.Write(distance); writer.Write(depth); writer.Write(barrier);
        writer.Write(lift); writer.Write(cut); writer.Write(area); writer.Write(grade);
        writer.Write(oceanEdges); writer.Write(blendEdges); writer.Write(routeEdges);
    }

    private static float Bound(float value, float fallback, float maximum) =>
        float.IsFinite(value) ? Mathf.Clamp(value, 0f, maximum) : fallback;
}
