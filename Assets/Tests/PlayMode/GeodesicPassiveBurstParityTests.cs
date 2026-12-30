using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using Runtime = GeodesicBiologyRuntime;

public sealed partial class GeodesicPassiveBurstParityTests
{
    [TestCase(2)]
    [TestCase(3)]
    [Explicit("Bitwise comparison with Reference Managed. Select the diagnostic case directly.")]
    [Category("P2BitwiseDiagnostics")]
    public void ActualBurstBackendMatchesPackedReference(int executionMode)
    {
        RequireBurst();
        AssertPackedReference((PassiveMovementExecutionMode)executionMode);
    }

    [Test]
    [Explicit("Bitwise comparison with Reference Managed. Select the diagnostic case directly.")]
    [Category("P2BitwiseDiagnostics")]
    public void StagedManagedMatchesPackedReference() => AssertPackedReference(PassiveMovementExecutionMode.StagedManaged);

    private static void AssertPackedReference(PassiveMovementExecutionMode mode)
    {
        using var oracle = new Fixture(PassiveMovementExecutionMode.ReferenceManaged);
        using var candidate = new Fixture(mode);
        int step = 0;
        foreach (float dt in new[] { .04f, .06f, .03f, .1f, 1.07f, .013f })
        {
            oracle.Move(dt);
            candidate.Move(dt);
            var actualWork = candidate.Runtime.MovementPerformance.PassiveHorizontal;
            var referenceWork = oracle.Runtime.MovementPerformance.PassiveHorizontal;
            string context = $"requested {mode}, step {++step}, dt {dt:R}, reference due batches {referenceWork.ReferenceBatches}, "
                + $"actual batches reference/staged/Burst Sequential/Burst Parallel "
                + $"{actualWork.ReferenceBatches}/{actualWork.StagedBatches}/{actualWork.BurstSequentialBatches}/{actualWork.BurstParallelBatches}, "
                + $"fallbacks reference/staged {actualWork.ReferenceFallbackBatches}/{actualWork.StagedFallbackBatches}";
            // Check the completed batch proof before reporting a numerical failure.
            Assert.That(actualWork.ReferenceFallbackBatches, Is.Zero, context);
            Assert.That(actualWork.StagedFallbackBatches, Is.Zero, context);
            Assert.That(SelectedBatches(actualWork, mode), Is.EqualTo(referenceWork.ReferenceBatches), context);
            Assert.That(candidate.State.Count, Is.EqualTo(oracle.State.Count), context);
            for (int i = 0; i < oracle.State.Count; i++)
                AssertSlot(candidate, oracle, i, context);
        }
        var actual = candidate.Runtime.MovementPerformance.PassiveHorizontal;
        var expected = oracle.Runtime.MovementPerformance.PassiveHorizontal;
        Assert.That(SelectedBatches(actual, mode), Is.GreaterThan(0));
        Assert.That(actual.DueInputs, Is.EqualTo(expected.DueInputs));
        Assert.That(actual.ProcessedInputs, Is.EqualTo(expected.ProcessedInputs));
        Assert.That(actual.Searches, Is.EqualTo(expected.Searches));
        Assert.That(actual.NeighborVisits, Is.EqualTo(expected.NeighborVisits));
        Assert.That(actual.Crossings, Is.EqualTo(expected.Crossings).And.GreaterThan(0));
        Assert.That(actual.LayerRemaps, Is.EqualTo(expected.LayerRemaps).And.GreaterThan(0));
        Assert.That(actual.CoastRejections, Is.EqualTo(expected.CoastRejections).And.GreaterThan(0));
    }

    private static IEnumerable<TestCaseData> FixedCases => new[]
    {
        new TestCaseData(0f, 0, -.1f, 1.8f),
        new TestCaseData(0f, 2, 0f, 0f),
        new TestCaseData(0f, 4, 0f, 0f),
        new TestCaseData(.1f, 6, 0f, 0f),
        new TestCaseData(.1f, 6, -.1f, 1.8f),
        new TestCaseData(1.05f, 6, -.1f, 1.8f),
        new TestCaseData(0f, 7, 0f, 0f),
        new TestCaseData(0f, 10, 0f, 0f),
        new TestCaseData(0f, 13, 0f, 0f)
    };

    [TestCaseSource(nameof(FixedCases))]
    public void StagedKernelMatchesReferenceOnFixedInputs(float dt, int cell, float wanderRate, float targetWanderRate) =>
        CompareFixedKernels(dt, cell, wanderRate, targetWanderRate,
            PassiveMovementExecutionMode.ReferenceManaged, PassiveMovementExecutionMode.StagedManaged);

    [TestCaseSource(nameof(FixedCases))]
    public void ActualBurstKernelsMatchIdenticalStagedInputs(float dt, int cell, float wanderRate, float targetWanderRate)
    {
        RequireBurst();
        CompareFixedKernels(dt, cell, wanderRate, targetWanderRate,
            PassiveMovementExecutionMode.StagedManaged, PassiveMovementExecutionMode.BurstSequential);
    }

    [TestCaseSource(nameof(FixedCases))]
    public void ActualBurstSchedulesMatchOnFixedInputs(float dt, int cell, float wanderRate, float targetWanderRate)
    {
        RequireBurst();
        CompareFixedKernels(dt, cell, wanderRate, targetWanderRate,
            PassiveMovementExecutionMode.BurstSequential, PassiveMovementExecutionMode.BurstParallel);
    }

    private static void CompareFixedKernels(float dt, int cell, float wanderRate, float targetWanderRate,
        PassiveMovementExecutionMode expectedMode, PassiveMovementExecutionMode actualMode)
    {
        const int count = 70;
        const float margin = 1e-7f;
        // Disconnected coast, rounded threshold, exact threshold, and same-cell cases.
        var initialCenters = new[] { Vector3.up, Vector3.right, .5f * Vector3.right,
            (.5f + margin) * Vector3.right, margin * Vector3.right, (2f * margin) * Vector3.right, Vector3.forward };
        var centers = new Vector3[initialCenters.Length + 9];
        Array.Copy(initialCenters, centers, initialCenters.Length);
        var neighbors = new int[centers.Length * 6];
        var neighborCounts = new byte[centers.Length];
        var layers = new byte[centers.Length];
        Array.Copy(new byte[] { 1, 0, 1, 0, 1, 0, 0 }, neighborCounts, initialCenters.Length);
        Array.Copy(new byte[] { 2, 0, 2, 1, 2, 1, 2 }, layers, initialCenters.Length);
        Array.Fill(neighbors, -1);
        neighbors[0] = 1;
        neighbors[12] = 3;
        neighbors[24] = 5;
        // Identical decision operands across all four modes. The two candidates tie after the
        // better score wins, so the first stored neighbor must be chosen regardless of cell ID.
        int thresholdBits = BitConverter.SingleToInt32Bits(2f * margin);
        for (int ulp = -1; ulp <= 1; ulp++)
        {
            int current = initialCenters.Length + 3 * (ulp + 1);
            float alignment = BitConverter.Int32BitsToSingle(thresholdBits + ulp);
            centers[current] = new Vector3(margin, 0f, 0f);
            centers[current + 1] = centers[current + 2] = new Vector3(alignment, 0f, 0f);
            neighbors[current * 6] = current + 2;
            neighbors[current * 6 + 1] = current + 1;
            neighborCounts[current] = 2;
            layers[current] = 2;
            layers[current + 1] = layers[current + 2] = 1;
        }
        using var nativeCenters = new NativeArray<Vector3>(centers, Allocator.TempJob);
        using var nativeNeighbors = new NativeArray<int>(neighbors, Allocator.TempJob);
        using var nativeCounts = new NativeArray<byte>(neighborCounts, Allocator.TempJob);
        using var nativeLayers = new NativeArray<byte>(layers, Allocator.TempJob);
        using var expected = new NativeArray<Runtime.PassiveHorizontalOutput>(count, Allocator.TempJob);
        using var actual = new NativeArray<Runtime.PassiveHorizontalOutput>(count, Allocator.TempJob);

        var fixedInputs = new Runtime.PassiveHorizontalInput[count];
        for (int i = 0; i < fixedInputs.Length; i++)
        {
            var direction = cell switch
            {
                0 => new Vector3(1f, .999f, 0f).normalized,
                6 => new Vector3(.3f, .4f + .001f * i, .5f).normalized,
                _ => Vector3.right
            };
            fixedInputs[i] = new Runtime.PassiveHorizontalInput
            {
                Direction = direction, Cell = cell, Layer = 1, WanderRate = wanderRate, TargetWanderRate = targetWanderRate,
                Tangent = cell == 0 ? Vector3.forward : Runtime.CreateInitialPassiveTangent(direction, (uint)(42 + i))
            };
        }
        using var inputs = new NativeArray<Runtime.PassiveHorizontalInput>(fixedInputs, Allocator.TempJob);

        int substeps = Mathf.Clamp(Mathf.CeilToInt(dt / Runtime.PassiveKinematicsIntervalSeconds), 1, 8);
        float integrationDt = dt / substeps;
        var job = new Runtime.PassiveHorizontalJob
        {
            Inputs = inputs, Centers = nativeCenters, Neighbors = nativeNeighbors,
            NeighborCounts = nativeCounts, LayerCounts = nativeLayers, Elapsed = dt, IntegrationDt = integrationDt,
            ProjectionEpsilon = Mathf.Epsilon, Substeps = substeps, CountDetailedWork = true
        };
        bool reference = expectedMode == PassiveMovementExecutionMode.ReferenceManaged;
        if (!reference) DispatchFixedKernel(job, expected, expectedMode);
        DispatchFixedKernel(job, actual, actualMode);

        string batch = $"{actualMode} vs {expectedMode}, fixed batch dt {dt:R}, source cell {cell}, wander {wanderRate:R}, target {targetWanderRate:R}";
        int actualProof = actualMode == PassiveMovementExecutionMode.StagedManaged ? 0 : 1;
        int expectedProof = expectedMode == PassiveMovementExecutionMode.BurstSequential ? 1 : 0;
        for (int i = 0; i < count; i++)
        {
            string context = $"{batch}, slot {i}, no runtime fallback wrapper";
            Assert.That(actual[i].ExecutedWithBurst, Is.EqualTo(actualProof), $"{actualMode} proof, {context}");
            if (!reference)
                Assert.That(expected[i].ExecutedWithBurst, Is.EqualTo(expectedProof), $"{expectedMode} proof, {context}");
        }

        for (int i = 0; i < count; i++)
        {
            var input = fixedInputs[i];
            var baseline = reference
                ? FixedReference(input, job, centers, neighbors, neighborCounts, layers)
                : expected[i];
            string context = $"{batch}, compiled proof actual/expected {actualProof}/{expectedProof}, slot {i}, initial direction {input.Direction.ToString("R")}, "
                + $"initial tangent {input.Tangent.ToString("R")}";
            AssertHorizontal(actual[i], baseline, context);
            if (cell >= initialCenters.Length)
                Assert.That(actual[i].Cell, Is.EqualTo(cell == initialCenters.Length + 6 ? cell + 2 : cell), context);
        }
    }

    private static void DispatchFixedKernel(Runtime.PassiveHorizontalJob job,
        NativeArray<Runtime.PassiveHorizontalOutput> outputs, PassiveMovementExecutionMode mode)
    {
        job.Outputs = outputs;
        if (mode == PassiveMovementExecutionMode.BurstParallel) job.ScheduleParallel(outputs.Length, 64, default).Complete();
        else if (mode == PassiveMovementExecutionMode.BurstSequential) job.Run(outputs.Length);
        else
            for (int i = 0; i < outputs.Length; i++) job.Execute(i);
    }

    private static Runtime.PassiveHorizontalOutput FixedReference(Runtime.PassiveHorizontalInput input,
        Runtime.PassiveHorizontalJob job, Vector3[] centers, int[] neighbors, byte[] counts, byte[] layers)
    {
        var result = new Runtime.PassiveHorizontalOutput
        {
            Direction = input.Direction, Tangent = input.Tangent, Cell = input.Cell, Layer = input.Layer,
            WanderRate = Runtime.EvolvePassiveWanderRate(input.WanderRate, input.TargetWanderRate, job.Elapsed),
            Searches = job.Substeps, NeighborVisits = counts[input.Cell]
        };
        for (int substep = 0; substep < job.Substeps; substep++)
            Runtime.AdvancePassiveKinematics(ref result.Direction, ref result.Tangent, result.WanderRate, job.IntegrationDt);
        // Cases with neighbors use dt=0 and have at most one real crossing.
        int target = Runtime.FindCloserRealNeighbor(input.Cell, result.Direction, centers, neighbors, counts);
        if (target >= 0 && layers[target] == 0)
        {
            Runtime.ReflectFromLandBoundary(ref result.Direction, ref result.Tangent, centers[input.Cell], centers[target]);
            result.CoastRejections = 1;
        }
        else if (target >= 0)
        {
            result.Cell = target;
            result.Layer = Runtime.ResolveHorizontalTargetLayer(input.Layer, layers[target]);
            result.Searches++;
            result.Crossings = 1;
            if (result.Layer != input.Layer) result.LayerRemaps = 1;
        }
        return result;
    }

    [Test]
    public void WithBurstDisabledTheRuntimeReportsReferenceFallback()
    {
        if (GeodesicBiologyRuntime.PassiveBurstAvailable)
            Assert.Ignore("This case exercises the disabled-Burst setting. Run it separately with Burst disabled.");
        using var f = new Fixture();
        Assert.That(f.Runtime.PassiveMovement.Mode, Is.EqualTo(PassiveMovementExecutionMode.BurstParallel));
        Assert.That(f.Runtime.PassiveMovement.MinimumNativeCount, Is.Zero);
        f.Move(.1f);
        var work = f.Runtime.MovementPerformance.PassiveHorizontal;
        Assert.That(work.ReferenceFallbackBatches, Is.EqualTo(1));
        Assert.That(work.ReferenceBatches, Is.EqualTo(1));
        Assert.That(work.StagedBatches, Is.Zero);
        Assert.That(work.BurstParallelBatches, Is.Zero);
        Assert.That(work.DueInputs, Is.GreaterThan(0));
        Assert.That(work.ProcessedInputs, Is.EqualTo(work.DueInputs));
        Assert.That(f.Runtime.PassiveStagingCapacity, Is.Zero);
    }

    private static void RequireBurst()
    {
        if (!Runtime.PassiveBurstAvailable)
            Assert.Inconclusive("Burst is unavailable in this Editor/Player. Enable Burst and rerun the native parity fixture.");
    }

    private static long SelectedBatches(Runtime.PassiveHorizontalWork work, PassiveMovementExecutionMode mode) => mode switch
    {
        PassiveMovementExecutionMode.ReferenceManaged => work.ReferenceBatches,
        PassiveMovementExecutionMode.StagedManaged => work.StagedBatches,
        PassiveMovementExecutionMode.BurstSequential => work.BurstSequentialBatches,
        PassiveMovementExecutionMode.BurstParallel => work.BurstParallelBatches,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown passive movement execution mode")
    };

    private static void AssertHorizontal(Runtime.PassiveHorizontalOutput actual, Runtime.PassiveHorizontalOutput expected, string context)
    {
        context += $", actual/expected cell {actual.Cell}/{expected.Cell}, layer {actual.Layer}/{expected.Layer}";
        AssertBits(actual.WanderRate, expected.WanderRate, $"{context}, WanderRate");
        AssertVectorBits(actual.Direction, expected.Direction, $"{context}, Direction");
        AssertVectorBits(actual.Tangent, expected.Tangent, $"{context}, Tangent");
        Assert.That(actual.Cell, Is.EqualTo(expected.Cell), $"{context}, Cell");
        Assert.That(actual.Layer, Is.EqualTo(expected.Layer), $"{context}, Layer");
        Assert.That(actual.Searches, Is.EqualTo(expected.Searches), $"{context}, Searches");
        Assert.That(actual.NeighborVisits, Is.EqualTo(expected.NeighborVisits), $"{context}, NeighborVisits");
        Assert.That(actual.Crossings, Is.EqualTo(expected.Crossings), $"{context}, Crossings");
        Assert.That(actual.LayerRemaps, Is.EqualTo(expected.LayerRemaps), $"{context}, LayerRemaps");
        Assert.That(actual.CoastRejections, Is.EqualTo(expected.CoastRejections), $"{context}, CoastRejections");
    }

    private static void AssertSlot(Fixture candidate, Fixture oracle, int i, string context)
    {
        var a = candidate.State;
        var b = oracle.State;
        context += $", packed slot {i}, organism actual/expected {candidate.AgentId(i)}/{oracle.AgentId(i)}, "
            + $"actual state [{DescribeState(a, i)}], expected state [{DescribeState(b, i)}]";
        AssertBits(a.PassiveWanderRate[i], b.PassiveWanderRate[i], $"{context}, PassiveWanderRate");
        AssertVectorBits(a.PassiveDriftDirection[i], b.PassiveDriftDirection[i], $"{context}, PassiveDriftDirection");
        AssertVectorBits(a.PassiveDriftTangent[i], b.PassiveDriftTangent[i], $"{context}, PassiveDriftTangent");
        Assert.That(a.GeodesicCellIndex[i], Is.EqualTo(b.GeodesicCellIndex[i]), $"{context}, GeodesicCellIndex");
        Assert.That(a.CurrentOceanLayerIndex[i], Is.EqualTo(b.CurrentOceanLayerIndex[i]), $"{context}, CurrentOceanLayerIndex");
        AssertBits(a.PassiveVisualRadius[i], b.PassiveVisualRadius[i], $"{context}, PassiveVisualRadius");
        AssertVectorBits(a.Position[i], b.Position[i], $"{context}, Position");
        AssertBits(a.PassiveTargetWanderRate[i], b.PassiveTargetWanderRate[i], $"{context}, PassiveTargetWanderRate");
        AssertBits(a.NextPassiveVerticalDriftTime[i], b.NextPassiveVerticalDriftTime[i], $"{context}, NextPassiveVerticalDriftTime");
        AssertBits(a.NextPassiveWanderUpdateTime[i], b.NextPassiveWanderUpdateTime[i], $"{context}, NextPassiveWanderUpdateTime");
        AssertBits(a.MovementSeed[i], b.MovementSeed[i], $"{context}, MovementSeed");
        Assert.That(a.Locomotion[i], Is.EqualTo(b.Locomotion[i]), $"{context}, Locomotion");
        Assert.That(a.PassiveMovementSequence[i], Is.EqualTo(b.PassiveMovementSequence[i]), $"{context}, PassiveMovementSequence");
        Assert.That(a.PassiveWanderSequence[i], Is.EqualTo(b.PassiveWanderSequence[i]), $"{context}, PassiveWanderSequence");
        Assert.That(a.PreferredOceanLayerIndex[i], Is.EqualTo(b.PreferredOceanLayerIndex[i]), $"{context}, PreferredOceanLayerIndex");
    }

    private static string DescribeState(ReplicatorPopulationState state, int i) =>
        $"cell {state.GeodesicCellIndex[i]}, layer {state.CurrentOceanLayerIndex[i]}, "
        + $"direction {state.PassiveDriftDirection[i].ToString("R")}, tangent {state.PassiveDriftTangent[i].ToString("R")}, "
        + $"wander {state.PassiveWanderRate[i]:R}, target {state.PassiveTargetWanderRate[i]:R}, radius {state.PassiveVisualRadius[i]:R}";

    private static void AssertVectorBits(Vector3 actual, Vector3 expected, string field)
    {
        AssertBits(actual.x, expected.x, $"{field}.x");
        AssertBits(actual.y, expected.y, $"{field}.y");
        AssertBits(actual.z, expected.z, $"{field}.z");
    }

    private static void AssertBits(float actual, float expected, string field)
    {
        int actualBits = BitConverter.SingleToInt32Bits(actual);
        int expectedBits = BitConverter.SingleToInt32Bits(expected);
        if (actualBits == expectedBits || (float.IsNaN(actual) && float.IsNaN(expected))) return;
        long ulps = Math.Abs(OrderedBits(actualBits) - OrderedBits(expectedBits));
        Assert.Fail(FormattableString.Invariant($"{field}, expected {expected:R} (0x{expectedBits:X8}), actual {actual:R} (0x{actualBits:X8}), ULP difference {ulps}"));
    }

    private static long OrderedBits(int bits) => bits < 0 ? (long)int.MinValue - bits : bits;

    private sealed partial class Fixture : IDisposable
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly MethodInfo RunMovement = typeof(GeodesicBiologyRuntime).GetMethod("RunGeodesicMovement", Private);
        private readonly GameObject root = new GameObject("Passive horizontal Player parity");
        private readonly List<Replicator> agents = new List<Replicator>();
        private int nextOrdinal;
        internal readonly GeodesicBiologyRuntime Runtime = new GeodesicBiologyRuntime();
        internal readonly ReplicatorPopulationState State = new ReplicatorPopulationState();
        internal GeodesicOceanLayerGrid Grid { get; private set; }
        internal Matrix4x4 WorldToLocal => root.transform.worldToLocalMatrix;

        internal Fixture(PassiveMovementExecutionMode? mode = null, int population = 70, int batchSize = 64, bool forceBoundaryStarts = true)
        {
            root.SetActive(false);
            root.transform.SetPositionAndRotation(new Vector3(-3f, 5f, 1f), Quaternion.Euler(38f, 8f, -23f));
            root.transform.localScale = new Vector3(.8f, 1.4f, 1.1f);
            var planet = root.AddComponent<PlanetGenerator>();
            var topology = GeodesicGridTopology.Build(1);
            var mask = new bool[topology.CellCount];
            var floor = new float[topology.CellCount];
            Array.Fill(mask, true);
            Array.Fill(floor, 7.5f);
            int land = topology.Neighbors6[0], shallows = topology.Neighbors6[1];
            mask[land] = false;
            floor[shallows] = 7.9f;
            Grid = new GeodesicOceanLayerGrid(topology, new GeodesicTransportGraph(topology), mask, floor, 8f, 2,
                new[] { 0f, .5f, 1f });
            typeof(GeodesicBiologyRuntime).GetField("planet", Private).SetValue(Runtime, planet);
            typeof(GeodesicBiologyRuntime).GetField("grid", Private).SetValue(Runtime, Grid);
            if (mode.HasValue)
                Runtime.SetPassiveMovementOptions(new PassiveMovementOptions { Mode = mode.Value, BatchSize = batchSize });
            // Hold the original radial/pose implementation fixed for the P2 horizontal tests.
            Runtime.SetPassiveRadialPoseMode(PassiveRadialPoseExecutionMode.ReferenceManaged);
            Runtime.DetailedPerformanceEnabled = true;
            while (State.Count < population) AddResident(forceBoundaryStarts);
        }

        private void AddResident(bool forceBoundaryStarts)
        {
            int i = nextOrdinal++;
            var topology = Grid.SourceTopology;
            int cell = i < 2 ? 0 : (i % 2 == 0 ? 0 : 12);
            int layer = Grid.GetBottomLayerIndex(cell);
            if (layer < 0)
            {
                cell = 0;
                layer = 1;
            }
            // Force boundary decisions in a pentagon alongside regular hexagonal slots.
            int directionCell = forceBoundaryStarts && i < 2 ? topology.Neighbors6[i] : cell;
            Vector3 position = root.transform.TransformPoint(topology.CellDirections[directionCell] * 7.8f);
            var agent = new Replicator(position, Quaternion.identity, 100f, Color.white, default, i * .013f,
                MetabolismType.Hydrogenotrophy, i == 69 ? LocomotionType.Anchored : LocomotionType.PassiveDrift);
            GeodesicBiologyRuntime.InitializeFounderBiologicalState(agent, cell, layer, new Vector2(280f, 350f), 20f, 1f, 0f, .2f);
            agents.Add(agent);
            State.AddAgentFromReplicatorData(agent);
            if (i % 5 == 0) State.NextPassiveVerticalDriftTime[State.Count - 1] = .02f;
        }

        internal void SwapBackAndGrow(int population)
        {
            int previousCount = State.Count;
            long lastId = AgentId(previousCount - 1);
            GeodesicBiologyRuntime.RemoveAgentAtSwapBack(0, agents, State);
            if (previousCount > 1) Assert.That(AgentId(0), Is.EqualTo(lastId));
            while (State.Count < population) AddResident(forceBoundaryStarts: false);
        }

        internal void AssertNativeBatchMatches(Fixture oracle, int count)
        {
            var slots = ReadRuntimeField<int[]>("passiveSlots");
            var originalSlots = oracle.ReadRuntimeField<int[]>("passiveSlots");
            var inputs = ReadRuntimeField<NativeArray<GeodesicBiologyRuntime.PassiveHorizontalInput>>("passiveInputs");
            var originalInputs = oracle.ReadRuntimeField<NativeArray<GeodesicBiologyRuntime.PassiveHorizontalInput>>("passiveInputs");
            var outputs = ReadRuntimeField<NativeArray<GeodesicBiologyRuntime.PassiveHorizontalOutput>>("passiveOutputs");
            var originalOutputs = oracle.ReadRuntimeField<NativeArray<GeodesicBiologyRuntime.PassiveHorizontalOutput>>("passiveOutputs");
            for (int i = 0; i < count; i++)
            {
                Assert.That(slots[i], Is.EqualTo(originalSlots[i]), $"Input {i} packed slot");
                AssertPackedProbeInput(inputs[i], originalInputs[i], $"Native batch input {i}");
                Assert.That(outputs[i].ExecutedWithBurst, Is.EqualTo(1), $"Candidate output {i}");
                Assert.That(originalOutputs[i].ExecutedWithBurst, Is.EqualTo(1), $"Baseline output {i}");
                Assert.That(Finite(outputs[i].Direction) && Finite(outputs[i].Tangent) && float.IsFinite(outputs[i].WanderRate)
                    && Finite(originalOutputs[i].Direction) && Finite(originalOutputs[i].Tangent) && float.IsFinite(originalOutputs[i].WanderRate),
                    Is.True, $"Native batch output {i}, finite horizontal state");
                AssertHorizontal(outputs[i], originalOutputs[i], $"Native batch output {i}, packed slot {slots[i]}");
            }
        }

        internal void Move(float dt) => RunMovement.Invoke(Runtime, new object[] { dt, agents, State });
        internal long AgentId(int index) => agents[index].DiagnosticId;

        internal (GeodesicBiologyRuntime.PassiveHorizontalInput input, GeodesicBiologyRuntime.PassiveHorizontalOutput output)
            ReadFirstHorizontalSlot(PassiveMovementExecutionMode mode)
        {
            var work = Runtime.MovementPerformance.PassiveHorizontal;
            Assert.That(SelectedBatches(work, mode), Is.EqualTo(1));
            Assert.That(work.ReferenceFallbackBatches, Is.Zero);
            Assert.That(work.StagedFallbackBatches, Is.Zero);
            var slots = ReadRuntimeField<int[]>("passiveSlots");
            Assert.That(slots[0], Is.Zero, "First staged input maps to packed slot 0");
            var inputs = ReadRuntimeField<NativeArray<GeodesicBiologyRuntime.PassiveHorizontalInput>>("passiveInputs");
            var outputs = ReadRuntimeField<NativeArray<GeodesicBiologyRuntime.PassiveHorizontalOutput>>("passiveOutputs");
            return (inputs[0], outputs[0]);
        }

        internal (GeodesicBiologyRuntime.PassiveHorizontalInput input, GeodesicBiologyRuntime.PassiveHorizontalOutput output)
            ReplayReferenceHorizontalSlot(float frameDt, float elapsed)
        {
            Assert.That(Runtime.LastMovementKinematicsSeconds, Is.Zero, "Replay starts after the idle first frame");
            Assert.That(State.Locomotion[0], Is.EqualTo(LocomotionType.PassiveDrift));
            float dueTime = ReadRuntimeField<float>("passiveMovementTime") + frameDt;
            for (int i = 0; i < State.Count; i++)
            {
                if (State.Locomotion[i] != LocomotionType.PassiveDrift) continue;
                // The normal step's prelude leaves this batch's horizontal fields alone.
                Assert.That(State.NextPassiveWanderUpdateTime[i], Is.GreaterThan(dueTime), $"Wander refresh before slot {i}");
            }

            Matrix4x4 worldToLocal = root.transform.worldToLocalMatrix;
            var direction = State.PassiveDriftDirection[0];
            var tangent = State.PassiveDriftTangent[0];
            float radius = State.PassiveVisualRadius[0];
            typeof(GeodesicBiologyRuntime).GetMethod("EnsurePassiveKinematicState", Private)
                .Invoke(Runtime, new object[] { 0, State, worldToLocal });
            var input = new GeodesicBiologyRuntime.PassiveHorizontalInput
            {
                Direction = State.PassiveDriftDirection[0], Tangent = State.PassiveDriftTangent[0],
                WanderRate = State.PassiveWanderRate[0], TargetWanderRate = State.PassiveTargetWanderRate[0],
                Cell = State.GeodesicCellIndex[0], Layer = State.CurrentOceanLayerIndex[0]
            };

            // Restore the pre-repair values so the original loop performs the repair exactly once on its input.
            State.PassiveDriftDirection[0] = direction;
            State.PassiveDriftTangent[0] = tangent;
            State.PassiveVisualRadius[0] = radius;
            int sampleOffset = (int)typeof(GeodesicBiologyRuntime).GetProperty("PerformanceSampleOffset", Private).GetValue(Runtime);
            typeof(GeodesicBiologyRuntime).GetMethod("RunReferencePassiveHorizontal", Private)
                .Invoke(Runtime, new object[] { elapsed, State, worldToLocal, sampleOffset });
            return (input, new GeodesicBiologyRuntime.PassiveHorizontalOutput
            {
                Direction = State.PassiveDriftDirection[0], Tangent = State.PassiveDriftTangent[0],
                WanderRate = State.PassiveWanderRate[0], Cell = State.GeodesicCellIndex[0], Layer = State.CurrentOceanLayerIndex[0]
            });
        }

        internal void AssertGatheredTopologyMatches(GeodesicOceanLayerGrid reference)
        {
            var topology = reference.SourceTopology;
            var centers = ReadRuntimeField<NativeArray<Vector3>>("passiveCenters");
            Assert.That(centers.Length, Is.EqualTo(topology.CellCount));
            for (int i = 0; i < centers.Length; i++)
                AssertVectorBits(centers[i], topology.CellDirections[i], $"Gathered topology center {i}");
            Assert.That(ReadRuntimeField<NativeArray<int>>("passiveNeighbors").ToArray(), Is.EqualTo(topology.Neighbors6));
            Assert.That(ReadRuntimeField<NativeArray<byte>>("passiveNeighborCounts").ToArray(), Is.EqualTo(topology.NeighborCounts));
            Assert.That(ReadRuntimeField<NativeArray<byte>>("passiveLayerCounts").ToArray(), Is.EqualTo(reference.ActiveLayerCountByCell));
        }

        private T ReadRuntimeField<T>(string name) => (T)typeof(GeodesicBiologyRuntime).GetField(name, Private).GetValue(Runtime);

        public void Dispose()
        {
            State.Dispose();
            Runtime.Clear();
            UnityEngine.Object.DestroyImmediate(root);
        }
    }
}
