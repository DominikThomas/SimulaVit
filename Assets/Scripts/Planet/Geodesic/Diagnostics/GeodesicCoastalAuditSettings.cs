using System;
using UnityEngine;

[Flags]
public enum GeodesicCoastalOverlay
{
    None = 0,
    Isolated = 1 << 0,
    Classification = 1 << 1,
    Unresolved = 1 << 2,
    MissingContact = 1 << 3,
    Infill = 1 << 4,
    Carving = 1 << 5,
    Corridors = 1 << 6,
    CoastalFill = 1 << 7,
    CoastalCut = 1 << 8,
    All = Isolated | Classification | Unresolved | MissingContact | Infill | Carving | Corridors | CoastalFill | CoastalCut
}

[Serializable]
public struct GeodesicCoastalAuditSettings
{
    public bool enabled;
    public GeodesicCoastalOverlay overlays;
    public float maximumDiameterPercent;
    public int maximumPrimaryOceanEdges;

    internal GeodesicCoastalAuditSettings Normalized()
    {
        var result = this;
        result.overlays &= GeodesicCoastalOverlay.All;
        result.maximumDiameterPercent = float.IsFinite(maximumDiameterPercent)
            ? Mathf.Clamp(maximumDiameterPercent, 0f, 200f) : 0f;
        result.maximumPrimaryOceanEdges = Math.Max(0, maximumPrimaryOceanEdges);
        return result;
    }
}
