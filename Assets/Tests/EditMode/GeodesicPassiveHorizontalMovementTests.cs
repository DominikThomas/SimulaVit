using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using Unity.Collections;
using UnityEngine;
using Runtime = GeodesicBiologyRuntime;
using static PassiveHorizontalEditModeAssertions;

public sealed class GeodesicPassiveHorizontalMovementTests
{
    [TestCase(-1, 0)]
    [TestCase(0, 0)]
    [TestCase(1, 2)]
    public void NeighborThresholdAndTieUseOriginalNeighborOrder(int ulps, int expected)
    {
        const float margin = 1e-7f;
        // Twice this best alignment is representable, so Mono and Burst see the same exact tie.
        const float boundary = 2f * margin;
        float candidate = BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(boundary) + ulps);
        var centers = new[] { new Vector3(margin, 0f, 0f), new Vector3(candidate, 0f, 0f), new Vector3(candidate, 0f, 0f) };
        Assert.That((double)Vector3.Dot(Vector3.right, centers[0]) + margin, Is.EqualTo((double)boundary));
        AssertFloatBits(Vector3.Dot(Vector3.right, centers[2]), candidate, "candidate alignment");
        var neighbors = NeighborTable(3);
        neighbors[0] = 2;
        neighbors[1] = 1;
        var counts = new byte[] { 2, 0, 0 };
        int reference = Runtime.FindCloserRealNeighbor(0, Vector3.right, centers, neighbors, counts);
        Assert.That(reference, Is.EqualTo(expected == 0 ? -1 : expected));
        var result = Execute(centers, neighbors, counts, new byte[] { 4, 1, 1 }, new Runtime.PassiveHorizontalInput
        {
            Direction = Vector3.right, Tangent = Vector3.up, Layer = 3
        });
        Assert.That(result.Cell, Is.EqualTo(expected));
        Assert.That(result.Layer, Is.EqualTo(expected == 0 ? 3 : 0));
        Assert.That(result.LayerRemaps, Is.EqualTo(expected == 0 ? 0 : 1));
        Assert.That(result.NeighborVisits, Is.EqualTo(2));
    }

    [Test]
    public void PlaneProjectionMatchesUnityBeforeNormalizing()
    {
        var vector = Vector3.right;
        var normal = new Vector3(7f, 1f, 0f);
        AssertVectorBits(Runtime.PassiveHorizontalJob.ProjectOnPlane(vector, normal, Mathf.Epsilon),
            Vector3.ProjectOnPlane(vector, normal), "Staged Managed, projection");
        AssertVectorBits(Runtime.PassiveHorizontalJob.ProjectOnPlane(vector, Vector3.zero, Mathf.Epsilon),
            vector, "Staged Managed, zero-normal projection");
    }

    [Test]
    public void OnlyThreeRealNeighborCrossingsAreAllowedPerSubstep()
    {
        var centers = new[] { Vector3.right * .1f, Vector3.right * .2f, Vector3.right * .3f,
            Vector3.right * .4f, Vector3.right * .5f };
        int[] neighbors = NeighborTable(centers.Length);
        for (int i = 0; i < centers.Length - 1; i++) neighbors[i * 6] = i + 1;
        var result = Execute(centers, neighbors, new byte[] { 1, 1, 1, 1, 0 }, new byte[] { 3, 3, 2, 1, 1 },
            new Runtime.PassiveHorizontalInput { Direction = Vector3.right, Tangent = Vector3.up, Layer = 2 });
        Assert.That(result.Cell, Is.EqualTo(3));
        Assert.That(result.Layer, Is.Zero);
        Assert.That(result.Crossings, Is.EqualTo(3));
        Assert.That(result.LayerRemaps, Is.EqualTo(2));
        Assert.That(result.Searches, Is.EqualTo(3));
    }

    [TestCase(0f)]
    [TestCase(.999f)]
    public void CoastReflectionMatchesReference(float grazing)
    {
        var centers = new[] { Vector3.up, Vector3.right };
        int[] neighbors = NeighborTable(2);
        neighbors[0] = 1;
        var direction = new Vector3(1f, grazing, 0f).normalized;
        var tangent = Vector3.forward;
        var result = Execute(centers, neighbors, new byte[] { 1, 0 }, new byte[] { 2, 0 },
            new Runtime.PassiveHorizontalInput { Direction = direction, Tangent = tangent, Layer = 1 });
        Runtime.ReflectFromLandBoundary(ref direction, ref tangent, centers[0], centers[1]);
        AssertVectorBits(result.Direction, direction, $"Staged Managed, coast grazing {grazing:R}, Direction");
        AssertVectorBits(result.Tangent, tangent, $"Staged Managed, coast grazing {grazing:R}, Tangent");
        Assert.That(result.Cell, Is.Zero);
        Assert.That(result.Layer, Is.EqualTo(1));
        Assert.That(result.CoastRejections, Is.EqualTo(1));
    }

    [Test]
    public void CoastReflectionFromDryNeighborCenterMatchesReference()
    {
        var topology = GeodesicGridTopology.Build(1);
        int land = topology.Neighbors6[0];
        var layers = new byte[topology.CellCount];
        Array.Fill(layers, (byte)2);
        layers[land] = 0;
        layers[topology.Neighbors6[1]] = 1;

        const float elapsed = Runtime.PassiveKinematicsIntervalSeconds;
        var input = new Runtime.PassiveHorizontalInput
        {
            // Same repaired tangent, target and dry-neighbor direction as packed slot 0 on its first due batch.
            Direction = topology.CellDirections[land],
            Tangent = new Vector3(.587503135f, .704148233f, -.3987674f),
            TargetWanderRate = -1.96893954f
        };
        var result = Execute(topology.CellDirections, topology.Neighbors6, topology.NeighborCounts, layers, input, elapsed);
        Vector3 direction = input.Direction, tangent = input.Tangent;
        float rate = Runtime.EvolvePassiveWanderRate(input.WanderRate, input.TargetWanderRate, elapsed);
        Runtime.AdvancePassiveKinematics(ref direction, ref tangent, rate, elapsed);
        Assert.That(Runtime.FindCloserRealNeighbor(0, direction, topology.CellDirections, topology.Neighbors6,
            topology.NeighborCounts), Is.EqualTo(land));
        Runtime.ReflectFromLandBoundary(ref direction, ref tangent, topology.CellDirections[0], topology.CellDirections[land]);

        AssertVectorBits(result.Direction, direction, "First-due coastline direction");
        AssertVectorBits(result.Tangent, tangent, "First-due coastline tangent");
        Assert.That(result.Cell, Is.Zero);
        Assert.That(result.Layer, Is.Zero);
        Assert.That(result.Crossings, Is.Zero);
        Assert.That(result.CoastRejections, Is.EqualTo(1));
    }

    [TestCase(0f)]
    [TestCase(.1f)]
    [TestCase(1.05f)]
    public void SameCellDirectionAndTangentMatchTheReference(float dt)
    {
        var input = new Runtime.PassiveHorizontalInput
        {
            Direction = new Vector3(.3f, .4f, .5f).normalized,
            WanderRate = -.1f, TargetWanderRate = 1.8f
        };
        input.Tangent = Runtime.CreateInitialPassiveTangent(input.Direction, 42);
        var result = Execute(new[] { input.Direction }, NeighborTable(1), new byte[] { 0 }, new byte[] { 1 }, input, dt);
        int substeps = Mathf.Clamp(Mathf.CeilToInt(dt / Runtime.PassiveKinematicsIntervalSeconds), 1, 8);
        float rate = Runtime.EvolvePassiveWanderRate(input.WanderRate, input.TargetWanderRate, dt);
        for (int i = 0; i < substeps; i++)
            Runtime.AdvancePassiveKinematics(ref input.Direction, ref input.Tangent, rate, dt / substeps);
        string context = $"Staged Managed, dt {dt:R}, substeps {substeps}";
        AssertFloatBits(result.WanderRate, rate, $"{context}, WanderRate");
        AssertVectorBits(result.Direction, input.Direction, $"{context}, Direction");
        AssertVectorBits(result.Tangent, input.Tangent, $"{context}, Tangent");
        Assert.That(result.ExecutedWithBurst, Is.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void StagedPathMatchesReferenceAcrossRepairsVariableStepsAndSlotReuse(bool precise)
    {
        using var oracle = new Fixture(PassiveMovementExecutionMode.ReferenceManaged);
        using var staged = new Fixture(PassiveMovementExecutionMode.StagedManaged);
        foreach (var f in new[] { oracle, staged })
        {
            f.Add(0, LocomotionType.PassiveDrift);
            f.Add(12, LocomotionType.PassiveDrift);
            f.Add(13, LocomotionType.Anchored);
            f.State.PassiveDriftDirection[0] = new Vector3(float.NaN, 0f, 0f);
            f.State.PassiveVisualRadius[0] = float.PositiveInfinity;
            f.State.NextPassiveWanderUpdateTime[0] = .08f;
            f.State.NextPassiveVerticalDriftTime[1] = .01f;
            if (precise)
            {
                f.State.PrecisePassiveWanderDeadline = new double[f.State.Position.Length];
                f.State.PrecisePassiveVerticalDeadline = new double[f.State.Position.Length];
                f.State.PrecisePassiveWanderDeadline[0] = .08;
                f.State.PrecisePassiveVerticalDeadline[1] = .01;
            }
        }
        int step = 0;
        foreach (float dt in new[] { 0f, .04f, .06f, .125f, .01f, 1.07f })
        {
            oracle.Move(dt);
            staged.Move(dt);
            AssertStateMatches(staged, oracle, ++step, dt);
            if (step == 2) Assert.That(staged.State.PassiveWanderSequence[0], Is.Zero, "Idle call before the wander deadline");
            if (step == 3) Assert.That(staged.State.PassiveWanderSequence[0], Is.EqualTo(2u), "Due staging refreshes the target before integration");
        }
        foreach (var f in new[] { oracle, staged })
        {
            Runtime.RemoveAgentAtSwapBack(0, f.Agents, f.State);
            for (int i = 0; i < 9; i++) f.Add(i, LocomotionType.PassiveDrift);
            f.Move(.1f);
        }
        AssertStateMatches(staged, oracle, ++step, .1f);
        Assert.That(staged.Simulation.PassiveStagingCapacity, Is.EqualTo(16));
        Assert.That(staged.Simulation.MovementPerformance.PassiveHorizontal.StagedBatches, Is.GreaterThan(0));
    }

    [Test]
    public void SkipsEmptyIdleAndThresholdBatchesAndReleasesWorldStorage()
    {
        using var f = new Fixture(PassiveMovementExecutionMode.BurstParallel, minimum: 2);
        f.Move(.1f);
        f.Add(0, LocomotionType.PassiveDrift);
        f.Move(.05f);
        Assert.That(f.Simulation.MovementPerformance.PassiveHorizontal.DueInputs, Is.Zero);
        Assert.That(f.Simulation.PassiveStagingCapacity, Is.Zero);
        f.Move(.05f);
        Assert.That(f.Simulation.MovementPerformance.PassiveHorizontal.ReferenceFallbackBatches, Is.EqualTo(1));
        Assert.That(f.Simulation.MovementPerformance.PassiveHorizontal.ReferenceBatches, Is.EqualTo(1));
        Assert.That(f.Simulation.PassiveWorldMirrorBytes, Is.Zero);
        f.Simulation.SetPassiveMovementOptions(new PassiveMovementOptions { Mode = PassiveMovementExecutionMode.StagedManaged });
        f.Move(.1f);
        Assert.That(f.Simulation.PassiveStagingCapacity, Is.EqualTo(1));
        Assert.That(Runtime.PassiveInputStride, Is.EqualTo(40));
        Assert.That(Runtime.PassiveOutputStride, Is.EqualTo(56));
        Assert.That(f.Simulation.PassiveNativeStagingBytes + f.Simulation.PassiveSlotMapBytes, Is.EqualTo(100));
        Assert.That(f.Simulation.PassiveWorldMirrorBytes, Is.EqualTo(42 * 38));

        f.SetWorld(0);
        f.Move(.1f);
        Assert.That(f.Simulation.PassiveWorldMirrorBytes, Is.EqualTo(12 * 38));
        f.Simulation.SetPassiveMovementOptions(new PassiveMovementOptions { Mode = PassiveMovementExecutionMode.ReferenceManaged });
        Assert.That(f.Simulation.PassiveStagingCapacity, Is.Zero);
        Assert.That(f.Simulation.PassiveWorldMirrorBytes, Is.Zero);
        f.Simulation.Clear();
        f.Simulation.Clear();
        Assert.That(f.Simulation.PassiveNativeStagingBytes, Is.Zero);
        Assert.That(f.Simulation.PassiveMovement.Mode, Is.EqualTo(PassiveMovementExecutionMode.BurstParallel));
        f.SetWorld(1);
        f.Simulation.SetPassiveMovementOptions(new PassiveMovementOptions { Mode = PassiveMovementExecutionMode.StagedManaged });
        f.Move(.1f);
        Assert.That(f.Simulation.PassiveStagingCapacity, Is.EqualTo(1));
    }

    [TestCase(-1)]
    [TestCase(4)]
    public void FreshRuntimeAndInvalidModeUseBurstParallelDefaults(int invalidMode)
    {
        var runtime = new Runtime();
        Assert.That(runtime.PassiveMovement.Mode, Is.EqualTo(PassiveMovementExecutionMode.BurstParallel));
        Assert.That(runtime.PassiveMovement.BatchSize, Is.EqualTo(64));
        Assert.That(runtime.PassiveMovement.MinimumNativeCount, Is.Zero);

        runtime.SetPassiveMovementOptions(new PassiveMovementOptions
        {
            Mode = (PassiveMovementExecutionMode)invalidMode, BatchSize = -1, MinimumNativeCount = -1
        });
        Assert.That(runtime.PassiveMovement.Mode, Is.EqualTo(PassiveMovementExecutionMode.BurstParallel));
        Assert.That(runtime.PassiveMovement.BatchSize, Is.EqualTo(64));
        Assert.That(runtime.PassiveMovement.MinimumNativeCount, Is.Zero);
    }

    [TestCase(-1)]
    [TestCase(2)]
    public void FreshRuntimeAndInvalidRadialPoseModeUseOptimizedManaged(int invalidMode)
    {
        var runtime = new Runtime();
        Assert.That(runtime.PassiveRadialPoseMode, Is.EqualTo(PassiveRadialPoseExecutionMode.OptimizedManaged));
        Assert.That(runtime.DetailedPerformanceEnabled, Is.False);
        Assert.That((int)PassiveRadialPoseExecutionMode.ReferenceManaged, Is.Zero);
        Assert.That((int)PassiveRadialPoseExecutionMode.OptimizedManaged, Is.EqualTo(1));

        runtime.SetPassiveRadialPoseMode(PassiveRadialPoseExecutionMode.ReferenceManaged);
        Assert.That(runtime.PassiveRadialPoseMode, Is.EqualTo(PassiveRadialPoseExecutionMode.ReferenceManaged));
        runtime.SetPassiveRadialPoseMode((PassiveRadialPoseExecutionMode)invalidMode);
        Assert.That(runtime.PassiveRadialPoseMode, Is.EqualTo(PassiveRadialPoseExecutionMode.OptimizedManaged));

        runtime.SetPassiveRadialPoseMode(PassiveRadialPoseExecutionMode.ReferenceManaged);
        runtime.Clear();
        Assert.That(runtime.PassiveRadialPoseMode, Is.EqualTo(PassiveRadialPoseExecutionMode.OptimizedManaged));
    }

    private static Runtime.PassiveHorizontalOutput Execute(Vector3[] centers, int[] neighbors, byte[] counts,
        byte[] layers, Runtime.PassiveHorizontalInput input, float dt = 0f)
    {
        using var nativeCenters = new NativeArray<Vector3>(centers, Allocator.Temp);
        using var nativeNeighbors = new NativeArray<int>(neighbors, Allocator.Temp);
        using var nativeCounts = new NativeArray<byte>(counts, Allocator.Temp);
        using var nativeLayers = new NativeArray<byte>(layers, Allocator.Temp);
        using var inputs = new NativeArray<Runtime.PassiveHorizontalInput>(new[] { input }, Allocator.Temp);
        using var outputs = new NativeArray<Runtime.PassiveHorizontalOutput>(1, Allocator.Temp);
        int substeps = Mathf.Clamp(Mathf.CeilToInt(dt / Runtime.PassiveKinematicsIntervalSeconds), 1, 8);
        var job = new Runtime.PassiveHorizontalJob
        {
            Centers = nativeCenters, Neighbors = nativeNeighbors, NeighborCounts = nativeCounts, LayerCounts = nativeLayers,
            Inputs = inputs, Outputs = outputs, Elapsed = dt, IntegrationDt = dt / substeps, Substeps = substeps,
            CountDetailedWork = true, ProjectionEpsilon = Mathf.Epsilon
        };
        job.Execute(0);
        return outputs[0];
    }

    private static int[] NeighborTable(int count)
    {
        var neighbors = new int[count * 6];
        Array.Fill(neighbors, -1);
        return neighbors;
    }

    private static void AssertStateMatches(Fixture candidate, Fixture oracle, int step, float dt)
    {
        var a = candidate.State;
        var b = oracle.State;
        var actual = candidate.Simulation.MovementPerformance.PassiveHorizontal;
        var expected = oracle.Simulation.MovementPerformance.PassiveHorizontal;
        string context = $"Staged Managed vs Reference Managed, step {step}, dt {dt:R}, {DescribeBackends(actual)}";
        Assert.That(actual.StagedBatches, Is.EqualTo(expected.ReferenceBatches), context);
        Assert.That(actual.ReferenceFallbackBatches, Is.Zero, context);
        Assert.That(actual.StagedFallbackBatches, Is.Zero, context);
        Assert.That(a.Count, Is.EqualTo(b.Count));
        for (int i = 0; i < a.Count; i++)
        {
            string slot = $"{context}, slot {i}, organism actual/expected {candidate.Agents[i].DiagnosticId}/{oracle.Agents[i].DiagnosticId}, "
                + $"cell {a.GeodesicCellIndex[i]}/{b.GeodesicCellIndex[i]}, layer {a.CurrentOceanLayerIndex[i]}/{b.CurrentOceanLayerIndex[i]}";
            AssertFloatBits(a.PassiveWanderRate[i], b.PassiveWanderRate[i], $"{slot}, PassiveWanderRate");
            AssertFloatBits(a.PassiveTargetWanderRate[i], b.PassiveTargetWanderRate[i], $"{slot}, PassiveTargetWanderRate");
            AssertVectorBits(a.PassiveDriftDirection[i], b.PassiveDriftDirection[i], $"{slot}, PassiveDriftDirection");
            AssertVectorBits(a.PassiveDriftTangent[i], b.PassiveDriftTangent[i], $"{slot}, PassiveDriftTangent");
            Assert.That(a.GeodesicCellIndex[i], Is.EqualTo(b.GeodesicCellIndex[i]), $"{slot}, GeodesicCellIndex");
            Assert.That(a.CurrentOceanLayerIndex[i], Is.EqualTo(b.CurrentOceanLayerIndex[i]), $"{slot}, CurrentOceanLayerIndex");
            AssertFloatBits(a.PassiveVisualRadius[i], b.PassiveVisualRadius[i], $"{slot}, PassiveVisualRadius");
            AssertVectorBits(a.Position[i], b.Position[i], $"{slot}, Position");
            AssertFloatBits(a.NextPassiveVerticalDriftTime[i], b.NextPassiveVerticalDriftTime[i], $"{slot}, NextPassiveVerticalDriftTime");
            AssertFloatBits(a.NextPassiveWanderUpdateTime[i], b.NextPassiveWanderUpdateTime[i], $"{slot}, NextPassiveWanderUpdateTime");
            Assert.That(a.PreferredOceanLayerIndex[i], Is.EqualTo(b.PreferredOceanLayerIndex[i]));
            Assert.That(a.PassiveMovementSequence[i], Is.EqualTo(b.PassiveMovementSequence[i]));
            Assert.That(a.PassiveWanderSequence[i], Is.EqualTo(b.PassiveWanderSequence[i]));
            if (a.PrecisePassiveWanderDeadline != null)
            {
                Assert.That(a.PrecisePassiveWanderDeadline[i], Is.EqualTo(b.PrecisePassiveWanderDeadline[i]));
                Assert.That(a.PrecisePassiveVerticalDeadline[i], Is.EqualTo(b.PrecisePassiveVerticalDeadline[i]));
            }
        }
        Assert.That(actual.DueInputs, Is.EqualTo(expected.DueInputs));
        Assert.That(actual.ProcessedInputs, Is.EqualTo(expected.ProcessedInputs));
        Assert.That(actual.Searches, Is.EqualTo(expected.Searches));
        Assert.That(actual.NeighborVisits, Is.EqualTo(expected.NeighborVisits));
        Assert.That(actual.Crossings, Is.EqualTo(expected.Crossings));
        Assert.That(actual.CoastRejections, Is.EqualTo(expected.CoastRejections));
        Assert.That(actual.LayerRemaps, Is.EqualTo(expected.LayerRemaps));
    }

    private sealed class Fixture : IDisposable
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly MethodInfo RunMovement = typeof(Runtime).GetMethod("RunGeodesicMovement", Private);
        private readonly GameObject root = new GameObject("Passive horizontal EditMode fixture");
        internal readonly Runtime Simulation = new Runtime();
        internal readonly ReplicatorPopulationState State = new ReplicatorPopulationState();
        internal readonly List<Replicator> Agents = new List<Replicator>();
        private GeodesicOceanLayerGrid grid;

        internal Fixture(PassiveMovementExecutionMode mode, int minimum = 0)
        {
            root.SetActive(false);
            root.transform.SetPositionAndRotation(new Vector3(2f, -3f, 4f), Quaternion.Euler(12f, 37f, -8f));
            root.transform.localScale = new Vector3(.8f, 1.2f, 1.8f);
            root.AddComponent<PlanetGenerator>();
            Simulation.DetailedPerformanceEnabled = true;
            Simulation.SetPassiveMovementOptions(new PassiveMovementOptions { Mode = mode, MinimumNativeCount = minimum });
            Simulation.SetPassiveRadialPoseMode(PassiveRadialPoseExecutionMode.ReferenceManaged);
            SetWorld(1);
        }

        internal void SetWorld(int subdivision)
        {
            var topology = GeodesicGridTopology.Build(subdivision);
            var mask = new bool[topology.CellCount];
            var floor = new float[topology.CellCount];
            Array.Fill(mask, true);
            Array.Fill(floor, 7.5f);
            grid = new GeodesicOceanLayerGrid(topology, new GeodesicTransportGraph(topology), mask, floor, 8f, 2,
                new[] { 0f, .5f, 1f });
            typeof(Runtime).GetField("grid", Private).SetValue(Simulation, grid);
            typeof(Runtime).GetField("planet", Private).SetValue(Simulation, root.GetComponent<PlanetGenerator>());
        }

        internal void Add(int cell, LocomotionType type)
        {
            var position = root.transform.TransformPoint(grid.SourceTopology.CellDirections[cell] * 7.8f);
            var agent = new Replicator(position, Quaternion.identity, 100f, Color.white, default, .41f,
                MetabolismType.Hydrogenotrophy, type);
            Runtime.InitializeFounderBiologicalState(agent, cell, 1, new Vector2(280f, 350f), 20f, 1f, 0f, .2f);
            Agents.Add(agent);
            State.AddAgentFromReplicatorData(agent);
        }

        internal void Move(float dt) => RunMovement.Invoke(Simulation, new object[] { dt, Agents, State });

        public void Dispose()
        {
            State.Dispose();
            Simulation.Clear();
            UnityEngine.Object.DestroyImmediate(root);
        }
    }
}

internal static class PassiveHorizontalEditModeAssertions
{
    internal static string DescribeBackends(Runtime.PassiveHorizontalWork work) =>
        $"actual batches reference/staged/Burst Sequential/Burst Parallel "
        + $"{work.ReferenceBatches}/{work.StagedBatches}/{work.BurstSequentialBatches}/{work.BurstParallelBatches}, "
        + $"fallbacks reference/staged {work.ReferenceFallbackBatches}/{work.StagedFallbackBatches}";

    internal static void AssertVectorBits(Vector3 actual, Vector3 expected, string field, bool allowNaN = true)
    {
        AssertFloatBits(actual.x, expected.x, $"{field}.x", allowNaN);
        AssertFloatBits(actual.y, expected.y, $"{field}.y", allowNaN);
        AssertFloatBits(actual.z, expected.z, $"{field}.z", allowNaN);
    }

    internal static void AssertFloatBits(float actual, float expected, string field, bool allowNaN = true)
    {
        int actualBits = BitConverter.SingleToInt32Bits(actual);
        int expectedBits = BitConverter.SingleToInt32Bits(expected);
        if (float.IsNaN(expected))
        {
            if (allowNaN && float.IsNaN(actual)) return;
        }
        else if (actualBits == expectedBits) return;
        long ulps = Math.Abs(OrderedBits(actualBits) - OrderedBits(expectedBits));
        Assert.Fail(FormattableString.Invariant($"{field}, expected {expected:R} (0x{expectedBits:X8}), actual {actual:R} (0x{actualBits:X8}), ULP difference {ulps}"));
    }

    private static long OrderedBits(int bits) => bits < 0 ? (long)int.MinValue - bits : bits;
}
