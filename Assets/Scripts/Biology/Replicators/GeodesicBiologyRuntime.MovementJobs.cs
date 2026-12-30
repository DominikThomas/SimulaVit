using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Profiling;
using UnityEngine;

public sealed partial class GeodesicBiologyRuntime
{
    internal int MovementParallelMinimumCount { get; set; } = int.MaxValue;
    internal long ParallelActiveSteps { get; private set; }
    private static readonly ProfilerMarker MovementSetup = new ProfilerMarker("GeodesicBiology.Movement.Setup");
    private static readonly ProfilerMarker MovementDispatch = new ProfilerMarker("GeodesicBiology.Movement.Slots");
    private static readonly ProfilerMarker MovementApply = new ProfilerMarker("GeodesicBiology.Movement.Apply");
    private static readonly ProfilerMarker ActivePrepare = new ProfilerMarker("GeodesicBiology.Movement.ActivePrepare");
    private static readonly ProfilerMarker ActiveDispatch = new ProfilerMarker("GeodesicBiology.Movement.ActiveSlots");
    private NativeArray<float> layerCenters, layerInner, layerOuter;
    private NativeArray<MovementBlock> movementBlocks;
    private NativeArray<int> movementEvents, activeSlots;
    private NativeArray<SwimStep> swimSteps;
    private NativeArray<SwimBlock> swimBlocks;

    private bool CanRunMovementJobs(ReplicatorPopulationState state)
    {
#if UNITY_EDITOR
        if (DiagnosticSteeringObservationOverride != null) return false;
#endif
        return state.Count >= MovementParallelMinimumCount && state.Count > 0 && grid != null
            && PassiveMovement.Mode == PassiveMovementExecutionMode.BurstParallel
            && PassiveMovement.MinimumNativeCount == 0 && PassiveBurstAvailable
            && PassiveRadialPoseMode == PassiveRadialPoseExecutionMode.OptimizedManaged
            && !DetailedPerformanceEnabled && EcologyObserver == null
            && !ObserveActiveMovementDiagnostics() && !locomotionSettings.detailedTaxisDiagnostics;
    }

    private void ReleaseMovementJobs()
    {
        DisposeNative(ref movementBlocks);
        DisposeNative(ref movementEvents);
        DisposeNative(ref activeSlots);
        DisposeNative(ref swimSteps);
        DisposeNative(ref swimBlocks);
        ParallelActiveSteps = 0;
    }

    private struct MovementBlock
    {
        internal int Passive, Anchored, Amoeboid, Flagellar, Events, Repairs;
        internal int Refreshes, Crossings, Coast, Remaps, Vertical;
        internal byte Burst;
    }

    // One writer per slot. The only cross-slot data emitted is a block summary and a
    // disjoint slice of indices for active sensing or exceptional kinematic repair.
    [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Strict, FloatPrecision = FloatPrecision.Standard)]
    private struct MovementJob : IJobParallelFor
    {
        [ReadOnly] internal NativeArray<Vector3> Centers;
        [ReadOnly] internal NativeArray<int> Neighbors;
        [ReadOnly] internal NativeArray<byte> NeighborCounts, Layers;
        [ReadOnly] internal NativeArray<float> LayerCenters, Seeds;
        [WriteOnly] internal NativeArray<MovementBlock> Blocks;
        [NativeDisableParallelForRestriction] internal NativeArray<int> Events, Cells, Layer, Preferred;
        [NativeDisableParallelForRestriction] internal NativeArray<LocomotionType> Modes;
        [NativeDisableParallelForRestriction] internal NativeArray<GeodesicActiveMovementState> Active;
        [NativeDisableParallelForRestriction] internal NativeArray<Vector3> Directions, Tangents, Positions;
        [NativeDisableParallelForRestriction] internal NativeArray<float> Rates, Targets, Radii, WanderTime, VerticalTime;
        [NativeDisableParallelForRestriction] internal NativeArray<double> WanderDeadline, VerticalDeadline;
        [NativeDisableParallelForRestriction] internal NativeArray<uint> WanderSequence, VerticalSequence;
        internal Matrix4x4 LocalToWorld;
        internal int Count, Batch, Stride, Substeps;
        internal float Delta, Elapsed, IntegrationDt, RadialDelta, Epsilon;
        internal double Now;
        internal bool Precise;

        public void Execute(int block)
        {
            int start = block * Batch;
            int end = Mathf.Min(start + Batch, Count);
            var work = new MovementBlock { Burst = 1 };
            CheckBurst(ref work.Burst);
            for (int i = start; i < end; i++)
            {
                var mode = Modes[i];
                if ((uint)mode > (uint)LocomotionType.Anchored)
                {
                    Modes[i] = mode = LocomotionType.PassiveDrift;
                    Active[i] = default;
                    work.Repairs++;
                }
                if (mode == LocomotionType.Anchored) { work.Anchored++; continue; }
                if (mode != LocomotionType.PassiveDrift)
                {
                    if (mode == LocomotionType.Amoeboid) work.Amoeboid++;
                    else work.Flagellar++;
                    var active = Active[i];
                    active.pendingSeconds = SafeMovementValue(active.pendingSeconds, 0f, 0f, 60f) + Delta;
                    Active[i] = active;
                    if (Elapsed > 0f) Events[start + work.Events++] = i;
                    continue;
                }

                work.Passive++;
                if (!IsPassiveRadialPoseValid(Directions[i], Tangents[i], Radii[i]))
                {
                    Events[start + work.Events++] = ~i;
                    continue;
                }
                MovePassive(i, ref work);
            }
            Blocks[block] = work;
        }

        [BurstDiscard]
        private static void CheckBurst(ref byte burst) => burst = 0;

        internal void MovePassive(int i, ref MovementBlock work)
        {
            int cell = Cells[i], layer = Layer[i];
            if ((uint)cell >= (uint)Layers.Length || (uint)layer >= (uint)Layers[cell]) return;
            double wander = Precise ? WanderDeadline[i] : WanderTime[i];
            if (!(wander > Now))
            {
                uint seed = MovementSeedBits(Seeds[i]), sequence = WanderSequence[i];
                float target = Targets[i];
                int limit = 4;
                if (!(wander > 0d)) { wander = Now; limit++; }
                for (int k = 0; k < limit && Now >= wander; k++)
                {
                    float interval = SampleWanderInterval(ref target, seed, ref sequence);
                    wander = Precise ? wander + interval : (float)wander + interval;
                    work.Refreshes++;
                }
                Targets[i] = target;
                WanderSequence[i] = sequence;
                if (Precise) WanderDeadline[i] = wander;
                else WanderTime[i] = (float)wander;
            }

            Vector3 direction = Directions[i];
            if (Elapsed > 0f)
            {
                var kernel = new PassiveHorizontalJob
                {
                    Centers = Centers, Neighbors = Neighbors, NeighborCounts = NeighborCounts, LayerCounts = Layers,
                    Elapsed = Elapsed, Substeps = Substeps, IntegrationDt = IntegrationDt, ProjectionEpsilon = Epsilon
                };
                var result = kernel.Integrate(new PassiveHorizontalInput
                {
                    Direction = direction, Tangent = Tangents[i], WanderRate = Rates[i], TargetWanderRate = Targets[i],
                    Cell = cell, Layer = layer
                });
                Directions[i] = direction = result.Direction;
                Tangents[i] = result.Tangent;
                Rates[i] = result.WanderRate;
                Cells[i] = cell = result.Cell;
                layer = result.Layer;
                work.Crossings += result.Crossings;
                work.Coast += result.CoastRejections;
                work.Remaps += result.LayerRemaps;
            }

            Preferred[i] = layer;
            double deadline = Precise ? VerticalDeadline[i] : VerticalTime[i];
            if (!(deadline > Now))
            {
                uint seed = MovementSeedBits(Seeds[i]), sequence = VerticalSequence[i];
                if (!(deadline > 0d))
                {
                    float interval = SampleVerticalInterval(seed, sequence++);
                    deadline = Precise ? Now + interval : (float)Now + interval;
                }
                for (int k = 0; k < 4 && Now >= deadline; k++)
                {
                    int sign = (Hash(seed, sequence++) & 1u) == 0u ? -1 : 1;
                    int next = ResolveAdjacentVerticalLayer(layer, sign, Layers[cell]);
                    if (next != layer) { work.Vertical++; layer = next; }
                    float interval = SampleVerticalInterval(seed, sequence++);
                    deadline = Precise ? deadline + interval : (float)deadline + interval;
                }
                VerticalSequence[i] = sequence;
                if (Precise) VerticalDeadline[i] = deadline;
                else VerticalTime[i] = (float)deadline;
            }
            Layer[i] = layer;
            float radius = Radii[i], targetRadius = LayerCenters[cell * Stride + layer];
            if (!(radius > 0f)) radius = targetRadius;
            if (radius != targetRadius) radius = Mathf.MoveTowards(radius, targetRadius, RadialDelta);
            Radii[i] = radius;
            Positions[i] = TransformPoint(LocalToWorld, direction * radius);
        }

        private static Vector3 TransformPoint(Matrix4x4 m, Vector3 v)
        {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && ENABLE_MONO)
            // Matrix4x4.MultiplyPoint3x4 rounds once per component on Windows Mono.
            return new Vector3(
                (float)((double)m.m00 * v.x + (double)m.m01 * v.y + (double)m.m02 * v.z + m.m03),
                (float)((double)m.m10 * v.x + (double)m.m11 * v.y + (double)m.m12 * v.z + m.m13),
                (float)((double)m.m20 * v.x + (double)m.m21 * v.y + (double)m.m22 * v.z + m.m23));
#else
            return m.MultiplyPoint3x4(v);
#endif
        }
    }

    private void RunMovementJobs(float dt, float elapsed, List<Replicator> agents, ReplicatorPopulationState state,
        Matrix4x4 worldToLocal, Matrix4x4 localToWorld, double now, bool precise)
    {
        int count = state.Count, batch = PassiveMovement.BatchSize;
        int blocks = (count + batch - 1) / batch;
        MovementJob job;
        using (MovementSetup.Auto())
        {
            EnsurePassiveWorldMirror();
            if (!layerCenters.IsCreated)
            {
                layerCenters = new NativeArray<float>(grid.LayerCenterRadius, Allocator.Persistent);
                layerInner = new NativeArray<float>(grid.LayerInnerRadius, Allocator.Persistent);
                layerOuter = new NativeArray<float>(grid.LayerOuterRadius, Allocator.Persistent);
            }
            if (movementEvents.Length < count || movementBlocks.Length < blocks)
            {
                DisposeNative(ref movementEvents);
                DisposeNative(ref movementBlocks);
                DisposeNative(ref activeSlots);
                int capacity = Mathf.NextPowerOfTwo(count);
                movementEvents = new NativeArray<int>(capacity, Allocator.Persistent);
                activeSlots = new NativeArray<int>(capacity, Allocator.Persistent);
                movementBlocks = new NativeArray<MovementBlock>(Mathf.NextPowerOfTwo(blocks), Allocator.Persistent);
            }
            int steps = Mathf.Clamp(Mathf.CeilToInt(elapsed / PassiveKinematicsIntervalSeconds), 1, MaximumKinematicCatchUpSteps);
            job = new MovementJob
            {
                Centers = passiveCenters, Neighbors = passiveNeighbors, NeighborCounts = passiveNeighborCounts,
                Layers = passiveLayerCounts, LayerCenters = layerCenters, Seeds = state.NativeMovementSeed,
                Blocks = movementBlocks, Events = movementEvents, Cells = state.NativeGeodesicCellIndex,
                Layer = state.NativeCurrentOceanLayerIndex, Preferred = state.NativePreferredOceanLayerIndex,
                Modes = state.NativeLocomotion, Active = state.NativeActiveMovement,
                Directions = state.NativePassiveDriftDirection, Tangents = state.NativePassiveDriftTangent,
                Positions = state.NativePosition, Rates = state.NativePassiveWanderRate, Targets = state.NativePassiveTargetWanderRate,
                Radii = state.NativePassiveVisualRadius, WanderTime = state.NativeNextPassiveWanderUpdateTime,
                VerticalTime = state.NativeNextPassiveVerticalDriftTime, WanderDeadline = state.NativeWanderDeadline,
                VerticalDeadline = state.NativeVerticalDeadline, WanderSequence = state.NativePassiveWanderSequence,
                VerticalSequence = state.NativePassiveMovementSequence, LocalToWorld = localToWorld, Count = count,
                Batch = batch, Stride = grid.MaximumLayerCount, Delta = dt, Elapsed = elapsed, Substeps = steps,
                IntegrationDt = elapsed / steps, RadialDelta = Mathf.Max(.01f, grid.MaximumOceanDepth) * dt * 2f,
                Epsilon = Mathf.Epsilon, Now = now, Precise = precise
            };
        }
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        using (MovementDispatch.Auto()) job.Schedule(blocks, 1).Complete();
        PassiveFirstNativeDispatchMilliseconds ??= ElapsedMilliseconds(started);
        int activeCount = 0, passive = 0;
        using (MovementApply.Auto())
        {
            for (int block = 0; block < blocks; block++)
            {
                var work = movementBlocks[block];
                int start = block * batch;
                for (int k = start; k < start + work.Events; k++)
                {
                    int slot = movementEvents[k];
                    if (slot >= 0) activeSlots[activeCount++] = slot;
                    else
                    {
                        EnsurePassiveKinematicState(~slot, state, worldToLocal);
                        job.MovePassive(~slot, ref work);
                    }
                }
                passive += work.Passive;
                movementPerformance.AmoeboidSteps += work.Amoeboid;
                movementPerformance.FlagellarSteps += work.Flagellar;
                movementPerformance.AnchoredSteps += work.Anchored;
                inheritanceCorrections += work.Repairs;
                horizontalBoundaryCrossings += work.Crossings;
                landBoundaryRejections += work.Coast;
                invalidLayerCorrections += work.Remaps;
                wanderStateRefreshes += work.Refreshes;
                verticalTransitions += work.Vertical;
            }
            movementPerformance.PassiveSteps += passive;
            if (elapsed > 0f && passive > 0)
            {
                movementUpdates += passive;
                continuousKinematicUpdates += passive;
                ref var horizontal = ref movementPerformance.PassiveHorizontal;
                horizontal.DueInputs += passive;
                horizontal.ProcessedInputs += passive;
                if (movementBlocks[0].Burst != 0) horizontal.BurstParallelBatches++;
                else { horizontal.StagedBatches++; horizontal.StagedFallbackBatches++; }
            }
        }
        if (activeCount > 0)
            using (ActiveMovementMarker.Auto())
                RunActiveMovement(elapsed, agents, state, worldToLocal, localToWorld, activeCount);
    }

    private struct SwimStep
    {
        internal int Slot;
        internal float Speed, Dt, Remaining;
    }

    private struct SwimBlock
    {
        internal int Corrections, Limited, Searches, Visits, Crossings, Coast, Depth, Transitions, Blocked, Arrivals;
    }

    private struct SwimControls
    {
        internal GeodesicLocomotionSettings Settings;
        internal float FlagellarTurn, AmoeboidTurn, AmoeboidRunNoiseStrength, AmoeboidTurnAngleMax;
    }

    private SwimControls GetSwimControls() => new SwimControls
    {
        Settings = locomotionSettings, FlagellarTurn = flagellarTurn, AmoeboidTurn = amoeboidTurn,
        AmoeboidRunNoiseStrength = steeringSettings.AmoeboidRunNoiseStrength,
        AmoeboidTurnAngleMax = steeringSettings.AmoeboidTurnAngleMax
    };

    private static float Propel(ref GeodesicActiveMovementState active, ref Vector3 direction, ref Vector3 tangent,
        ref float energy, LocomotionType type, float speed, float stepDt, float elapsed, float remaining,
        float age, float seed, in SwimControls controls, ref SwimBlock work, out float effortDt, out float effortShare)
    {
        float rate = type == LocomotionType.Flagellum ? controls.Settings.flagellumEnergyPerSecond : controls.Settings.amoeboidEnergyPerSecond;
        bool hasPropulsion = speed > 0f || (active.verticalMoving && controls.Settings.verticalSpeedMetersPerSecond > 0f);
        if (!float.IsFinite(energy)) { work.Corrections++; energy = 0f; }
        float paid = hasPropulsion ? Mathf.Min(Mathf.Max(0f, energy), rate * stepDt) : 0f;
        effortDt = !hasPropulsion || energy <= 0f ? 0f : rate > 0f ? paid / rate : stepDt;
        if (hasPropulsion && effortDt + 1e-6f < stepDt) work.Limited++;
        energy -= paid;
        active.runSeconds += effortDt;
        effortShare = active.verticalMoving ? 0.70710678f : 1f;
        Vector3 desired = Vector3.ProjectOnPlane(active.desiredTangentLocal, direction);
        if (desired.sqrMagnitude < 1e-10f || !GeodesicBiologyDiagnostics.FinitePosition(desired))
        {
            desired = tangent;
            active.desiredTangentLocal = tangent;
            work.Corrections++;
        }
        float turnRate = type == LocomotionType.Flagellum ? controls.FlagellarTurn : controls.AmoeboidTurn;
        Vector3 unitDesired = desired.normalized;
        float desiredAngle = Mathf.Atan2(Vector3.Dot(direction, Vector3.Cross(tangent, unitDesired)),
            Mathf.Clamp(Vector3.Dot(tangent, unitDesired), -1f, 1f));
        float turn = Mathf.Clamp(desiredAngle, -turnRate * effortDt, turnRate * effortDt);
        tangent = (tangent * Mathf.Cos(turn) + Vector3.Cross(direction, tangent) * Mathf.Sin(turn)).normalized;
        if (type == LocomotionType.Amoeboid)
        {
            float noise = Mathf.Sin((age + seed * 100f + elapsed - remaining) * 2.7f);
            float angle = noise * SafeMovementValue(controls.AmoeboidRunNoiseStrength, 0.08f, 0f, 1f)
                * SafeMovementValue(controls.AmoeboidTurnAngleMax, 60f, 0f, 180f) * effortDt;
            tangent = Quaternion.AngleAxis(angle, direction) * tangent;
        }
        Vector3 before = direction;
        float travel = speed * effortDt * effortShare;
        direction = (before * Mathf.Cos(travel) + tangent * Mathf.Sin(travel)).normalized;
        tangent = Vector3.ProjectOnPlane(tangent, direction).normalized;
        return paid;
    }

    private const int SwimBatch = 32;

    // Use Unity worker jobs without Burst for the swimmer kernel. The scalar path's
    // Quaternion.AngleAxis and LookRotation use engine calls and affect replay.
    private struct SwimJob : IJobParallelFor
    {
        [ReadOnly] internal NativeArray<SwimStep> Steps;
        [ReadOnly] internal NativeArray<Vector3> Centers;
        [ReadOnly] internal NativeArray<int> Neighbors;
        [ReadOnly] internal NativeArray<byte> NeighborCounts, Layers;
        [ReadOnly] internal NativeArray<float> Inner, Outer, CenterRadius, Ages, Seeds;
        [ReadOnly] internal NativeArray<LocomotionType> Modes;
        [WriteOnly] internal NativeArray<SwimBlock> Blocks;
        // The queue contains each original slot at most once. Arrival indices are
        // compacted only within this block's own part of the scratch array.
        [NativeDisableParallelForRestriction] internal NativeArray<int> Cells, Layer, Preferred, Arrivals;
        [NativeDisableParallelForRestriction] internal NativeArray<Vector3> Directions, Tangents, Positions, Normals, Headings, Desired;
        [NativeDisableParallelForRestriction] internal NativeArray<Quaternion> Rotations;
        [NativeDisableParallelForRestriction] internal NativeArray<float> Energy, Radius;
        [NativeDisableParallelForRestriction] internal NativeArray<GeodesicActiveMovementState> Active;
        internal SwimControls Controls;
        internal int Count, Stride;
        internal Matrix4x4 World;
        internal float Elapsed, AmoeboidVerticalSpeed, FlagellarVerticalSpeed;
        internal double MetresPerUnit;

        public void Execute(int block)
        {
            var work = new SwimBlock();
            int start = block * SwimBatch;
            int end = Mathf.Min(start + SwimBatch, Count);
            var topology = new PassiveHorizontalJob
            {
                Centers = Centers, Neighbors = Neighbors, NeighborCounts = NeighborCounts, CountDetailedWork = true
            };
            for (int n = start; n < end; n++)
            {
                var step = Steps[n];
                int i = step.Slot;
                var active = Active[i];
                var type = Modes[i];
                var direction = Directions[i];
                var tangent = Tangents[i];
                float energy = Energy[i], radius = Radius[i];
                Propel(ref active, ref direction, ref tangent, ref energy, type, step.Speed, step.Dt,
                    Elapsed, step.Remaining, Ages[i], Seeds[i], Controls, ref work, out float effort, out float share);
                Energy[i] = energy;
                int cell = Cells[i], layer = Layer[i];
                var searches = new PassiveHorizontalOutput();
                for (int k = 0; k < MaximumBoundaryCrossingsPerStep; k++)
                {
                    int next = topology.FindNeighbor(cell, direction, ref searches);
                    if (next < 0) break;
                    int layers = Layers[next], node = next * Stride + layer;
                    if (layer >= layers || radius < Inner[node] || radius > Outer[node]
                        || (active.verticalMoving && (uint)active.verticalTargetLayer >= (uint)layers))
                    {
                        if (layers == 0) work.Coast++;
                        else work.Depth++;
                        ReflectFromLandBoundary(ref direction, ref tangent, Centers[cell], Centers[next]);
                        active.desiredTangentLocal = tangent;
                        break;
                    }
                    work.Crossings++;
                    if (active.cellCrossingsSinceSense < int.MaxValue) active.cellCrossingsSinceSense++;
                    cell = next;
                }
                work.Searches += searches.Searches;
                work.Visits += searches.NeighborVisits;
                active.desiredTangentLocal = Vector3.ProjectOnPlane(active.desiredTangentLocal, direction).normalized;
                bool arrival = false;
                if (active.verticalMoving && effort > 0f)
                {
                    int target = active.verticalTargetLayer;
                    if ((uint)target >= (uint)Layers[cell] || Mathf.Abs(target - layer) > 1)
                    {
                        active.verticalMoving = false;
                        work.Blocked++;
                        work.Corrections++;
                    }
                    else
                    {
                        int node = cell * Stride + layer;
                        float speed = type == LocomotionType.Flagellum ? FlagellarVerticalSpeed : AmoeboidVerticalSpeed;
                        float targetRadius = CenterRadius[cell * Stride + target];
                        float verticalEffort = effort * share;
                        radius = Mathf.MoveTowards(radius, targetRadius, (float)(speed * verticalEffort / MetresPerUnit));
                        if ((target > layer && radius <= Inner[node]) || (target < layer && radius >= Outer[node]))
                        {
                            layer = target;
                            work.Transitions++;
                        }
                        arrival = Mathf.Abs(radius - targetRadius) < 1e-7f;
                    }
                }
                active.pendingSeconds = Mathf.Max(0f, active.pendingSeconds - step.Dt);
                Active[i] = active;
                Directions[i] = direction;
                Tangents[i] = tangent;
                Cells[i] = cell;
                Layer[i] = Preferred[i] = layer;
                Radius[i] = radius;
                Vector3 normal = World.MultiplyVector(direction).normalized;
                Vector3 heading = World.MultiplyVector(tangent).normalized;
                Normals[i] = normal;
                Headings[i] = Desired[i] = heading;
                Rotations[i] = Quaternion.LookRotation(heading, normal);
                // Arrival senses the destination habitat with the previous world
                // position, exactly before the reference movement's pose write.
                if (arrival) Arrivals[start + work.Arrivals++] = i;
                else Positions[i] = World.MultiplyPoint3x4(direction * radius);
            }
            Blocks[block] = work;
        }
    }

    private void EnsureSwimCapacity(int count)
    {
        if (swimSteps.Length >= count) return;
        DisposeNative(ref swimSteps);
        DisposeNative(ref swimBlocks);
        int capacity = Mathf.NextPowerOfTwo(count);
        swimSteps = new NativeArray<SwimStep>(capacity, Allocator.Persistent);
        swimBlocks = new NativeArray<SwimBlock>((capacity + SwimBatch - 1) / SwimBatch, Allocator.Persistent);
    }

    private void RunSwimJobs(int count, float elapsed, ReplicatorPopulationState state, Matrix4x4 world)
    {
        int blocks = (count + SwimBatch - 1) / SwimBatch;
        using (ActiveDispatch.Auto())
            new SwimJob
            {
                Steps = swimSteps, Blocks = swimBlocks, Arrivals = movementEvents, Centers = passiveCenters,
                Neighbors = passiveNeighbors, NeighborCounts = passiveNeighborCounts, Layers = passiveLayerCounts,
                Inner = layerInner, Outer = layerOuter, CenterRadius = layerCenters, Ages = state.NativeAge,
                Seeds = state.NativeMovementSeed, Modes = state.NativeLocomotion, Cells = state.NativeGeodesicCellIndex,
                Layer = state.NativeCurrentOceanLayerIndex, Preferred = state.NativePreferredOceanLayerIndex,
                Directions = state.NativePassiveDriftDirection, Tangents = state.NativePassiveDriftTangent,
                Positions = state.NativePosition, Normals = state.NativeCurrentDirection, Headings = state.NativeMoveDirection,
                Desired = state.NativeDesiredMoveDirection, Rotations = state.NativeRotation, Energy = state.NativeEnergy,
                Radius = state.NativePassiveVisualRadius, Active = state.NativeActiveMovement, Controls = GetSwimControls(),
                Count = count, Stride = grid.MaximumLayerCount, World = world, Elapsed = elapsed,
                AmoeboidVerticalSpeed = locomotionSettings.verticalSpeedMetersPerSecond * amoeboidSpeed,
                FlagellarVerticalSpeed = locomotionSettings.verticalSpeedMetersPerSecond * flagellarSpeed,
                MetresPerUnit = grid.ToPhysicalDepthKm(1d) * 1000d
            }.Schedule(blocks, 1).Complete();
        using var apply = MovementApply.Auto();
        ParallelActiveSteps += count;
        movementPerformance.IntegrationSteps += count;
        movementUpdates += count;
        continuousKinematicUpdates += count;
        for (int b = 0; b < blocks; b++)
        {
            var work = swimBlocks[b];
            movementCorrections += work.Corrections;
            energyLimitedSteps += work.Limited;
            movementPerformance.BoundarySearches += work.Searches;
            movementPerformance.NeighborEvaluations += work.Visits;
            activeCellCrossings += work.Crossings;
            horizontalBoundaryCrossings += work.Crossings;
            landBoundaryRejections += work.Coast;
            depthBoundaryRejections += work.Depth;
            verticalBlocked += work.Blocked;
            activeLayerTransitions += work.Transitions;
            verticalTransitions += work.Transitions;
            for (int k = 0; k < work.Arrivals; k++)
            {
                int i = movementEvents[b * SwimBatch + k];
                RecordVerticalArrival(i, state);
                state.Position[i] = world.MultiplyPoint3x4(state.PassiveDriftDirection[i] * state.PassiveVisualRadius[i]);
            }
        }
    }
}
