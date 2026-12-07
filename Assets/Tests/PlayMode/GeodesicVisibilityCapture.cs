using System;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using static GeodesicVisibilityGeometry;

internal sealed class GeodesicVisibilityCapture
{
    internal const int SampleStride = 127;
    internal const string ArtifactName = "visibility-shadow.json";

    [Serializable]
    internal struct Counts
    {
        public long organisms, records, frustum, occluded, overlap, invisible, uncertain, potentiallyVisible;
        public long invisibleRecords, frustumRecords, occludedRecords, dividing, invisibleDividing;

        public void Add(in Counts b)
        {
            organisms += b.organisms;
            records += b.records;
            frustum += b.frustum;
            occluded += b.occluded;
            overlap += b.overlap;
            invisible += b.invisible;
            uncertain += b.uncertain;
            potentiallyVisible += b.potentiallyVisible;
            invisibleRecords += b.invisibleRecords;
            frustumRecords += b.frustumRecords;
            occludedRecords += b.occludedRecords;
            dividing += b.dividing;
            invisibleDividing += b.invisibleDividing;
        }

        public void Observe(int recordCount, bool outside, bool hidden, bool either, bool unsupported, bool divides)
        {
            organisms++;
            records += recordCount;
            if (outside) { frustum++; frustumRecords += recordCount; }
            if (hidden) { occluded++; occludedRecords += recordCount; }
            if (outside && hidden) overlap++;
            if (either) { invisible++; invisibleRecords += recordCount; }
            else if (unsupported) uncertain++;
            else potentiallyVisible++;
            if (divides) dividing++;
            if (divides && either) invisibleDividing++;
        }
    }

    [Serializable]
    internal struct Sample
    {
        public int frame, batches, projectedFrustumBatches, projectedOcclusionBatches, projectedCombinedBatches;
        public double age, milliseconds;
        public Counts passive, amoeboid, flagellar, anchored, other;

        public Counts Total
        {
            get
            {
                var total = passive;
                total.Add(amoeboid); total.Add(flagellar); total.Add(anchored); total.Add(other);
                return total;
            }
        }
    }

    [Serializable]
    internal sealed class Evidence
    {
        public string context, cameraScope, terrainEligibility;
        public int sampleFrames, sampleStride;
        public double terrainAuditMilliseconds, meanScanMilliseconds, maxScanMilliseconds;
        public double innerLocalRadius, outerLocalRadius, innerWorldRadius, outerWorldRadius;
        public Matrix4x4 projection, view, terrainLocalToWorld;
        public Sample totals;
        public Counts all;
        public Sample[] samples;
    }

    private readonly ReplicatorManager manager;
    private readonly PlanetGenerator planet;
    private readonly Camera camera;
    private readonly MeshFilter terrainFilter;
    private readonly MeshRenderer terrainRenderer;
    private readonly Mesh terrain;
    private readonly Material terrainMaterial;
    private readonly Shader terrainShader;
    private readonly Mesh organismMesh;
    private readonly Material organismMaterial;
    private readonly Sphere planetInner, planetOuter;
    private readonly Frustum frustum;
    private readonly Occlusion occlusion;
    private readonly Point meshReach;
    private readonly Evidence evidence;
    private readonly Sample[] samples = new Sample[1024];
    private int sampleCount, frame = -1, slot, records, recordsRemaining;
    private bool outside, hidden, either, unsupported;
    private bool invalid;
    private long ticks;

    public GeodesicVisibilityCapture(ReplicatorManager manager, PlanetGenerator planet, Camera camera)
    {
        this.manager = manager;
        this.planet = planet;
        this.camera = camera;
        organismMesh = manager.replicatorMesh;
        organismMaterial = manager.replicatorMaterial;
        meshReach = MeshReach(organismMesh.bounds);
        evidence = new Evidence
        {
            context = SimulationPerformanceAnalyzer.BenchmarkExecutionContext,
            cameraScope = "Fixed benchmark game camera only. Draws still go to all cameras.",
            sampleStride = SampleStride, projection = camera.projectionMatrix, view = camera.worldToCameraMatrix,
            terrainLocalToWorld = planet.transform.localToWorldMatrix
        };
        frustum = new Frustum(evidence.projection, evidence.view);
        long start = Stopwatch.GetTimestamp();
        terrainRenderer = planet.GetComponent<MeshRenderer>();
        terrainFilter = planet.GetComponent<MeshFilter>();
        terrain = terrainFilter != null ? terrainFilter.sharedMesh : null;
        terrainMaterial = terrainRenderer != null ? terrainRenderer.sharedMaterial : null;
        terrainShader = Shader.Find("SimulaVit/GeodesicVertexColorURP");
        evidence.terrainEligibility = "Unsupported terrain renderer, material or mesh.";
        if (TerrainStateMatches() && terrain.isReadable && terrain.subMeshCount == 1 && terrain.GetTopology(0) == MeshTopology.Triangles)
        {
            var template = IcosphereRenderGeometryCache.GetOrBuild(planet.geodesicRenderSubdivisionLevel);
            if (TryTerrainRadii(terrain.vertices, terrain.GetIndices(0), template.Triangles,
                out evidence.innerLocalRadius, out evidence.outerLocalRadius) &&
                TryWorldTerrain(planet.transform, evidence.innerLocalRadius, evidence.outerLocalRadius, out planetInner, out planetOuter))
            {
                evidence.innerWorldRadius = planetInner.Radius;
                evidence.outerWorldRadius = planetOuter.Radius;
                // Benchmark uses the scene's ordinary mono camera and standard depth passes.
                double eyeDistance = (new Point(camera.transform.position) - planetInner.Center).LengthSquared;
                bool exterior = !camera.orthographic && !camera.stereoEnabled &&
                    eyeDistance > Math.Pow(planet.GeodesicSeaLevelRadius * planetOuter.Radius / evidence.outerLocalRadius, 2);
                occlusion = new Occlusion(frustum, new Point(camera.transform.position), planetInner, planetOuter, exterior);
                evidence.terrainEligibility = occlusion.Valid ? "Closed opaque terrain, exterior perspective camera." :
                    "Terrain geometry passed, camera or depth range unsupported.";
            }
            else evidence.terrainEligibility = "Terrain topology, triangle planes or transform failed the audit.";
        }
        evidence.terrainAuditMilliseconds = Milliseconds(Stopwatch.GetTimestamp() - start);
    }

    private bool TerrainStateMatches() => terrainRenderer != null && terrainRenderer.enabled &&
        terrainRenderer.gameObject.activeInHierarchy && !terrainRenderer.forceRenderingOff &&
        terrain != null && terrain == terrainFilter.sharedMesh && terrainMaterial != null && terrainRenderer.sharedMaterial == terrainMaterial &&
        terrainShader != null && terrainMaterial.shader == terrainShader && terrainMaterial.renderQueue == 2000 &&
        (camera.cullingMask & (1 << terrainRenderer.gameObject.layer)) != 0 &&
        planet.transform.localToWorldMatrix.Equals(evidence.terrainLocalToWorld);

    public void Observe(ReplicatorPopulationState state, ReadOnlySpan<Matrix4x4> matrices)
    {
        int current = Time.frameCount;
        if (current % SampleStride != 0) return;
        long start = Stopwatch.GetTimestamp();
        if (current != frame)
        {
            if (sampleCount == samples.Length || !frustum.Valid || !camera.projectionMatrix.Equals(evidence.projection) ||
                !camera.worldToCameraMatrix.Equals(evidence.view) || Camera.allCamerasCount != 1 ||
                manager.replicatorMesh != organismMesh || manager.replicatorMaterial != organismMaterial ||
                (occlusion.Valid && !TerrainStateMatches()))
            {
                invalid = true;
                return;
            }
            frame = current;
            slot = recordsRemaining = 0;
            samples[sampleCount] = new Sample { frame = frame, age = manager.SimulationTimeSeconds };
            sampleCount++;
        }
        ref var sample = ref samples[sampleCount - 1];
        sample.batches++;
        foreach (ref readonly var matrix in matrices)
        {
            if (slot >= state.Count)
            {
                invalid = true;
                return;
            }
            LocomotionType type = state.Locomotion[slot];
            if (recordsRemaining == 0)
            {
                records = recordsRemaining = type == LocomotionType.Anchored ? 2 : 1;
                outside = hidden = either = true;
                unsupported = false;
            }
            Sphere bound = InstanceBound(matrix, meshReach);
            bool frustumReject = frustum.Rejects(bound);
            bool terrainReject = occlusion.Hides(bound);
            outside &= frustumReject;
            hidden &= terrainReject;
            either &= frustumReject || terrainReject;
            unsupported |= !bound.Valid || !occlusion.Valid;
            if (--recordsRemaining == 0)
            {
                bool dividing = type != LocomotionType.Anchored && state.VisualGrowth[slot].IsDividing;
                ref Counts counts = ref Group(ref sample, type);
                counts.Observe(records, outside, hidden, either, unsupported, dividing);
                slot++;
            }
        }
        ticks += Stopwatch.GetTimestamp() - start;
        if (slot != state.Count) return;
        Counts total = sample.Total;
        sample.projectedFrustumBatches = Batches(total.records - total.frustumRecords);
        sample.projectedOcclusionBatches = Batches(total.records - total.occludedRecords);
        sample.projectedCombinedBatches = Batches(total.records - total.invisibleRecords);
        sample.milliseconds = Milliseconds(ticks);
        ticks = 0;
    }

    private static ref Counts Group(ref Sample sample, LocomotionType type)
    {
        switch (type)
        {
            case LocomotionType.PassiveDrift: return ref sample.passive;
            case LocomotionType.Amoeboid: return ref sample.amoeboid;
            case LocomotionType.Flagellum: return ref sample.flagellar;
            case LocomotionType.Anchored: return ref sample.anchored;
            default: return ref sample.other;
        }
    }

    public void Write(string directory, double firstAge, double lastAge)
    {
        if (invalid) throw new InvalidDataException("A benchmark shadow frame changed view, assets or submission layout.");
        var retained = Array.FindAll(samples, sample => sample.frame > 0 && sample.age >= firstAge && sample.age < lastAge);
        if (retained.Length < 3) throw new InvalidDataException("Too few complete visibility samples in the qualified windows.");
        foreach (var sample in retained)
        {
            Counts total = sample.Total;
            if (total.records != total.organisms + sample.anchored.organisms ||
                total.organisms != total.invisible + total.uncertain + total.potentiallyVisible ||
                sample.batches != Batches(total.records) || !(sample.milliseconds > 0))
                throw new InvalidDataException("A visibility sample did not cover the complete packed submission.");
            evidence.totals.passive.Add(sample.passive);
            evidence.totals.amoeboid.Add(sample.amoeboid);
            evidence.totals.flagellar.Add(sample.flagellar);
            evidence.totals.anchored.Add(sample.anchored);
            evidence.totals.other.Add(sample.other);
            evidence.totals.batches += sample.batches;
            evidence.totals.projectedFrustumBatches += sample.projectedFrustumBatches;
            evidence.totals.projectedOcclusionBatches += sample.projectedOcclusionBatches;
            evidence.totals.projectedCombinedBatches += sample.projectedCombinedBatches;
            evidence.totals.milliseconds += sample.milliseconds;
            evidence.maxScanMilliseconds = Math.Max(evidence.maxScanMilliseconds, sample.milliseconds);
        }
        evidence.sampleFrames = retained.Length;
        evidence.meanScanMilliseconds = evidence.totals.milliseconds / retained.Length;
        evidence.all = evidence.totals.Total;
        evidence.samples = retained;
        File.WriteAllText(Path.Combine(directory, ArtifactName), JsonUtility.ToJson(evidence, true));
    }

    private static int Batches(long records) => (int)((records + ReplicatorRenderSystem.BatchCapacity - 1) / ReplicatorRenderSystem.BatchCapacity);
    private static double Milliseconds(long elapsed) => elapsed * (1000.0 / Stopwatch.Frequency);
}
