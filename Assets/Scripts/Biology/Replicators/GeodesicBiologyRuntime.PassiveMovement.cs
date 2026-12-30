using System;
using System.Diagnostics;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using UnityEngine;
using static GeodesicPerformanceMarkers;

internal enum PassiveMovementExecutionMode
{
    ReferenceManaged,
    StagedManaged,
    BurstSequential,
    BurstParallel
}

internal struct PassiveMovementOptions
{
    internal const PassiveMovementExecutionMode DefaultMode = PassiveMovementExecutionMode.BurstParallel;
    internal const int DefaultBatchSize = 64;
    internal const int MaximumBatchSize = 1024;
    internal PassiveMovementExecutionMode Mode;
    internal int BatchSize, MinimumNativeCount;

    internal static PassiveMovementOptions Default => new PassiveMovementOptions
    {
        Mode = DefaultMode, BatchSize = DefaultBatchSize, MinimumNativeCount = 0
    };

    internal PassiveMovementOptions Normalized() => new PassiveMovementOptions
    {
        Mode = (uint)Mode <= (uint)PassiveMovementExecutionMode.BurstParallel
            ? Mode : DefaultMode,
        BatchSize = BatchSize <= 0 ? DefaultBatchSize : Mathf.Min(BatchSize, MaximumBatchSize),
        MinimumNativeCount = Mathf.Max(0, MinimumNativeCount)
    };
}

public sealed partial class GeodesicBiologyRuntime
{
    internal struct PassiveHorizontalWork
    {
        internal long DueInputs, ProcessedInputs;
        internal long ReferenceBatches, StagedBatches, BurstSequentialBatches, BurstParallelBatches;
        internal long ReferenceFallbackBatches, StagedFallbackBatches;
        internal long Searches, NeighborVisits, Crossings, CoastRejections, LayerRemaps;

        internal void AddSince(in PassiveHorizontalWork current, in PassiveHorizontalWork previous)
        {
            DueInputs += Math.Max(0L, current.DueInputs - previous.DueInputs);
            ProcessedInputs += Math.Max(0L, current.ProcessedInputs - previous.ProcessedInputs);
            ReferenceBatches += Math.Max(0L, current.ReferenceBatches - previous.ReferenceBatches);
            StagedBatches += Math.Max(0L, current.StagedBatches - previous.StagedBatches);
            BurstSequentialBatches += Math.Max(0L, current.BurstSequentialBatches - previous.BurstSequentialBatches);
            BurstParallelBatches += Math.Max(0L, current.BurstParallelBatches - previous.BurstParallelBatches);
            ReferenceFallbackBatches += Math.Max(0L, current.ReferenceFallbackBatches - previous.ReferenceFallbackBatches);
            StagedFallbackBatches += Math.Max(0L, current.StagedFallbackBatches - previous.StagedFallbackBatches);
            Searches += Math.Max(0L, current.Searches - previous.Searches);
            NeighborVisits += Math.Max(0L, current.NeighborVisits - previous.NeighborVisits);
            Crossings += Math.Max(0L, current.Crossings - previous.Crossings);
            CoastRejections += Math.Max(0L, current.CoastRejections - previous.CoastRejections);
            LayerRemaps += Math.Max(0L, current.LayerRemaps - previous.LayerRemaps);
        }
    }

    internal struct PassiveHorizontalInput
    {
        internal Vector3 Direction, Tangent;
        internal float WanderRate, TargetWanderRate;
        internal int Cell, Layer;
    }

    internal struct PassiveHorizontalOutput
    {
        internal Vector3 Direction, Tangent;
        internal float WanderRate;
        internal int Cell, Layer, Searches, NeighborVisits, Crossings, LayerRemaps;
        // A coastline rejection ends a substep, so at most eight can be returned.
        internal byte CoastRejections;
        internal byte ExecutedWithBurst;
    }

    internal static int PassiveInputStride => UnsafeUtility.SizeOf<PassiveHorizontalInput>();
    internal static int PassiveOutputStride => UnsafeUtility.SizeOf<PassiveHorizontalOutput>();
    internal static bool PassiveBurstAvailable => BurstCompiler.IsEnabled;

    internal PassiveMovementOptions PassiveMovement { get; private set; } = PassiveMovementOptions.Default;
    internal int PassiveStagingCapacity => passiveInputs.IsCreated ? passiveInputs.Length : 0;
    internal long PassiveNativeStagingBytes => (long)PassiveStagingCapacity * (PassiveInputStride + PassiveOutputStride);
    internal long PassiveSlotMapBytes => (long)passiveSlots.Length * sizeof(int);
    internal long PassiveWorldMirrorBytes => passiveCenters.IsCreated
        ? (long)passiveCenters.Length * UnsafeUtility.SizeOf<Vector3>()
            + (long)passiveNeighbors.Length * sizeof(int) + passiveNeighborCounts.Length + passiveLayerCounts.Length
            + (long)layerCenters.Length * 3 * sizeof(float)
        : 0L;
    internal double PassiveWorldSetupMilliseconds { get; private set; }
    internal double? PassiveFirstNativeDispatchMilliseconds { get; private set; }

    internal struct PassiveMovementCapture
    {
        internal PassiveMovementOptions Options;
        internal int Capacity;
        internal long NativeStagingBytes, SlotMapBytes, WorldMirrorBytes;
        internal double WorldSetupMs;
        internal double? FirstNativeDispatchMs;
    }

    internal PassiveMovementCapture PassiveCapture => new PassiveMovementCapture
    {
        Options = PassiveMovement, Capacity = PassiveStagingCapacity,
        NativeStagingBytes = PassiveNativeStagingBytes, SlotMapBytes = PassiveSlotMapBytes,
        WorldMirrorBytes = PassiveWorldMirrorBytes, WorldSetupMs = PassiveWorldSetupMilliseconds,
        FirstNativeDispatchMs = PassiveFirstNativeDispatchMilliseconds
    };

    private NativeArray<PassiveHorizontalInput> passiveInputs;
    private NativeArray<PassiveHorizontalOutput> passiveOutputs;
    private int[] passiveSlots = Array.Empty<int>();
    private NativeArray<Vector3> passiveCenters;
    private NativeArray<int> passiveNeighbors;
    private NativeArray<byte> passiveNeighborCounts, passiveLayerCounts;
    private GeodesicOceanLayerGrid passiveMirrorGrid;
    private GeodesicGridTopology passiveMirrorTopology;
    private JobHandle passiveJobHandle;

    internal void SetPassiveMovementOptions(PassiveMovementOptions options)
    {
        var normalized = options.Normalized();
        if (normalized.Mode != PassiveMovement.Mode)
        {
            PassiveFirstNativeDispatchMilliseconds = null;
            if (normalized.Mode == PassiveMovementExecutionMode.ReferenceManaged)
                ReleasePassiveMovementStorage();
        }
        PassiveMovement = normalized;
    }

    private bool TryRunStagedPassiveHorizontal(float elapsed, int passiveCount, ReplicatorPopulationState state,
        Matrix4x4 worldToLocal, double now, bool precise)
    {
        var mode = PassiveMovement.Mode;
        if (mode == PassiveMovementExecutionMode.ReferenceManaged) return false;
        bool nativeRequested = mode == PassiveMovementExecutionMode.BurstSequential
            || mode == PassiveMovementExecutionMode.BurstParallel;
        if (nativeRequested && (passiveCount < PassiveMovement.MinimumNativeCount || !PassiveBurstAvailable))
        {
            movementPerformance.PassiveHorizontal.ReferenceFallbackBatches++;
            return false;
        }

        // This scope includes wander refresh when it shares the staging loop.
        using var kinematicsProfile = MovementKinematics.Auto();
        bool detailed = DetailedPerformanceEnabled;
        int count = 0;
#if UNITY_ASSERTIONS
        int originalCount = state.Count;
        uint originalVersion = state.StructuralVersion;
        var originalDirections = state.NativePassiveDriftDirection;
#endif
        PassiveHorizontalJob job;
        using (PassivePrepare.Measure(detailed))
        {
            EnsurePassiveWorldMirror();
            EnsurePassiveStagingCapacity(passiveCount);
            for (int i = 0; i < state.Count; i++)
            {
                if (state.Locomotion[i] != LocomotionType.PassiveDrift) continue;
                RefreshPassiveWander(i, state, now, precise);
                EnsurePassiveKinematicState(i, state, worldToLocal);
                passiveSlots[count] = i;
                passiveInputs[count++] = new PassiveHorizontalInput
                {
                    Direction = state.PassiveDriftDirection[i], Tangent = state.PassiveDriftTangent[i],
                    WanderRate = state.PassiveWanderRate[i], TargetWanderRate = state.PassiveTargetWanderRate[i],
                    Cell = state.GeodesicCellIndex[i], Layer = state.CurrentOceanLayerIndex[i]
                };
            }
            int substeps = Mathf.Clamp(Mathf.CeilToInt(elapsed / PassiveKinematicsIntervalSeconds), 1, MaximumKinematicCatchUpSteps);
            job = new PassiveHorizontalJob
            {
                Inputs = passiveInputs, Outputs = passiveOutputs,
                Centers = passiveCenters, Neighbors = passiveNeighbors,
                NeighborCounts = passiveNeighborCounts, LayerCounts = passiveLayerCounts,
                Elapsed = elapsed, IntegrationDt = elapsed / substeps, Substeps = substeps,
                ProjectionEpsilon = Mathf.Epsilon, CountDetailedWork = detailed
            };
        }
        UnityEngine.Assertions.Assert.AreEqual(passiveCount, count);

        bool tryBurst = nativeRequested && PassiveBurstAvailable;
        bool firstDispatch = tryBurst && !PassiveFirstNativeDispatchMilliseconds.HasValue;
        long start = firstDispatch ? Stopwatch.GetTimestamp() : 0L;
        using (PassiveDispatch.Measure(detailed))
        {
            if (!tryBurst)
            {
                for (int i = 0; i < count; i++) job.Execute(i);
            }
            else if (mode == PassiveMovementExecutionMode.BurstSequential)
                job.Run(count);
            else
                passiveJobHandle = job.ScheduleParallel(count, PassiveMovement.BatchSize, default(JobHandle));
        }
        if (tryBurst && mode == PassiveMovementExecutionMode.BurstParallel)
        {
            using (PassiveWait.Measure(detailed)) CompletePassiveJob();
        }
        if (firstDispatch) PassiveFirstNativeDispatchMilliseconds = ElapsedMilliseconds(start);

        // All indices share the same Execute entry point for this dispatch. Its
        // compiled-only proof distinguishes a managed Jobs fallback from Burst.
        bool executedWithBurst = tryBurst && passiveOutputs[0].ExecutedWithBurst != 0;
        if (executedWithBurst && mode == PassiveMovementExecutionMode.BurstParallel)
            movementPerformance.PassiveHorizontal.BurstParallelBatches++;
        else if (executedWithBurst)
            movementPerformance.PassiveHorizontal.BurstSequentialBatches++;
        else
        {
            movementPerformance.PassiveHorizontal.StagedBatches++;
            if (nativeRequested) movementPerformance.PassiveHorizontal.StagedFallbackBatches++;
        }

#if UNITY_ASSERTIONS
        // Repairs cannot change slot ownership. The population tracks all structural
        // operations and a direction-column identity also guards storage replacement.
        UnityEngine.Assertions.Assert.AreEqual(originalCount, state.Count);
        UnityEngine.Assertions.Assert.AreEqual(originalVersion, state.StructuralVersion);
        UnityEngine.Assertions.Assert.IsTrue(originalDirections.Equals(state.NativePassiveDriftDirection));
#endif
        using (PassiveApply.Measure(detailed))
        {
            for (int input = 0; input < count; input++)
            {
                int slot = passiveSlots[input];
                var result = passiveOutputs[input];
                state.PassiveDriftDirection[slot] = result.Direction;
                state.PassiveDriftTangent[slot] = result.Tangent;
                state.PassiveWanderRate[slot] = result.WanderRate;
                if (EcologyObserver != null && state.Metabolism[slot] == MetabolismType.Hydrogenotrophy)
                    ObservePassiveArrival(state.GeodesicCellIndex[slot], state.CurrentOceanLayerIndex[slot], result.Cell, result.Layer, vertical: false);
                state.GeodesicCellIndex[slot] = result.Cell;
                state.CurrentOceanLayerIndex[slot] = result.Layer;
                horizontalBoundaryCrossings += result.Crossings;
                landBoundaryRejections += result.CoastRejections;
                invalidLayerCorrections += result.LayerRemaps;
                if (detailed)
                {
                    ref var work = ref movementPerformance.PassiveHorizontal;
                    work.Searches += result.Searches;
                    work.NeighborVisits += result.NeighborVisits;
                    work.Crossings += result.Crossings;
                    work.CoastRejections += result.CoastRejections;
                    work.LayerRemaps += result.LayerRemaps;
                }
            }
        }
        movementUpdates += count;
        continuousKinematicUpdates += count;
        movementPerformance.PassiveHorizontal.ProcessedInputs += count;
        return true;
    }

    private void EnsurePassiveWorldMirror()
    {
        var topology = grid.SourceTopology;
        if (ReferenceEquals(passiveMirrorGrid, grid) && ReferenceEquals(passiveMirrorTopology, topology)) return;
        CompletePassiveJob();
        ReleasePassiveWorldMirror();
        long start = Stopwatch.GetTimestamp();
        try
        {
            passiveCenters = new NativeArray<Vector3>(topology.CellDirections, Allocator.Persistent);
            passiveNeighbors = new NativeArray<int>(topology.Neighbors6, Allocator.Persistent);
            passiveNeighborCounts = new NativeArray<byte>(topology.NeighborCounts, Allocator.Persistent);
            passiveLayerCounts = new NativeArray<byte>(grid.ActiveLayerCountByCell, Allocator.Persistent);
        }
        catch
        {
            ReleasePassiveWorldMirror();
            throw;
        }
        passiveMirrorGrid = grid;
        passiveMirrorTopology = topology;
        PassiveWorldSetupMilliseconds = ElapsedMilliseconds(start);
    }

    private void EnsurePassiveStagingCapacity(int required)
    {
        if (PassiveStagingCapacity >= required) return;
        CompletePassiveJob();
        ReleasePassiveStaging();
        int capacity = Mathf.NextPowerOfTwo(required);
        try
        {
            passiveSlots = new int[capacity];
            passiveInputs = new NativeArray<PassiveHorizontalInput>(capacity, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            passiveOutputs = new NativeArray<PassiveHorizontalOutput>(capacity, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
        }
        catch
        {
            ReleasePassiveStaging();
            throw;
        }
    }

    private static double ElapsedMilliseconds(long start) =>
        (Stopwatch.GetTimestamp() - start) * (1000d / Stopwatch.Frequency);

    private void CompletePassiveJob()
    {
        passiveJobHandle.Complete();
        passiveJobHandle = default;
    }

    internal void ReleasePassiveMovementStorage()
    {
        CompletePassiveJob();
        ReleaseMovementJobs();
        ReleasePassiveStaging();
        ReleasePassiveWorldMirror();
    }

    private void ReleasePassiveStaging()
    {
        DisposeNative(ref passiveInputs);
        DisposeNative(ref passiveOutputs);
        passiveSlots = Array.Empty<int>();
    }

    private void ReleasePassiveWorldMirror()
    {
        DisposeNative(ref layerCenters);
        DisposeNative(ref layerInner);
        DisposeNative(ref layerOuter);
        DisposeNative(ref passiveCenters);
        DisposeNative(ref passiveNeighbors);
        DisposeNative(ref passiveNeighborCounts);
        DisposeNative(ref passiveLayerCounts);
        passiveMirrorGrid = null;
        passiveMirrorTopology = null;
        PassiveWorldSetupMilliseconds = 0d;
    }

    private static void DisposeNative<T>(ref NativeArray<T> array) where T : struct
    {
        if (array.IsCreated) array.Dispose();
        array = default;
    }

    [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Strict, FloatPrecision = FloatPrecision.Standard)]
    internal struct PassiveHorizontalJob : IJobFor
    {
        [ReadOnly] internal NativeArray<PassiveHorizontalInput> Inputs;
        [WriteOnly] internal NativeArray<PassiveHorizontalOutput> Outputs;
        [ReadOnly] internal NativeArray<Vector3> Centers;
        [ReadOnly] internal NativeArray<int> Neighbors;
        [ReadOnly] internal NativeArray<byte> NeighborCounts, LayerCounts;
        internal float Elapsed, IntegrationDt, ProjectionEpsilon;
        internal int Substeps;
        internal bool CountDetailedWork;

        public void Execute(int index)
        {
            Outputs[index] = Integrate(Inputs[index]);
        }

        internal PassiveHorizontalOutput Integrate(PassiveHorizontalInput input)
        {
            var result = new PassiveHorizontalOutput
            {
                Direction = input.Direction, Tangent = input.Tangent,
                WanderRate = EvolveWanderRate(input.WanderRate, input.TargetWanderRate, Elapsed),
                Cell = input.Cell, Layer = input.Layer, ExecutedWithBurst = 1
            };
            MarkManagedExecution(ref result.ExecutedWithBurst);
            float turnAngle = Mathf.Clamp(result.WanderRate, -PassiveMaximumWanderRateRadiansPerSecond,
                PassiveMaximumWanderRateRadiansPerSecond) * IntegrationDt;
            float travelAngle = PassiveAngularSpeedRadiansPerSecond * IntegrationDt;
            for (int step = 0; step < Substeps; step++)
            {
                if (IntegrationDt > 0f)
                {
                    Vector3 side = Cross(result.Direction, result.Tangent);
                    result.Tangent = Normalize(result.Tangent + side * turnAngle);
                    result.Direction = Normalize(result.Direction + result.Tangent * travelAngle);
                    result.Tangent = Normalize(ProjectOnPlane(result.Tangent, result.Direction, ProjectionEpsilon));
                }
                Traverse(ref result);
            }
            return result;
        }

        [BurstDiscard]
        private static void MarkManagedExecution(ref byte executedWithBurst) => executedWithBurst = 0;

        private void Traverse(ref PassiveHorizontalOutput result)
        {
            for (int crossing = 0; crossing < MaximumBoundaryCrossingsPerStep; crossing++)
            {
                int cell = result.Cell;
                int candidate = FindNeighbor(cell, result.Direction, ref result);
                if (candidate < 0) break;
                int layers = LayerCounts[candidate];
                if (layers == 0)
                {
                    ReflectFromCoast(ref result.Direction, ref result.Tangent, Centers[cell], Centers[candidate]);
                    result.CoastRejections++;
                    break;
                }
                int mappedLayer = ResolveHorizontalTargetLayer(result.Layer, layers);
                if (mappedLayer != result.Layer) result.LayerRemaps++;
                result.Layer = mappedLayer;
                result.Cell = candidate;
                result.Crossings++;
            }
        }

        internal int FindNeighbor(int cell, Vector3 direction, ref PassiveHorizontalOutput result)
        {
            if (CountDetailedWork) result.Searches++;
            if ((uint)cell >= (uint)Centers.Length || (uint)cell >= (uint)NeighborCounts.Length) return -1;
            float best = Vector3.Dot(direction, Centers[cell]);
            int neighborCount = NeighborCounts[cell];
            if (CountDetailedWork) result.NeighborVisits += neighborCount;
            int candidate = -1;
            int offset = cell * 6;
            for (int slot = 0; slot < neighborCount; slot++)
            {
                int neighbor = Neighbors[offset + slot];
                if ((uint)neighbor >= (uint)Centers.Length) continue;
                float alignment = Vector3.Dot(direction, Centers[neighbor]);
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && ENABLE_MONO)
                // Windows Mono keeps the threshold addition in its wider evaluation type.
                // Keep that sum unrounded when the same comparison is compiled by Burst.
                if (alignment > (double)best + 1e-7f)
#else
                if (alignment > best + 1e-7f)
#endif
                {
                    best = alignment;
                    candidate = neighbor;
                }
            }
            return candidate;
        }

        private void ReflectFromCoast(ref Vector3 direction, ref Vector3 tangent, Vector3 ocean, Vector3 land)
        {
            Vector3 bisectorNormal = Normalize(land - ocean);
            float penetration = CoastDot(direction, bisectorNormal);
            if (penetration > 0f) direction = Normalize(direction - 2f * penetration * bisectorNormal);
            Vector3 boundaryNormal = ProjectOnPlane(bisectorNormal, direction, ProjectionEpsilon);
            if (boundaryNormal.sqrMagnitude > 1e-10f)
            {
                boundaryNormal = Normalize(boundaryNormal);
                tangent = Normalize(tangent - 2f * CoastDot(tangent, boundaryNormal) * boundaryNormal);
            }
            direction = Normalize(direction + ocean * 1e-7f);
            tangent = Normalize(ProjectCoastTangent(tangent, direction, ProjectionEpsilon));
        }

        internal static float CoastDot(Vector3 a, Vector3 b)
        {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && ENABLE_MONO)
            // Match the rounded Mono dot result before it scales the reflection normal.
            return (float)WideDot(a, b);
#else
            return Vector3.Dot(a, b);
#endif
        }

        internal static Vector3 ProjectCoastTangent(Vector3 tangent, Vector3 direction, float epsilon)
        {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && ENABLE_MONO)
            // The final coast alignment observes float dot results before the float quotient.
            double square = CoastDot(direction, direction);
            if (square < epsilon) return tangent;
            double scale = (float)(CoastDot(tangent, direction) / square);
            return new Vector3((float)(tangent.x - direction.x * scale), (float)(tangent.y - direction.y * scale),
                (float)(tangent.z - direction.z * scale));
#else
            return ProjectOnPlane(tangent, direction, epsilon);
#endif
        }

        internal static float EvolveWanderRate(float current, float target, float elapsed)
        {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && ENABLE_MONO)
            // Mathf.Lerp's subtract, multiply and add retain wider intermediates in Windows Mono.
            float response = Mathf.Clamp01(Mathf.Max(0f, elapsed) / PassiveWanderResponseSeconds);
            double clampedTarget = Mathf.Clamp(target, -PassiveMaximumWanderRateRadiansPerSecond,
                PassiveMaximumWanderRateRadiansPerSecond);
            return (float)(current + (clampedTarget - current) * response);
#else
            return EvolvePassiveWanderRate(current, target, elapsed);
#endif
        }

        internal static float Magnitude(Vector3 value)
        {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && ENABLE_MONO)
            return (float)Math.Sqrt(WideDot(value, value));
#else
            return value.magnitude;
#endif
        }

        internal static Vector3 Normalize(Vector3 value)
        {
            float magnitude = Magnitude(value);
            return magnitude > Vector3.kEpsilon
                ? new Vector3(value.x / magnitude, value.y / magnitude, value.z / magnitude) : default;
        }

        internal static Vector3 Cross(Vector3 a, Vector3 b)
        {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && ENABLE_MONO)
            // Unity's Mono path rounds at the component store, after subtracting the two products.
            return new Vector3((float)((double)a.y * b.z - (double)a.z * b.y),
                (float)((double)a.z * b.x - (double)a.x * b.z),
                (float)((double)a.x * b.y - (double)a.y * b.x));
#else
            return Vector3.Cross(a, b);
#endif
        }

        internal static Vector3 ProjectOnPlane(Vector3 vector, Vector3 normal, float epsilon)
        {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && ENABLE_MONO)
            // Keep the dot sums wide, then round the quotient before using it in the component expressions.
            double square = WideDot(normal, normal);
            if (square < epsilon) return vector;
            double scale = (float)(WideDot(vector, normal) / square);
            return new Vector3((float)(vector.x - normal.x * scale), (float)(vector.y - normal.y * scale),
                (float)(vector.z - normal.z * scale));
#else
            float square = Vector3.Dot(normal, normal);
            if (square < epsilon) return vector;
            float scale = Vector3.Dot(vector, normal) / square;
            // Unity stores each component after the subtraction. A temporary scaled
            // Vector3 would round its components before subtracting them.
            return new Vector3(vector.x - normal.x * scale, vector.y - normal.y * scale,
                vector.z - normal.z * scale);
#endif
        }

#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && ENABLE_MONO)
        private static double WideDot(Vector3 a, Vector3 b) =>
            (double)a.x * b.x + (double)a.y * b.y + (double)a.z * b.z;
#endif
    }
}
