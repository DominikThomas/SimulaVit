using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using Unity.Profiling;

/// <summary>
/// ReplicatorPopulationState is authoritative for hot per-agent simulation fields.
/// Replicator objects are companion/reference objects, not hot-path authorities.
/// Do not reintroduce broad SyncFromAgents/SyncToAgents in hot paths.
/// </summary>
public partial class ReplicatorPopulationState : IDisposable
{
    private static readonly ProfilerMarker CapacityGrowth = new ProfilerMarker("ReplicatorPopulationState.CapacityGrowth");
    private static readonly ProfilerMarker SwapBackRemoval = new ProfilerMarker("ReplicatorPopulationState.SwapBackRemoval");
    public int Count { get; private set; }
    internal uint StructuralVersion { get; private set; }
    // Unlike the assertion-only structural counter, this protects borrowed storage
    // across custom callbacks in players too.
    internal uint StorageVersion { get; private set; }

    [System.Diagnostics.Conditional("UNITY_ASSERTIONS")]
    private void AdvanceStructuralVersion()
    {
        unchecked { StructuralVersion++; }
    }

    private NativeArray<Vector3> nativePosition;
    public Span<Vector3> Position => nativePosition.IsCreated ? nativePosition.AsSpan() : default;
    internal NativeArray<Vector3> NativePosition => nativePosition;
    private NativeArray<Quaternion> nativeRotation;
    public Span<Quaternion> Rotation => nativeRotation.IsCreated ? nativeRotation.AsSpan() : default;
    internal NativeArray<Quaternion> NativeRotation => nativeRotation;
    private NativeArray<Vector3> nativeCurrentDirection;
    public Span<Vector3> CurrentDirection => nativeCurrentDirection.IsCreated ? nativeCurrentDirection.AsSpan() : default;
    internal NativeArray<Vector3> NativeCurrentDirection => nativeCurrentDirection;
    private NativeArray<Vector3> nativeMoveDirection;
    public Span<Vector3> MoveDirection => nativeMoveDirection.IsCreated ? nativeMoveDirection.AsSpan() : default;
    internal NativeArray<Vector3> NativeMoveDirection => nativeMoveDirection;
    private NativeArray<Vector3> nativeDesiredMoveDirection;
    public Span<Vector3> DesiredMoveDirection => nativeDesiredMoveDirection.IsCreated ? nativeDesiredMoveDirection.AsSpan() : default;
    internal NativeArray<Vector3> NativeDesiredMoveDirection => nativeDesiredMoveDirection;
    public Vector3[] Velocity = new Vector3[0];
    private NativeArray<float> energy;
    private bool disposed;
    // Views are valid until capacity growth or disposal. Jobs complete before either can occur.
    public Span<float> Energy => energy.AsSpan();
    internal NativeArray<float> NativeEnergy => energy;
    internal NativeArray<float>.ReadOnly ReadOnlyEnergy => energy.AsReadOnly();
    private NativeArray<float> nativeAge;
    public Span<float> Age => nativeAge.IsCreated ? nativeAge.AsSpan() : default;
    internal NativeArray<float> NativeAge => nativeAge;
    private NativeArray<float> nativeOrganicCStore;
    public Span<float> OrganicCStore => nativeOrganicCStore.IsCreated ? nativeOrganicCStore.AsSpan() : default;
    internal NativeArray<float> NativeOrganicCStore => nativeOrganicCStore;
    public float[] SpeedFactor = new float[0];
    public float[] AttackCooldown = new float[0];
    public float[] FearCooldown = new float[0];
    public bool[] Alive = new bool[0];
    // Habitat identity is simulation authority. Position remains a render coordinate.
    private NativeArray<int> nativeGeodesicCellIndex;
    public Span<int> GeodesicCellIndex => nativeGeodesicCellIndex.IsCreated ? nativeGeodesicCellIndex.AsSpan() : default;
    internal NativeArray<int> NativeGeodesicCellIndex => nativeGeodesicCellIndex;
    private NativeArray<float> nativeMaxLifespan;
    public Span<float> MaxLifespan => nativeMaxLifespan.IsCreated ? nativeMaxLifespan.AsSpan() : default;
    internal NativeArray<float> NativeMaxLifespan => nativeMaxLifespan;
    private NativeArray<float> nativeBiomassTarget;
    public Span<float> BiomassTarget => nativeBiomassTarget.IsCreated ? nativeBiomassTarget.AsSpan() : default;
    internal NativeArray<float> NativeBiomassTarget => nativeBiomassTarget;

    private NativeArray<MetabolismType> nativeMetabolism;
    public Span<MetabolismType> Metabolism => nativeMetabolism.IsCreated ? nativeMetabolism.AsSpan() : default;
    internal NativeArray<MetabolismType> NativeMetabolism => nativeMetabolism;
    private NativeArray<LocomotionType> nativeLocomotion;
    public Span<LocomotionType> Locomotion => nativeLocomotion.IsCreated ? nativeLocomotion.AsSpan() : default;
    internal NativeArray<LocomotionType> NativeLocomotion => nativeLocomotion;

    private NativeArray<float> nativeOptimalTempMin;
    public Span<float> OptimalTempMin => nativeOptimalTempMin.IsCreated ? nativeOptimalTempMin.AsSpan() : default;
    internal NativeArray<float> NativeOptimalTempMin => nativeOptimalTempMin;
    private NativeArray<float> nativeOptimalTempMax;
    public Span<float> OptimalTempMax => nativeOptimalTempMax.IsCreated ? nativeOptimalTempMax.AsSpan() : default;
    internal NativeArray<float> NativeOptimalTempMax => nativeOptimalTempMax;
    private NativeArray<float> nativeLethalTempMargin;
    public Span<float> LethalTempMargin => nativeLethalTempMargin.IsCreated ? nativeLethalTempMargin.AsSpan() : default;
    internal NativeArray<float> NativeLethalTempMargin => nativeLethalTempMargin;
    // Geodesic accumulated full-severity-equivalent exposure, owned by this organism.
    private NativeArray<float> coldExposure;
    private NativeArray<float> heatExposure;
    private NativeArray<bool> canReplicate;
    public Span<float> ColdTemperatureExposureSeconds => coldExposure.AsSpan();
    public Span<float> HeatTemperatureExposureSeconds => heatExposure.AsSpan();
    public Span<bool> CanReplicate => canReplicate.AsSpan();
    // The lifecycle job borrows these views through its synchronous completion boundary.
    internal NativeArray<float> NativeColdExposure => coldExposure;
    internal NativeArray<float> NativeHeatExposure => heatExposure;
    internal NativeArray<bool> NativeCanReplicate => canReplicate;

    public float[] StarveCo2Seconds = new float[0];
    public float[] StarveH2sSeconds = new float[0];
    public float[] StarveH2Seconds = new float[0];
    public float[] StarveLightSeconds = new float[0];
    public float[] StarveOrganicCFoodSeconds = new float[0];
    public float[] StarveO2Seconds = new float[0];
    public float[] StarveCh4Seconds = new float[0];
    public float[] StarveStoredCSeconds = new float[0];
    public float[] O2ToxicSeconds = new float[0];
    public float[] O2ComfortMax = new float[0];
    public float[] O2StressMax = new float[0];

    public float[] LastHabitatValue = new float[0];
    public float[] TumbleProbability = new float[0];
    public float[] NextSenseTime = new float[0];
    private NativeArray<float> nativeMovementSeed;
    public Span<float> MovementSeed => nativeMovementSeed.IsCreated ? nativeMovementSeed.AsSpan() : default;
    internal NativeArray<float> NativeMovementSeed => nativeMovementSeed;
    // Geodesic passive dispersal owns this deterministic per-agent stream cursor.
    // It is population state so births and swap-back removals cannot desynchronise it.
    private NativeArray<uint> nativePassiveMovementSequence;
    public Span<uint> PassiveMovementSequence => nativePassiveMovementSequence.IsCreated ? nativePassiveMovementSequence.AsSpan() : default;
    internal NativeArray<uint> NativePassiveMovementSequence => nativePassiveMovementSequence;
    // Geodesic-local kinematic state. These are visual/transport coordinates, never habitat authority.
    private NativeArray<Vector3> nativePassiveDriftDirection;
    public Span<Vector3> PassiveDriftDirection => nativePassiveDriftDirection.IsCreated ? nativePassiveDriftDirection.AsSpan() : default;
    internal NativeArray<Vector3> NativePassiveDriftDirection => nativePassiveDriftDirection;
    private NativeArray<Vector3> nativePassiveDriftTangent;
    public Span<Vector3> PassiveDriftTangent => nativePassiveDriftTangent.IsCreated ? nativePassiveDriftTangent.AsSpan() : default;
    internal NativeArray<Vector3> NativePassiveDriftTangent => nativePassiveDriftTangent;
    private NativeArray<float> nativePassiveWanderRate;
    public Span<float> PassiveWanderRate => nativePassiveWanderRate.IsCreated ? nativePassiveWanderRate.AsSpan() : default;
    internal NativeArray<float> NativePassiveWanderRate => nativePassiveWanderRate;
    private NativeArray<float> nativePassiveTargetWanderRate;
    public Span<float> PassiveTargetWanderRate => nativePassiveTargetWanderRate.IsCreated ? nativePassiveTargetWanderRate.AsSpan() : default;
    internal NativeArray<float> NativePassiveTargetWanderRate => nativePassiveTargetWanderRate;
    private NativeArray<float> nativeNextPassiveWanderUpdateTime;
    public Span<float> NextPassiveWanderUpdateTime => nativeNextPassiveWanderUpdateTime.IsCreated ? nativeNextPassiveWanderUpdateTime.AsSpan() : default;
    internal NativeArray<float> NativeNextPassiveWanderUpdateTime => nativeNextPassiveWanderUpdateTime;
    // Clock selection belongs to the current world. Both formats retain native
    // capacity so the job can borrow them without allocating dummy containers.
    internal bool PreciseDeadlines { get; set; }
    private NativeArray<double> preciseWander, preciseVertical;
    internal Span<double> PrecisePassiveWanderDeadline => preciseWander.AsSpan();
    internal Span<double> PrecisePassiveVerticalDeadline => preciseVertical.AsSpan();
    internal NativeArray<double> NativeWanderDeadline => preciseWander;
    internal NativeArray<double> NativeVerticalDeadline => preciseVertical;
    private NativeArray<uint> nativePassiveWanderSequence;
    public Span<uint> PassiveWanderSequence => nativePassiveWanderSequence.IsCreated ? nativePassiveWanderSequence.AsSpan() : default;
    internal NativeArray<uint> NativePassiveWanderSequence => nativePassiveWanderSequence;
    private NativeArray<float> nativeNextPassiveVerticalDriftTime;
    public Span<float> NextPassiveVerticalDriftTime => nativeNextPassiveVerticalDriftTime.IsCreated ? nativeNextPassiveVerticalDriftTime.AsSpan() : default;
    internal NativeArray<float> NativeNextPassiveVerticalDriftTime => nativeNextPassiveVerticalDriftTime;
    private NativeArray<float> nativePassiveVisualRadius;
    public Span<float> PassiveVisualRadius => nativePassiveVisualRadius.IsCreated ? nativePassiveVisualRadius.AsSpan() : default;
    internal NativeArray<float> NativePassiveVisualRadius => nativePassiveVisualRadius;
    // Transport direction/tangent/radius above are shared by passive and active geodesic movement.
    private NativeArray<GeodesicActiveMovementState> nativeActiveMovement;
    public Span<GeodesicActiveMovementState> ActiveMovement => nativeActiveMovement.IsCreated ? nativeActiveMovement.AsSpan() : default;
    internal NativeArray<GeodesicActiveMovementState> NativeActiveMovement => nativeActiveMovement;
    public float[] Size = new float[0];
    // Presentation state follows the same copy/clear/capacity lifecycle as biological state.
    private NativeArray<ReplicatorVisualState> nativeVisualGrowth;
    public Span<ReplicatorVisualState> VisualGrowth => nativeVisualGrowth.IsCreated ? nativeVisualGrowth.AsSpan() : default;
    internal NativeArray<ReplicatorVisualState> NativeVisualGrowth => nativeVisualGrowth;
    private NativeArray<Color> nativeColor;
    public Span<Color> Color => nativeColor.IsCreated ? nativeColor.AsSpan() : default;
    internal NativeArray<Color> NativeColor => nativeColor;
    private NativeArray<int> nativeCurrentOceanLayerIndex;
    public Span<int> CurrentOceanLayerIndex => nativeCurrentOceanLayerIndex.IsCreated ? nativeCurrentOceanLayerIndex.AsSpan() : default;
    internal NativeArray<int> NativeCurrentOceanLayerIndex => nativeCurrentOceanLayerIndex;
    private NativeArray<int> nativePreferredOceanLayerIndex;
    public Span<int> PreferredOceanLayerIndex => nativePreferredOceanLayerIndex.IsCreated ? nativePreferredOceanLayerIndex.AsSpan() : default;
    internal NativeArray<int> NativePreferredOceanLayerIndex => nativePreferredOceanLayerIndex;

    public void EnsureMatchesAgentCount(List<Replicator> agents)
    {
        if (agents == null)
        {
            if (Count != 0) AdvanceStructuralVersion();
            Count = 0;
            return;
        }

        int required = agents.Count;
        EnsureCapacity(required);

        if (Count < required)
        {
            for (int i = Count; i < required; i++)
            {
                ResetPassiveMovementEntry(i);
                CopyFromReplicatorData(i, agents[i]);
            }
        }

        if (Count != required) AdvanceStructuralVersion();
        Count = required;
    }

    public void AddAgentFromReplicatorData(Replicator agent)
    {
        EnsureCapacity(Count + 1);
        ResetPassiveMovementEntry(Count);
        CopyFromReplicatorData(Count, agent);
        Count++;
        AdvanceStructuralVersion();
    }

    public void RemoveAgentAtSwapBack(int index)
    {
        if (index < 0 || index >= Count)
        {
            return;
        }

        using (SwapBackRemoval.Auto())
        {
            int last = Count - 1;
            if (index != last)
            {
                CopyEntry(last, index);
            }

            ClearEntry(last);
            Count = last;
            AdvanceStructuralVersion();
        }
    }

    /// <summary>Clears live state while retaining allocated buffers for the next game.</summary>
    public void Reset()
    {
        AdvanceStructuralVersion();
        Count = 0;
        PreciseDeadlines = false;
    }

    public void Dispose()
    {
        if (disposed) return;
        Reset();
        unchecked { StorageVersion++; }
        DisposeNative(ref energy);
        DisposeNative(ref coldExposure);
        DisposeNative(ref heatExposure);
        DisposeNative(ref canReplicate);
        DisposeNative(ref nativeAge);
        DisposeNative(ref nativeMaxLifespan);
        DisposeNative(ref nativeOrganicCStore);
        DisposeNative(ref nativeBiomassTarget);
        DisposeNative(ref nativeMetabolism);
        DisposeNative(ref nativeOptimalTempMin);
        DisposeNative(ref nativeOptimalTempMax);
        DisposeNative(ref nativeLethalTempMargin);
        DisposeNative(ref nativeVisualGrowth);
        DisposeNative(ref nativeColor);
        DisposeNative(ref nativePosition);
        DisposeNative(ref nativeRotation);
        DisposeNative(ref nativeCurrentDirection);
        DisposeNative(ref nativeMoveDirection);
        DisposeNative(ref nativeDesiredMoveDirection);
        DisposeNative(ref nativeGeodesicCellIndex);
        DisposeNative(ref nativeLocomotion);
        DisposeNative(ref nativeMovementSeed);
        DisposeNative(ref nativePassiveMovementSequence);
        DisposeNative(ref nativePassiveDriftDirection);
        DisposeNative(ref nativePassiveDriftTangent);
        DisposeNative(ref nativePassiveWanderRate);
        DisposeNative(ref nativePassiveTargetWanderRate);
        DisposeNative(ref nativeNextPassiveWanderUpdateTime);
        DisposeNative(ref nativePassiveWanderSequence);
        DisposeNative(ref nativeNextPassiveVerticalDriftTime);
        DisposeNative(ref nativePassiveVisualRadius);
        DisposeNative(ref nativeActiveMovement);
        DisposeNative(ref nativeCurrentOceanLayerIndex);
        DisposeNative(ref nativePreferredOceanLayerIndex);
        DisposeNative(ref preciseWander);
        DisposeNative(ref preciseVertical);
        disposed = true;
    }

    private static void DisposeNative<T>(ref NativeArray<T> array) where T : struct
    {
        if (array.IsCreated) array.Dispose();
        array = default;
    }

    private void GrowNative<T>(ref NativeArray<T> array, int capacity) where T : struct
    {
        var grown = new NativeArray<T>(capacity, Allocator.Persistent);
        if (array.IsCreated) NativeArray<T>.Copy(array, grown, Count);
        DisposeNative(ref array);
        array = grown;
    }

    public void CopyToRenderState(int index, Replicator agent)
    {
        if (agent == null || index < 0 || index >= Count)
        {
            return;
        }

        agent.position = Position[index];
        agent.rotation = Rotation[index];
        agent.currentDirection = CurrentDirection[index];
        agent.moveDirection = MoveDirection[index];
        agent.size = Size[index];
        agent.visualGrowth = VisualGrowth[index];
        agent.color = Color[index];
    }

    public void CopyToDebugState(int index, Replicator agent)
    {
        if (agent == null || index < 0 || index >= Count)
        {
            return;
        }

        agent.position = Position[index];
        agent.currentDirection = CurrentDirection[index];
        agent.metabolism = Metabolism[index];
        agent.locomotion = Locomotion[index];
        agent.energy = Energy[index];
        agent.organicCStore = OrganicCStore[index];
        agent.age = Age[index];
        agent.coldTemperatureExposureSeconds = ColdTemperatureExposureSeconds[index];
        agent.heatTemperatureExposureSeconds = HeatTemperatureExposureSeconds[index];
        agent.attackCooldown = AttackCooldown[index];
        agent.starveCo2Seconds = StarveCo2Seconds[index];
        agent.starveH2sSeconds = StarveH2sSeconds[index];
        agent.starveH2Seconds = StarveH2Seconds[index];
        agent.starveLightSeconds = StarveLightSeconds[index];
        agent.starveOrganicCFoodSeconds = StarveOrganicCFoodSeconds[index];
        agent.starveO2Seconds = StarveO2Seconds[index];
        agent.starveCh4Seconds = StarveCh4Seconds[index];
        agent.starveStoredCSeconds = StarveStoredCSeconds[index];
        agent.o2ToxicSeconds = O2ToxicSeconds[index];
        agent.currentOceanLayerIndex = CurrentOceanLayerIndex[index];
        agent.preferredOceanLayerIndex = PreferredOceanLayerIndex[index];
        agent.geodesicCellIndex = GeodesicCellIndex[index];
        agent.maxLifespan = MaxLifespan[index];
        agent.biomassTarget = BiomassTarget[index];
        agent.visualGrowth = VisualGrowth[index];
        agent.color = Color[index];
    }

    public void CopyPredationEntryToAgent(int index, Replicator agent)
    {
        if (agent == null || index < 0 || index >= Count)
        {
            return;
        }

        agent.energy = Energy[index];
        agent.organicCStore = OrganicCStore[index];
        agent.attackCooldown = AttackCooldown[index];
    }

    public void CopySteeringEntryToAgent(int index, Replicator agent)
    {
        if (agent == null || index < 0 || index >= Count)
        {
            return;
        }

        agent.moveDirection = MoveDirection[index];
        agent.desiredMoveDir = DesiredMoveDirection[index];
        agent.lastHabitatValue = LastHabitatValue[index];
        agent.tumbleProbability = TumbleProbability[index];
        agent.nextSenseTime = NextSenseTime[index];
        agent.currentOceanLayerIndex = CurrentOceanLayerIndex[index];
        agent.preferredOceanLayerIndex = PreferredOceanLayerIndex[index];
    }

    public void CopyHotStateToAgent(int index, Replicator agent)
    {
        if (agent == null || index < 0 || index >= Count)
        {
            return;
        }

        agent.position = Position[index];
        agent.rotation = Rotation[index];
        agent.currentDirection = CurrentDirection[index];
        agent.moveDirection = MoveDirection[index];
        agent.desiredMoveDir = DesiredMoveDirection[index];
        agent.velocity = Velocity[index];
        agent.energy = Energy[index];
        agent.age = Age[index];
        agent.coldTemperatureExposureSeconds = ColdTemperatureExposureSeconds[index];
        agent.heatTemperatureExposureSeconds = HeatTemperatureExposureSeconds[index];
        agent.organicCStore = OrganicCStore[index];
        agent.speedFactor = SpeedFactor[index];
        agent.attackCooldown = AttackCooldown[index];
        agent.fearCooldown = FearCooldown[index];
        agent.starveCo2Seconds = StarveCo2Seconds[index];
        agent.starveH2sSeconds = StarveH2sSeconds[index];
        agent.starveH2Seconds = StarveH2Seconds[index];
        agent.starveLightSeconds = StarveLightSeconds[index];
        agent.starveOrganicCFoodSeconds = StarveOrganicCFoodSeconds[index];
        agent.starveO2Seconds = StarveO2Seconds[index];
        agent.starveCh4Seconds = StarveCh4Seconds[index];
        agent.starveStoredCSeconds = StarveStoredCSeconds[index];
        agent.o2ToxicSeconds = O2ToxicSeconds[index];
        agent.o2ComfortMax = O2ComfortMax[index];
        agent.o2StressMax = O2StressMax[index];
        agent.canReplicate = CanReplicate[index];
        agent.lastHabitatValue = LastHabitatValue[index];
        agent.tumbleProbability = TumbleProbability[index];
        agent.nextSenseTime = NextSenseTime[index];
        agent.currentOceanLayerIndex = CurrentOceanLayerIndex[index];
        agent.preferredOceanLayerIndex = PreferredOceanLayerIndex[index];
        agent.geodesicCellIndex = GeodesicCellIndex[index];
        agent.maxLifespan = MaxLifespan[index];
        agent.biomassTarget = BiomassTarget[index];
        agent.color = Color[index];
        agent.size = Size[index];
        agent.visualGrowth = VisualGrowth[index];
        agent.geodesicMovement = new GeodesicMovementSnapshot
        {
            directionLocal = PassiveDriftDirection[index], tangentLocal = PassiveDriftTangent[index],
            radius = PassiveVisualRadius[index], active = ActiveMovement[index]
        };
    }

    // Compatibility-only broad mirror. Do not use in hot simulation systems.
    public void SyncFromAgents(List<Replicator> agents)
    {
        EnsureMatchesAgentCount(agents);
        for (int i = 0; i < Count; i++)
        {
            CopyFromReplicatorData(i, agents[i]);
        }
    }

    // Compatibility-only broad mirror. Do not use in hot simulation systems.
    public void SyncToAgents(List<Replicator> agents)
    {
        int count = Mathf.Min(Count, agents.Count);
        for (int i = 0; i < count; i++)
        {
            CopyHotStateToAgent(i, agents[i]);
        }
    }

    private void CopyFromReplicatorData(int index, Replicator agent)
    {
        Position[index] = agent.position;
        Rotation[index] = agent.rotation;
        CurrentDirection[index] = agent.currentDirection;
        MoveDirection[index] = agent.moveDirection;
        DesiredMoveDirection[index] = agent.desiredMoveDir;
        Velocity[index] = agent.velocity;
        Energy[index] = agent.energy;
        Age[index] = agent.age;
        OrganicCStore[index] = agent.organicCStore;
        SpeedFactor[index] = agent.speedFactor;
        AttackCooldown[index] = agent.attackCooldown;
        FearCooldown[index] = agent.fearCooldown;
        Metabolism[index] = agent.metabolism;
        Locomotion[index] = agent.locomotion;
        Alive[index] = true;
        GeodesicCellIndex[index] = agent.geodesicCellIndex;
        MaxLifespan[index] = agent.maxLifespan;
        BiomassTarget[index] = agent.biomassTarget;
        OptimalTempMin[index] = agent.optimalTempMin;
        OptimalTempMax[index] = agent.optimalTempMax;
        LethalTempMargin[index] = agent.lethalTempMargin;
        ColdTemperatureExposureSeconds[index] = agent.coldTemperatureExposureSeconds;
        HeatTemperatureExposureSeconds[index] = agent.heatTemperatureExposureSeconds;
        StarveCo2Seconds[index] = agent.starveCo2Seconds;
        StarveH2sSeconds[index] = agent.starveH2sSeconds;
        StarveH2Seconds[index] = agent.starveH2Seconds;
        StarveLightSeconds[index] = agent.starveLightSeconds;
        StarveOrganicCFoodSeconds[index] = agent.starveOrganicCFoodSeconds;
        StarveO2Seconds[index] = agent.starveO2Seconds;
        StarveCh4Seconds[index] = agent.starveCh4Seconds;
        StarveStoredCSeconds[index] = agent.starveStoredCSeconds;
        O2ToxicSeconds[index] = agent.o2ToxicSeconds;
        O2ComfortMax[index] = agent.o2ComfortMax;
        O2StressMax[index] = agent.o2StressMax;
        CanReplicate[index] = agent.canReplicate;
        LastHabitatValue[index] = agent.lastHabitatValue;
        TumbleProbability[index] = agent.tumbleProbability;
        NextSenseTime[index] = agent.nextSenseTime;
        MovementSeed[index] = agent.movementSeed;
        ActiveMovement[index] = agent.geodesicMovement.active;
        PassiveDriftDirection[index] = agent.geodesicMovement.directionLocal;
        PassiveDriftTangent[index] = agent.geodesicMovement.tangentLocal;
        PassiveVisualRadius[index] = agent.geodesicMovement.radius;
        Size[index] = agent.size;
        VisualGrowth[index] = agent.visualGrowth;
        if (!VisualGrowth[index].initialized)
            ReplicatorVisualGrowth.InitializeCycle(ref VisualGrowth[index], agent.organicCStore, ReplicatorVisualGrowthSettings.Default);
        Color[index] = agent.color;
        CurrentOceanLayerIndex[index] = agent.currentOceanLayerIndex;
        PreferredOceanLayerIndex[index] = agent.preferredOceanLayerIndex;
    }

    private void CopyEntry(int srcIndex, int dstIndex)
    {
        Position[dstIndex] = Position[srcIndex];
        Rotation[dstIndex] = Rotation[srcIndex];
        CurrentDirection[dstIndex] = CurrentDirection[srcIndex];
        MoveDirection[dstIndex] = MoveDirection[srcIndex];
        DesiredMoveDirection[dstIndex] = DesiredMoveDirection[srcIndex];
        Velocity[dstIndex] = Velocity[srcIndex];
        Energy[dstIndex] = Energy[srcIndex];
        Age[dstIndex] = Age[srcIndex];
        OrganicCStore[dstIndex] = OrganicCStore[srcIndex];
        SpeedFactor[dstIndex] = SpeedFactor[srcIndex];
        AttackCooldown[dstIndex] = AttackCooldown[srcIndex];
        FearCooldown[dstIndex] = FearCooldown[srcIndex];
        Alive[dstIndex] = Alive[srcIndex];
        GeodesicCellIndex[dstIndex] = GeodesicCellIndex[srcIndex];
        MaxLifespan[dstIndex] = MaxLifespan[srcIndex];
        BiomassTarget[dstIndex] = BiomassTarget[srcIndex];
        Metabolism[dstIndex] = Metabolism[srcIndex];
        Locomotion[dstIndex] = Locomotion[srcIndex];
        OptimalTempMin[dstIndex] = OptimalTempMin[srcIndex];
        OptimalTempMax[dstIndex] = OptimalTempMax[srcIndex];
        LethalTempMargin[dstIndex] = LethalTempMargin[srcIndex];
        ColdTemperatureExposureSeconds[dstIndex] = ColdTemperatureExposureSeconds[srcIndex];
        HeatTemperatureExposureSeconds[dstIndex] = HeatTemperatureExposureSeconds[srcIndex];
        StarveCo2Seconds[dstIndex] = StarveCo2Seconds[srcIndex];
        StarveH2sSeconds[dstIndex] = StarveH2sSeconds[srcIndex];
        StarveH2Seconds[dstIndex] = StarveH2Seconds[srcIndex];
        StarveLightSeconds[dstIndex] = StarveLightSeconds[srcIndex];
        StarveOrganicCFoodSeconds[dstIndex] = StarveOrganicCFoodSeconds[srcIndex];
        StarveO2Seconds[dstIndex] = StarveO2Seconds[srcIndex];
        StarveCh4Seconds[dstIndex] = StarveCh4Seconds[srcIndex];
        StarveStoredCSeconds[dstIndex] = StarveStoredCSeconds[srcIndex];
        O2ToxicSeconds[dstIndex] = O2ToxicSeconds[srcIndex];
        O2ComfortMax[dstIndex] = O2ComfortMax[srcIndex];
        O2StressMax[dstIndex] = O2StressMax[srcIndex];
        CanReplicate[dstIndex] = CanReplicate[srcIndex];
        LastHabitatValue[dstIndex] = LastHabitatValue[srcIndex];
        TumbleProbability[dstIndex] = TumbleProbability[srcIndex];
        NextSenseTime[dstIndex] = NextSenseTime[srcIndex];
        MovementSeed[dstIndex] = MovementSeed[srcIndex];
        PassiveMovementSequence[dstIndex] = PassiveMovementSequence[srcIndex];
        PassiveDriftDirection[dstIndex] = PassiveDriftDirection[srcIndex];
        PassiveDriftTangent[dstIndex] = PassiveDriftTangent[srcIndex];
        PassiveWanderRate[dstIndex] = PassiveWanderRate[srcIndex];
        PassiveTargetWanderRate[dstIndex] = PassiveTargetWanderRate[srcIndex];
        NextPassiveWanderUpdateTime[dstIndex] = NextPassiveWanderUpdateTime[srcIndex];
        PrecisePassiveWanderDeadline[dstIndex] = PrecisePassiveWanderDeadline[srcIndex];
        PassiveWanderSequence[dstIndex] = PassiveWanderSequence[srcIndex];
        NextPassiveVerticalDriftTime[dstIndex] = NextPassiveVerticalDriftTime[srcIndex];
        PrecisePassiveVerticalDeadline[dstIndex] = PrecisePassiveVerticalDeadline[srcIndex];
        PassiveVisualRadius[dstIndex] = PassiveVisualRadius[srcIndex];
        ActiveMovement[dstIndex] = ActiveMovement[srcIndex];
        Size[dstIndex] = Size[srcIndex];
        VisualGrowth[dstIndex] = VisualGrowth[srcIndex];
        Color[dstIndex] = Color[srcIndex];
        CurrentOceanLayerIndex[dstIndex] = CurrentOceanLayerIndex[srcIndex];
        PreferredOceanLayerIndex[dstIndex] = PreferredOceanLayerIndex[srcIndex];
    }

    private void ClearEntry(int index)
    {
        Position[index] = default;
        Rotation[index] = default;
        CurrentDirection[index] = default;
        MoveDirection[index] = default;
        DesiredMoveDirection[index] = default;
        Velocity[index] = default;
        Energy[index] = 0f;
        Age[index] = 0f;
        OrganicCStore[index] = 0f;
        VisualGrowth[index] = default;
        SpeedFactor[index] = 0f;
        AttackCooldown[index] = 0f;
        FearCooldown[index] = 0f;
        Alive[index] = false;
        GeodesicCellIndex[index] = 0;
        MaxLifespan[index] = 0f;
        BiomassTarget[index] = 0f;
        ColdTemperatureExposureSeconds[index] = 0f;
        HeatTemperatureExposureSeconds[index] = 0f;
        Metabolism[index] = default;
        Locomotion[index] = default;
        ResetPassiveMovementEntry(index);
    }

    private void ResetPassiveMovementEntry(int index)
    {
        PassiveMovementSequence[index] = 0;
        PassiveDriftDirection[index] = default;
        PassiveDriftTangent[index] = default;
        PassiveWanderRate[index] = 0f;
        PassiveTargetWanderRate[index] = 0f;
        NextPassiveWanderUpdateTime[index] = 0f;
        PrecisePassiveWanderDeadline[index] = 0d;
        PassiveWanderSequence[index] = 0;
        NextPassiveVerticalDriftTime[index] = 0f;
        PrecisePassiveVerticalDeadline[index] = 0d;
        PassiveVisualRadius[index] = 0f;
        ActiveMovement[index] = default;
    }

    void EnsureCapacity(int required)
    {
        if (disposed) throw new ObjectDisposedException(nameof(ReplicatorPopulationState));
        if (nativePosition.Length >= required)
        {
            return;
        }

        using (CapacityGrowth.Auto())
        {
        AdvanceStructuralVersion();
        unchecked { StorageVersion++; }
        int newCapacity = Mathf.NextPowerOfTwo(Mathf.Max(4, required));
        GrowNative(ref energy, newCapacity);
        GrowNative(ref coldExposure, newCapacity);
        GrowNative(ref heatExposure, newCapacity);
        GrowNative(ref canReplicate, newCapacity);
        GrowNative(ref nativePosition, newCapacity);
        GrowNative(ref nativeRotation, newCapacity);
        GrowNative(ref nativeCurrentDirection, newCapacity);
        GrowNative(ref nativeMoveDirection, newCapacity);
        GrowNative(ref nativeDesiredMoveDirection, newCapacity);
        Array.Resize(ref Velocity, newCapacity);
        GrowNative(ref nativeAge, newCapacity);
        GrowNative(ref nativeOrganicCStore, newCapacity);
        Array.Resize(ref SpeedFactor, newCapacity);
        Array.Resize(ref AttackCooldown, newCapacity);
        Array.Resize(ref FearCooldown, newCapacity);
        Array.Resize(ref Alive, newCapacity);
        GrowNative(ref nativeGeodesicCellIndex, newCapacity);
        GrowNative(ref nativeMaxLifespan, newCapacity);
        GrowNative(ref nativeBiomassTarget, newCapacity);
        GrowNative(ref nativeMetabolism, newCapacity);
        GrowNative(ref nativeLocomotion, newCapacity);
        GrowNative(ref nativeOptimalTempMin, newCapacity);
        GrowNative(ref nativeOptimalTempMax, newCapacity);
        GrowNative(ref nativeLethalTempMargin, newCapacity);
        Array.Resize(ref StarveCo2Seconds, newCapacity);
        Array.Resize(ref StarveH2sSeconds, newCapacity);
        Array.Resize(ref StarveH2Seconds, newCapacity);
        Array.Resize(ref StarveLightSeconds, newCapacity);
        Array.Resize(ref StarveOrganicCFoodSeconds, newCapacity);
        Array.Resize(ref StarveO2Seconds, newCapacity);
        Array.Resize(ref StarveCh4Seconds, newCapacity);
        Array.Resize(ref StarveStoredCSeconds, newCapacity);
        Array.Resize(ref O2ToxicSeconds, newCapacity);
        Array.Resize(ref O2ComfortMax, newCapacity);
        Array.Resize(ref O2StressMax, newCapacity);
        Array.Resize(ref LastHabitatValue, newCapacity);
        Array.Resize(ref TumbleProbability, newCapacity);
        Array.Resize(ref NextSenseTime, newCapacity);
        GrowNative(ref nativeMovementSeed, newCapacity);
        GrowNative(ref nativePassiveMovementSequence, newCapacity);
        GrowNative(ref nativePassiveDriftDirection, newCapacity);
        GrowNative(ref nativePassiveDriftTangent, newCapacity);
        GrowNative(ref nativePassiveWanderRate, newCapacity);
        GrowNative(ref nativePassiveTargetWanderRate, newCapacity);
        GrowNative(ref nativeNextPassiveWanderUpdateTime, newCapacity);
        GrowNative(ref preciseWander, newCapacity);
        GrowNative(ref nativePassiveWanderSequence, newCapacity);
        GrowNative(ref nativeNextPassiveVerticalDriftTime, newCapacity);
        GrowNative(ref preciseVertical, newCapacity);
        GrowNative(ref nativePassiveVisualRadius, newCapacity);
        GrowNative(ref nativeActiveMovement, newCapacity);
        Array.Resize(ref Size, newCapacity);
        GrowNative(ref nativeVisualGrowth, newCapacity);
        GrowNative(ref nativeColor, newCapacity);
        GrowNative(ref nativeCurrentOceanLayerIndex, newCapacity);
        GrowNative(ref nativePreferredOceanLayerIndex, newCapacity);
        }
    }
}
