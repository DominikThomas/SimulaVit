using System.Collections.Generic;
using UnityEngine;

public enum VisualPreparationExecutionMode
{
    ReferenceManaged = 0,
    OptimizedManaged = 1
}

public class ReplicatorRenderSystem
{
    internal const VisualPreparationExecutionMode DefaultPreparationMode = VisualPreparationExecutionMode.OptimizedManaged;
    internal const int BatchCapacity = 1023;
    internal const int MatrixBytes = 16 * sizeof(float);
    internal const int ColorBytes = 4 * sizeof(float);
    internal const int ColorPropertiesPerBatch = 3;
    private static readonly Unity.Profiling.ProfilerMarker RenderMarker = new Unity.Profiling.ProfilerMarker("ReplicatorRenderSystem.RenderAgents");
    private static readonly Unity.Profiling.ProfilerMarker CaptureMotionMarker = new Unity.Profiling.ProfilerMarker("ReplicatorRenderSystem.CaptureMotionSnapshot");
    internal const string FlushMarkerName = "ReplicatorRenderSystem.FlushBatch";
    internal const string PropertyMarkerName = "ReplicatorRenderSystem.SetColorArrays";
    internal const string DrawMarkerName = "ReplicatorRenderSystem.DrawMeshInstanced";
    private static readonly Unity.Profiling.ProfilerMarker FlushMarker = new Unity.Profiling.ProfilerMarker(FlushMarkerName);
    private static readonly Unity.Profiling.ProfilerMarker PropertyMarker = new Unity.Profiling.ProfilerMarker(PropertyMarkerName);
    private static readonly Unity.Profiling.ProfilerMarker DrawMarker = new Unity.Profiling.ProfilerMarker(DrawMarkerName);
    private readonly Matrix4x4[] matrixBatch = new Matrix4x4[BatchCapacity];
    private readonly Vector4[] colorBatch = new Vector4[BatchCapacity];
    private MaterialPropertyBlock propertyBlock;
    private RenderWork renderWork;
    private int motionSnapshotVersion;
    private Vector2 passiveTravelLimit, amoeboidTravelLimit, flagellarTravelLimit;

    internal struct MotionSnapshot
    {
        public Vector3 LocalPosition;
        public float Radius;
        public int Version;
        public LocomotionType Locomotion;
        public Vector3 LocalDelta;
        public float RadialDelta, AngularChordSquared;
        public bool Prepared, CanInterpolate;
    }

    internal void CaptureMotionSnapshot(List<Replicator> agents, ReplicatorPopulationState state,
        Matrix4x4 worldToLocal, Vector2 passiveLimit, Vector2 amoeboidLimit, Vector2 flagellarLimit)
    {
        using var capture = CaptureMotionMarker.Auto();
        motionSnapshotVersion++;
        passiveTravelLimit = passiveLimit;
        amoeboidTravelLimit = amoeboidLimit;
        flagellarTravelLimit = flagellarLimit;
        var positions = state.Position;
        var locomotions = state.Locomotion;
        for (int i = 0; i < agents.Count; i++)
        {
            LocomotionType locomotion = locomotions[i];
            if (locomotion == LocomotionType.Anchored) continue;
            Vector3 local = worldToLocal.MultiplyPoint3x4(positions[i]);
            // The companion follows the organism through packed swap-back removal.
            agents[i].PreviousMotionPose = new MotionSnapshot
            {
                LocalPosition = local, Radius = local.magnitude, Version = motionSnapshotVersion, Locomotion = locomotion
            };
        }
    }

    private static void PrepareMotionInterval(ref MotionSnapshot previous, Vector3 current, Vector2 travelLimit)
    {
        float radius = current.magnitude;
        previous.LocalDelta = current - previous.LocalPosition;
        previous.RadialDelta = radius - previous.Radius;
        float distanceSquared = previous.LocalDelta.sqrMagnitude;
        previous.AngularChordSquared = Mathf.Max(0f, distanceSquared - previous.RadialDelta * previous.RadialDelta);
        // Repairs, teleports and invalid endpoints must never draw a sweep. Compare
        // with the squared unit chord and radial travel limits, allowing for roundoff.
        previous.CanInterpolate = radius > 0f && float.IsFinite(radius)
            && previous.Radius > 0f && float.IsFinite(previous.Radius)
            && distanceSquared > 0f
            && Mathf.Abs(previous.RadialDelta) <= travelLimit.y + radius * .00001f
            && previous.AngularChordSquared <= travelLimit.x * radius * previous.Radius;
        previous.Prepared = true;
    }

    internal bool ProfileBatches { get; set; }
    internal bool TrackPreparation { get; set; }
    internal delegate void ObserveVisibilityBatch(System.ReadOnlySpan<Matrix4x4> matrices);
    internal ObserveVisibilityBatch VisibilityBatchObserver { get; set; }
    private VisualPreparationExecutionMode preparationMode = DefaultPreparationMode;
    internal VisualPreparationExecutionMode PreparationMode
    {
        get => preparationMode;
        set => preparationMode = value == VisualPreparationExecutionMode.OptimizedManaged
            ? VisualPreparationExecutionMode.OptimizedManaged : VisualPreparationExecutionMode.ReferenceManaged;
    }

#if UNITY_EDITOR
    internal System.Action<int, Matrix4x4[], MaterialPropertyBlock> TestSubmission { get; set; }
    internal System.Action<Replicator, Vector3, Vector3> TestPassiveObservation { get; set; }
#endif

    internal struct RenderWork
    {
        public long Organisms, Records, Batches, GrowthUpdates, Dividing, Corrections, PropertyBlocksCreated;
        public long OptimizedPassives, PassiveFallbacks;
        public long ColorArrayCalls => Batches * ColorPropertiesPerBatch;
        public long ColorArrayBytes => ColorArrayCalls * BatchCapacity * ColorBytes;
        public long ActiveMatrixBytes => Records * MatrixBytes;

        public void Add(RenderWork frame)
        {
            Organisms += frame.Organisms;
            Records += frame.Records;
            Batches += frame.Batches;
            GrowthUpdates += frame.GrowthUpdates;
            Dividing += frame.Dividing;
            Corrections += frame.Corrections;
            PropertyBlocksCreated += frame.PropertyBlocksCreated;
            OptimizedPassives += frame.OptimizedPassives;
            PassiveFallbacks += frame.PassiveFallbacks;
        }
    }

    internal RenderWork TakeRenderWork()
    {
        RenderWork work = renderWork;
        renderWork = default;
        return work;
    }

    private static readonly int BaseColorID = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorID = Shader.PropertyToID("_Color");
    private static readonly int EmissionID = Shader.PropertyToID("_EmissionColor");

    private readonly List<Vector3> smoothedForwardByIndex = new List<Vector3>(1024);

    // Visual-only smoothing.
    // Higher = snappier. Lower = smoother.
    private const float FlagellumVisualTurnSharpness = 28f;

    public float MinimumVisualDiameter { get; private set; }
    public float AverageVisualDiameter { get; private set; }
    public float MaximumVisualDiameter { get; private set; }
    public int CurrentlyDividing { get; private set; }
    public long InvalidVisualStateCorrections { get; private set; }

    public void ResetVisualDiagnostics()
    {
        MinimumVisualDiameter = AverageVisualDiameter = MaximumVisualDiameter = 0f;
        CurrentlyDividing = 0;
        InvalidVisualStateCorrections = 0;
        renderWork = default;
        smoothedForwardByIndex.Clear();
    }

    public void RenderAgents(List<Replicator> agents, ReplicatorPopulationState populationState, Mesh replicatorMesh,
        Material replicatorMaterial, ReplicatorMovementDiagnostics diagnostics = null,
        bool geodesicVisualGrowth = false, ReplicatorVisualGrowthSettings? growthSettings = null,
        float divisionBiomassMultiple = 2f, Transform planet = null, float motionFraction = 1f)
    {
        using var performanceScope = RenderMarker.Auto();
        if (agents == null || replicatorMesh == null || replicatorMaterial == null)
        {
            return;
        }

        int batchCount = 0;
        int totalAgents = agents.Count;
        ReplicatorVisualGrowthSettings settings = (growthSettings ?? ReplicatorVisualGrowthSettings.Default).Sanitized();
        Matrix4x4 worldToLocal = planet != null ? planet.worldToLocalMatrix : Matrix4x4.identity;
        Matrix4x4 localToWorld = planet != null ? planet.localToWorldMatrix : Matrix4x4.identity;
        int visualCount = 0;
        double diameterSum = 0d;
        float diameterMin = float.PositiveInfinity, diameterMax = 0f;
        long correctionsBefore = InvalidVisualStateCorrections;
        CurrentlyDividing = 0;
        bool collectWork = TrackPreparation || ProfileBatches;
        bool interpolateMotion = motionFraction < 1f && motionSnapshotVersion != 0;
        int optimizedPassives = 0, passiveFallbacks = 0;

        if (populationState != null && populationState.Count == totalAgents)
        {
            var positions = populationState.Position;
            var locomotions = populationState.Locomotion;
            bool optimize = geodesicVisualGrowth && PreparationMode == VisualPreparationExecutionMode.OptimizedManaged;
            float thresholdMultiple = optimize ? Mathf.Max(1f, divisionBiomassMultiple) : 0f;
            float maximum = settings.maximumDiameterMultiplier;
            float maximumVolume = optimize ? maximum * maximum * maximum : 0f;
            for (int i = 0; i < totalAgents; i++)
            {
                LocomotionType locomotion = locomotions[i];
                Replicator agent = agents[i];
                Vector3 authoritativePosition = positions[i];
                Vector3 position = authoritativePosition;
                Vector3 presentedNormal = Vector3.zero;
                if (interpolateMotion && locomotion != LocomotionType.Anchored)
                {
                    ref MotionSnapshot previous = ref agent.PreviousMotionPose;
                    if (previous.Version == motionSnapshotVersion && previous.Locomotion == locomotion)
                    {
                        if (!previous.Prepared)
                        {
                            Vector2 limit = locomotion == LocomotionType.PassiveDrift ? passiveTravelLimit
                                : locomotion == LocomotionType.Amoeboid ? amoeboidTravelLimit : flagellarTravelLimit;
                            PrepareMotionInterval(ref previous, worldToLocal.MultiplyPoint3x4(position), limit);
                        }
                        if (previous.CanInterpolate)
                        {
                            float radius = previous.Radius + previous.RadialDelta * motionFraction;
                            // Squared length of the local chord at this fraction. Restoring
                            // the linear radius keeps horizontal motion on the spherical layer.
                            float lengthSquared = radius * radius - previous.AngularChordSquared * motionFraction * (1f - motionFraction);
                            if (lengthSquared > 0f)
                            {
                                Vector3 local = (previous.LocalPosition + previous.LocalDelta * motionFraction)
                                    * (radius / Mathf.Sqrt(lengthSquared));
                                position = localToWorld.MultiplyPoint3x4(local);
                                if (locomotion != LocomotionType.PassiveDrift)
                                    presentedNormal = localToWorld.MultiplyVector(local);
                            }
                        }
                    }
                }
                Vector3 presentationOffset = interpolateMotion && diagnostics != null
                    ? position - authoritativePosition : Vector3.zero;
                if (optimize && locomotion == LocomotionType.PassiveDrift)
                {
                    float passiveSize = populationState.Size[i];
                    ref ReplicatorVisualState passiveVisual = ref populationState.VisualGrowth[i];
                    if (float.IsFinite(passiveSize) && passiveSize > 0f &&
                        ReplicatorVisualGrowth.TryUpdateOrdinaryPassive(ref passiveVisual, populationState.OrganicCStore[i],
                            thresholdMultiple * populationState.BiomassTarget[i], settings, maximumVolume))
                    {
                        float passiveDiameter = passiveVisual.diameterMultiplier;
                        visualCount++;
                        diameterSum += passiveDiameter;
                        diameterMin = Mathf.Min(diameterMin, passiveDiameter);
                        diameterMax = Mathf.Max(diameterMax, passiveDiameter);
                        float baseScale = 0.05f * Mathf.Max(0.1f, passiveSize) * passiveDiameter;
                        AppendPassiveVisual(agent, position, populationState.Rotation[i],
                            baseScale, populationState.Color[i], presentationOffset, ref batchCount, replicatorMesh, replicatorMaterial, diagnostics);
                        optimizedPassives++;
                        continue;
                    }
                    passiveFallbacks++;
                }

                Quaternion rotation = populationState.Rotation[i];
                Vector3 currentDirection = interpolateMotion && presentedNormal.sqrMagnitude > 0f
                    ? presentedNormal : populationState.CurrentDirection[i];
                Vector3 moveDirection = populationState.MoveDirection[i];
                float size = populationState.Size[i];
                Color color = populationState.Color[i];
                float movementSeed = populationState.MovementSeed[i];
                float diameter = 1f;
                if (geodesicVisualGrowth && locomotion != LocomotionType.Anchored)
                {
                    if (!float.IsFinite(size) || size <= 0f)
                    {
                        size = populationState.Size[i] = 1f;
                        InvalidVisualStateCorrections++;
                    }
                    ref ReplicatorVisualState visual = ref populationState.VisualGrowth[i];
                    float threshold = Mathf.Max(1f, divisionBiomassMultiple) * populationState.BiomassTarget[i];
                    if (ReplicatorVisualGrowth.Update(ref visual, populationState.OrganicCStore[i], threshold, settings))
                        InvalidVisualStateCorrections++;
                    diameter = visual.diameterMultiplier;
                    if (visual.IsDividing)
                    {
                        Vector3 local = worldToLocal.MultiplyPoint3x4(position);
                        Vector3 displayed = localToWorld.MultiplyPoint3x4(ReplicatorVisualGrowth.ResolveLocalPosition(visual, local));
                        presentationOffset = displayed - authoritativePosition;
                        position = displayed;
                        CurrentlyDividing++;
                    }
                    visualCount++;
                    diameterSum += diameter;
                    diameterMin = Mathf.Min(diameterMin, diameter);
                    diameterMax = Mathf.Max(diameterMax, diameter);
                }

                AppendReplicatorVisual(
                    i,
                    agent,
                    position,
                    rotation,
                    currentDirection,
                    moveDirection,
                    size,
                    color,
                    locomotion,
                    movementSeed,
                    diameter,
                    presentationOffset,
                    geodesicVisualGrowth,
                    ref batchCount,
                    replicatorMesh,
                    replicatorMaterial,
                    diagnostics);
            }
        }
        else
        {
            for (int i = 0; i < totalAgents; i++)
            {
                Replicator a = agents[i];

                AppendReplicatorVisual(
                    i,
                    a,
                    a.position,
                    a.rotation,
                    a.currentDirection,
                    a.moveDirection,
                    a.size,
                    a.color,
                    a.locomotion,
                    a.movementSeed,
                    1f,
                    Vector3.zero,
                    false,
                    ref batchCount,
                    replicatorMesh,
                    replicatorMaterial,
                    diagnostics);
            }
        }

        MinimumVisualDiameter = visualCount > 0 ? diameterMin : 0f;
        AverageVisualDiameter = visualCount > 0 ? (float)(diameterSum / visualCount) : 0f;
        MaximumVisualDiameter = visualCount > 0 ? diameterMax : 0f;
        if (batchCount > 0)
        {
            FlushBatch(batchCount, replicatorMesh, replicatorMaterial);
        }
        if (collectWork)
        {
            // Every organism is prepared and submitted. Anchored organisms emit two records.
            renderWork.Organisms += totalAgents;
            renderWork.GrowthUpdates += visualCount;
            renderWork.Dividing += CurrentlyDividing;
            renderWork.Corrections += InvalidVisualStateCorrections - correctionsBefore;
            renderWork.OptimizedPassives += optimizedPassives;
            renderWork.PassiveFallbacks += passiveFallbacks;
        }
    }

    private void AppendReplicatorVisual(
        int agentIndex,
        Replicator agent,
        Vector3 position,
        Quaternion fallbackRotation,
        Vector3 currentDirection,
        Vector3 moveDirection,
        float size,
        Color color,
        LocomotionType locomotion,
        float movementSeed,
        float diameterMultiplier,
        Vector3 presentationOffset,
        bool usePackedHeading,
        ref int batchCount,
        Mesh replicatorMesh,
        Material replicatorMaterial,
        ReplicatorMovementDiagnostics diagnostics)
    {
        float baseScale = 0.05f * Mathf.Max(0.1f, size) * diameterMultiplier;
        // Passive bodies are isotropic. Avoid normal/tangent reconstruction for the dominant
        // founder population; their authoritative continuous position is already render-ready.
        if (locomotion == LocomotionType.PassiveDrift)
        {
            // Apply visual offsets before emitting the instance. The packed pose remains authoritative.
            AppendPassiveVisual(agent, position, fallbackRotation, baseScale, color, presentationOffset, ref batchCount,
                replicatorMesh, replicatorMaterial, diagnostics);
            return;
        }

        Vector3 up = currentDirection.sqrMagnitude > 0.0001f ? currentDirection.normalized : position.normalized;
        if (up.sqrMagnitude <= 0.0001f)
        {
            up = Vector3.up;
        }

        Vector3 tangentForward = GetTangentForward(up, moveDirection, fallbackRotation);

        switch (locomotion)
        {
            case LocomotionType.Flagellum:
                {
                    // Geodesic steering already turns continuously. An index-keyed smoothing cache
                    // would briefly borrow another organism's heading after swap-back removal.
                    Vector3 visualForward = usePackedHeading ? tangentForward : GetSmoothedVisualForward(agentIndex, tangentForward, up);
                    Quaternion rodRotation = Quaternion.LookRotation(visualForward, up);

                    // Rod / bacterium-like body: elongated along local Z
                    Vector3 rodScale = new Vector3(
                        baseScale * 0.70f,
                        baseScale * 0.70f,
                        baseScale * 2.00f);

                    AddInstance(Matrix4x4.TRS(position, rodRotation, rodScale), color, ref batchCount, replicatorMesh, replicatorMaterial);
                    break;
                }

            case LocomotionType.Amoeboid:
                {
                    float t = Time.time;
                    float seedA = movementSeed * 0.73f;
                    float seedB = movementSeed * 1.19f;
                    float seedC = movementSeed * 1.61f;

                    float sx = 1f + 0.18f * Mathf.Sin(t * 2.6f + seedA);
                    float sy = 1f + 0.14f * Mathf.Sin(t * 3.3f + seedB);
                    float sz = 1f + 0.20f * Mathf.Sin(t * 2.1f + seedC);

                    Vector3 amoebaScale = new Vector3(
                        baseScale * 1.10f * sx,
                        baseScale * 1.00f * sy,
                        baseScale * 1.10f * sz);

                    Quaternion amoebaRotation = Quaternion.LookRotation(tangentForward, up) *
                                                Quaternion.Euler(
                                                    7f * Mathf.Sin(t * 1.8f + seedA),
                                                    10f * Mathf.Sin(t * 1.3f + seedB),
                                                    8f * Mathf.Sin(t * 1.6f + seedC));

                    AddInstance(Matrix4x4.TRS(position, amoebaRotation, amoebaScale), color, ref batchCount, replicatorMesh, replicatorMaterial);
                    break;
                }

            case LocomotionType.Anchored:
                {
                    Quaternion surfaceUpRotation = Quaternion.FromToRotation(Vector3.up, up);

                    // Thin stalk using the same sphere mesh, stretched strongly along Y
                    float stalkHeight = baseScale * 1.65f;
                    float stalkWidth = baseScale * 0.22f;
                    Vector3 stalkCenter = position - up * (stalkHeight * 0.35f);

                    Vector3 stalkScale = new Vector3(
                        stalkWidth,
                        stalkHeight,
                        stalkWidth);

                    Color stalkColor = color * 0.82f;
                    stalkColor.a = color.a;

                    AddInstance(Matrix4x4.TRS(stalkCenter, surfaceUpRotation, stalkScale), stalkColor, ref batchCount, replicatorMesh, replicatorMaterial);

                    // Body sitting on top of the stalk
                    Vector3 bodyPosition = position + up * (baseScale * 0.38f);
                    Quaternion bodyRotation = Quaternion.LookRotation(tangentForward, up);
                    Vector3 bodyScale = new Vector3(
                        baseScale * 0.95f,
                        baseScale * 1.10f,
                        baseScale * 0.95f);

                    AddInstance(Matrix4x4.TRS(bodyPosition, bodyRotation, bodyScale), color, ref batchCount, replicatorMesh, replicatorMaterial);
                    break;
                }

            case LocomotionType.PassiveDrift:
            default:
                {
                    Vector3 passiveScale = Vector3.one * baseScale * 0.50f;
                    AddInstance(Matrix4x4.TRS(position, fallbackRotation, passiveScale), color, ref batchCount, replicatorMesh, replicatorMaterial);
                    break;
                }
        }
    }

    private void AppendPassiveVisual(Replicator agent, Vector3 position, Quaternion rotation, float baseScale, Color color,
        Vector3 presentationOffset, ref int batchCount, Mesh mesh, Material material, ReplicatorMovementDiagnostics diagnostics)
    {
        Matrix4x4 matrix = Matrix4x4.TRS(ResolvePassiveRenderPosition(position), rotation, Vector3.one * baseScale * 0.50f);
        AddInstance(matrix, color, ref batchCount, mesh, material);
        diagnostics?.ObserveRenderedPosition(agent, matrix.MultiplyPoint3x4(Vector3.zero), presentationOffset);
#if UNITY_EDITOR
        TestPassiveObservation?.Invoke(agent, matrix.MultiplyPoint3x4(Vector3.zero), presentationOffset);
#endif
    }

    public static Vector3 ResolvePassiveRenderPosition(Vector3 packedWorldPosition) => packedWorldPosition;

    private Vector3 GetTangentForward(Vector3 surfaceNormal, Vector3 moveDirection, Quaternion fallbackRotation)
    {
        Vector3 tangent = Vector3.ProjectOnPlane(moveDirection, surfaceNormal);

        if (tangent.sqrMagnitude > 0.0001f)
        {
            return tangent.normalized;
        }

        Vector3 fallbackForward = Vector3.ProjectOnPlane(fallbackRotation * Vector3.forward, surfaceNormal);
        if (fallbackForward.sqrMagnitude > 0.0001f)
        {
            return fallbackForward.normalized;
        }

        Vector3 cross = Vector3.Cross(surfaceNormal, Vector3.up);
        if (cross.sqrMagnitude > 0.0001f)
        {
            return cross.normalized;
        }

        return Vector3.Cross(surfaceNormal, Vector3.right).normalized;
    }

    private void AddInstance(Matrix4x4 matrix, Color color, ref int batchCount, Mesh replicatorMesh, Material replicatorMaterial)
    {
        matrixBatch[batchCount] = matrix;
        colorBatch[batchCount] = color;
        batchCount++;

        if (batchCount == BatchCapacity)
        {
            FlushBatch(batchCount, replicatorMesh, replicatorMaterial);
            batchCount = 0;
        }
    }

    private MaterialPropertyBlock GetOrCreatePropertyBlock()
    {
        if (propertyBlock == null)
        {
            propertyBlock = new MaterialPropertyBlock();
        }

        return propertyBlock;
    }

    private void FlushBatch(int count, Mesh replicatorMesh, Material replicatorMaterial)
    {
        using var flush = ProfileBatches ? FlushMarker.Auto() : default;
        Vector4 transparentBlack = Vector4.zero;
        for (int i = count; i < BatchCapacity; i++)
        {
            colorBatch[i] = transparentBlack;
        }

        bool createPropertyBlock = ProfileBatches && propertyBlock == null;
        MaterialPropertyBlock activePropertyBlock = GetOrCreatePropertyBlock();
        using (ProfileBatches ? PropertyMarker.Auto() : default)
        {
            activePropertyBlock.SetVectorArray(BaseColorID, colorBatch);
            activePropertyBlock.SetVectorArray(ColorID, colorBatch);
            activePropertyBlock.SetVectorArray(EmissionID, colorBatch);
        }

        using (ProfileBatches ? DrawMarker.Auto() : default)
        {
#if UNITY_EDITOR
            if (TestSubmission != null) TestSubmission(count, matrixBatch, activePropertyBlock);
            else
#endif
            Graphics.DrawMeshInstanced(
                replicatorMesh,
                0,
                replicatorMaterial,
                matrixBatch,
                count,
                activePropertyBlock,
                UnityEngine.Rendering.ShadowCastingMode.Off,
                true,
                0,
                null,
                UnityEngine.Rendering.LightProbeUsage.Off
            );
        }
        if (TrackPreparation || ProfileBatches)
        {
            renderWork.Records += count;
            renderWork.Batches++;
            if (createPropertyBlock) renderWork.PropertyBlocksCreated++;
        }
        VisibilityBatchObserver?.Invoke(new System.ReadOnlySpan<Matrix4x4>(matrixBatch, 0, count));
    }

    private Vector3 GetSmoothedVisualForward(int index, Vector3 targetForward, Vector3 surfaceNormal)
    {
        while (smoothedForwardByIndex.Count <= index)
        {
            smoothedForwardByIndex.Add(targetForward);
        }

        Vector3 previous = smoothedForwardByIndex[index];
        if (previous.sqrMagnitude <= 0.0001f)
        {
            previous = targetForward;
        }

        previous = Vector3.ProjectOnPlane(previous, surfaceNormal);
        if (previous.sqrMagnitude <= 0.0001f)
        {
            previous = targetForward;
        }

        previous.Normalize();
        targetForward = Vector3.ProjectOnPlane(targetForward, surfaceNormal);
        if (targetForward.sqrMagnitude <= 0.0001f)
        {
            targetForward = previous;
        }
        targetForward.Normalize();

        float dt = Mathf.Max(0.0001f, Time.deltaTime);
        float lerp = 1f - Mathf.Exp(-FlagellumVisualTurnSharpness * dt);

        Vector3 smoothed = Vector3.Slerp(previous, targetForward, lerp);
        smoothed = Vector3.ProjectOnPlane(smoothed, surfaceNormal);
        if (smoothed.sqrMagnitude <= 0.0001f)
        {
            smoothed = targetForward;
        }

        smoothed.Normalize();
        smoothedForwardByIndex[index] = smoothed;
        return smoothed;
    }
}
