using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class GeodesicRiverSystem
{
    internal GeodesicRiverOutletAudit OutletAudit { get; private set; }
    private GeodesicHydrologyTopology shorelineTopology;

    private void BeginOutletAudit()
    {
        if (!planet.enableGeodesicRivers) return;
        var delivery = DrainageDelivery;
        if (delivery == null && planet.RiverShoreline != null)
            delivery = GeodesicDrainageDelivery.Analyze(TinDrainage, routingLakeBasins ?? TinLakeBasins,
                TinLakeRouting?.Lakes, TinLakeRouting?.RiverReaches,
                oceanComponentAt: deliveryOceanComponentByVertex != null ? DeliveryOceanComponent : (Func<TinPoint, int>)null,
                primaryOceanComponent: planet.OceanConnectivity?.PrimaryRetainedComponent ?? -1);
        if (delivery != null) OutletAudit = new GeodesicRiverOutletAudit(delivery, UseOriginalAuditPresentation ? null : TinLakeRouting?.Lakes);
    }

    // Supplemental corridor selection still uses the original fit. At final
    // emission, this same candidate also preserves the gameplay-facing mouth.
    private Vector3[] OriginalOceanFit(TinPoint coast, int component, Vector3[] path, GeodesicRiverTerrain surface, out int keep)
    {
        keep = 0;
        var shoreline = planet.RiverShoreline;
        if (shoreline == null || !planet.enableOcean) return null;
        shorelineTopology ??= corridorTopology ?? carvingTopology ??
            GeodesicHydrologyTopology.Build(IcosphereRenderGeometryCache.GetOrBuild(TinDrainage.SubdivisionLevel));
        return shoreline.TryContact(TinDrainage, shorelineTopology, coast, component, path, surface,
            out keep, out var extension, planet.GeodesicCurrentRenderMapping) && keep > 0
            ? BuildFittedPath(path, keep, extension, surface) : null;
    }

    private Vector3 FitRenderedOceanOutlet(string route, TinPoint coast, ref Vector3[] path, ref double[] discharge)
    {
        var shoreline = planet.RiverShoreline;
        var original = path;
        if (shoreline == null || !planet.enableOcean) return original[original.Length - 1];
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
#if UNITY_EDITOR
        long allocated = planet.CaptureCoastalAuditResult != null ? GC.GetAllocatedBytesForCurrentThread() : -1;
#endif
        int component = deliveryOceanComponentByVertex != null ? DeliveryOceanComponent(coast) : -1;
        var surface = corridorTerrain ?? terrain;
        var legacy = OriginalOceanFit(coast, component, original, surface, out int keep);
        int legacyKeep = keep;
        var metadata = legacy ?? original;
        Vector3[] fitted = null;
        bool gradeRejected = false;
        if (UseOriginalAuditPresentation) fitted = legacy;
        else if (legacy != null) TryFit(legacy);
        if (!UseOriginalAuditPresentation && fitted == null && component >= 0)
            shoreline.TryContact(TinDrainage, shorelineTopology, coast, component, original, surface,
                out keep, out _, planet.GeodesicCurrentRenderMapping,
                (prefix, extension) => TryFit(BuildFittedPath(original, prefix, extension, surface)));

        if (fitted == null && legacy != null)
        {
            // An unrepairable inherited mouth remains visible. Report the grade
            // conflict independently of its geometric contact status.
            fitted = legacy;
            keep = legacyKeep;
            if (gradeRejected) OutletAudit?.RejectCoastGrade(route);
        }
        if (fitted != null)
        {
            path = fitted;
            if (discharge != null)
            {
                double last = discharge[keep - 1];
                Array.Resize(ref discharge, fitted.Length);
                for (int i = keep; i < fitted.Length; i++) discharge[i] = last;
            }
            OutletAudit?.FitCoast(route, path[path.Length - 1]);
        }
        else if (gradeRejected) OutletAudit?.RejectCoastGrade(route);
        presentationTimes.OutletFitTicks += System.Diagnostics.Stopwatch.GetTimestamp() - started;
#if UNITY_EDITOR
        if (allocated >= 0) presentationTimes.OutletFitBytes += GC.GetAllocatedBytesForCurrentThread() - allocated;
#endif
        return metadata[metadata.Length - 1];

        bool TryFit(Vector3[] candidate)
        {
            if (candidate == null) return false;
            var verdict = ValidateRenderedOceanFit(original, candidate, surface, terrain, shoreline, component,
                Mathf.Max(.000001f, surfaceOffset), TinDrainage.VisibleBumpTolerance, planet.BasePlanetRadius);
            if (verdict == OceanFit.Grade) gradeRejected = true;
            if (verdict != OceanFit.Valid) return false;
            fitted = candidate;
            return true;
        }
    }

    internal enum OceanFit { Unsupported, Grade, Valid }

    internal static OceanFit ValidateRenderedOceanFit(Vector3[] original, Vector3[] fitted, GeodesicRiverTerrain surface,
        GeodesicRiverTerrain originalSurface, GeodesicRiverShoreline shoreline, int component, float offset, double gradeTolerance, float radius)
    {
        if (fitted.Length < 2) return OceanFit.Unsupported;
        Vector3[] projected = Array.ConvertAll(fitted, d => d * (surface.Radius(d) + offset));
        Vector3 end = projected[projected.Length - 1].normalized;
        if (!shoreline.TryWaterRadius(end, component, out float water) || water <= surface.Radius(end) ||
            !shoreline.HasExposedApproach(projected.Length, i => projected[i], surface.Radius, component, radius * .000002f))
            return OceanFit.Unsupported;
        Vector3[] directions = Array.ConvertAll(projected, p => p.normalized);
        if (!GradeValid(surface) || !ReferenceEquals(surface, originalSurface) && !GradeValid(originalSurface)) return OceanFit.Grade;
        return OceanFit.Valid;

        bool GradeValid(GeodesicRiverTerrain terrain)
        {
            double rise = terrain.MaximumVisibleUphillExcursion(directions);
            return double.IsFinite(rise) && (rise <= gradeTolerance || rise <= terrain.MaximumVisibleUphillExcursion(original));
        }
    }

    private static Vector3[] BuildFittedPath(Vector3[] path, int keep, Vector3[] extension, GeodesicRiverTerrain surface)
    {
        // Sample each crossed terrain facet before projecting the ribbon.
        var samples = new List<Vector3>();
        var tail = new Vector3[extension.Length + 1];
        tail[0] = path[keep - 1];
        extension.CopyTo(tail, 1);
        surface.SampleCompletedVisiblePath(tail, samples, new List<double>());
        var fitted = new List<Vector3>(keep + samples.Count);
        for (int i = 0; i < keep; i++) fitted.Add(path[i]);
        foreach (Vector3 sample in samples)
            if ((fitted[fitted.Count - 1] - sample).sqrMagnitude > 1e-14f) fitted.Add(sample);
        Vector3 contact = extension[extension.Length - 1];
        if ((fitted[fitted.Count - 1] - contact).sqrMagnitude > 1e-14f) fitted.Add(contact);
        return fitted.Count >= 2 ? fitted.ToArray() : null;
    }

    // Match the exact ray of the receiving river strip that was already emitted.
    // Use the presentation mesh buffer directly so logging cannot alter the cap.
    internal static bool TryJunctionEndLevel(IReadOnlyList<Vector3> vertices, int first, int count, bool lines,
        Vector3 direction, float ground, double priorHeight, float offset, float contactTolerance, double gradeTolerance, out float level)
    {
        level = 0f;
        direction.Normalize();
        int stride = lines ? 1 : 3, centre = lines ? 0 : 1;
        float best = contactTolerance * contactTolerance;
        bool found = false;
        for (int i = 1; i < count; i++)
        {
            Vector3 a = vertices[first + (i - 1) * stride + centre];
            Vector3 b = vertices[first + i * stride + centre];
            Vector3 lateralA = a - direction * Vector3.Dot(a, direction);
            Vector3 lateralB = b - direction * Vector3.Dot(b, direction);
            Vector3 edge = lateralB - lateralA;
            float t = edge.sqrMagnitude > 0f ? Mathf.Clamp01(-Vector3.Dot(lateralA, edge) / edge.sqrMagnitude) : 0f;
            float distance = Vector3.Lerp(lateralA, lateralB, t).sqrMagnitude;
            if (distance >= best) continue;
            float candidate = Vector3.Dot(Vector3.Lerp(a, b, t), direction) - offset;
            if (!SupportsJunctionLevel(candidate, ground, priorHeight, contactTolerance, gradeTolerance)) continue;
            level = candidate;
            best = distance;
            found = true;
        }
        return found;
    }

    internal static bool SupportsJunctionLevel(float level, float ground, double priorHeight, float contactTolerance, double gradeTolerance) =>
        float.IsFinite(level) && level >= ground - contactTolerance && level <= ground + gradeTolerance && level <= priorHeight + gradeTolerance;

    private void CompleteOutletAudit()
    {
        if (OutletAudit == null) return;
        OutletAudit.Complete(TinDrainage, planet.RiverShoreline, RenderRadius, TinLakeGeometry,
            planet.BasePlanetRadius, Mathf.Max(.000001f, surfaceOffset));
        if (logDrainageDelivery) Debug.Log(OutletAudit.Summary, this);
#if UNITY_EDITOR
        if (planet.CaptureCoastalAuditResult != null)
            Debug.Log($"[GeodesicShorelineFit] managedThreadAllocatedBytes={presentationTimes.OutletFitBytes}", this);
#endif
    }

    private bool UseOriginalAuditPresentation
    {
        get
        {
#if UNITY_EDITOR
            return planet.AuditOriginalRiverPresentation;
#else
            return false;
#endif
        }
    }

#if UNITY_EDITOR
    internal int AuditSedimentLakeCount => lakeSediment?.LakeCount ?? 0;
    internal float OutletOriginalRadius(Vector3 direction) => terrain.Radius(direction);
    internal float OutletRenderRadius(Vector3 direction) => RenderRadius(direction);
    internal bool OutletIsSedimentLake(int basin) => lakeSediment?.Lakes.ContainsKey(basin) == true;
#endif
}
