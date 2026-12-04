using System;
using NUnit.Framework;
using UnityEngine;
using Runtime = GeodesicBiologyRuntime;
using RadialMode = PassiveRadialPoseExecutionMode;

public sealed partial class GeodesicPassiveBurstParityTests
{
    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [Category("P2bRadialPose")]
    public void RadialPoseModesMatchExactlyAcrossMovementReplay(int horizontalMode)
    {
        var horizontal = (PassiveMovementExecutionMode)horizontalMode;
        if (horizontalMode >= (int)PassiveMovementExecutionMode.BurstSequential) RequireBurst();
        using var reference = new Fixture(horizontal, population: 12);
        using var optimized = new Fixture(horizontal, population: 12);
        reference.Runtime.SetPassiveRadialPoseMode(RadialMode.ReferenceManaged);
        optimized.Runtime.SetPassiveRadialPoseMode(RadialMode.OptimizedManaged);
        reference.PrepareRadialCases();
        optimized.PrepareRadialCases();

        int step = 0;
        void MoveBoth(float dt)
        {
            reference.Move(dt);
            optimized.Move(dt);
            AssertRadialReplay(optimized, reference, $"{horizontal}, step {++step}, dt {dt:R}");
        }

        var before = reference.State.Position[3];
        MoveBoth(0f);
        Assert.That(reference.State.Position[3], Is.EqualTo(before));
        Assert.That(optimized.Runtime.MovementPerformance.PassiveRadialFullPaths, Is.Zero);
        AssertExactFloat(reference.State.PassiveVisualRadius[3], float.PositiveInfinity, "Zero dt leaves malformed radius");

        MoveBoth(.04f);
        Assert.That(optimized.Runtime.LastMovementKinematicsSeconds, Is.Zero);
        var work = optimized.Runtime.MovementPerformance;
        Assert.That(work.PassiveRadialFastPaths, Is.GreaterThan(0));
        Assert.That(work.PassiveRadialFullPaths, Is.GreaterThan(0));
        Assert.That(work.PassiveRadialRepairs, Is.GreaterThanOrEqualTo(4));
        Assert.That(work.PassiveRadialFastPaths + work.PassiveRadialFullPaths, Is.EqualTo(12));
        Assert.That(work.PassiveRadialRepairs, Is.EqualTo(reference.Runtime.MovementPerformance.PassiveRadialRepairs));
        Assert.That(reference.Runtime.MovementPerformance.PassiveRadialFastPaths, Is.Zero);
        Assert.That(optimized.State.PassiveVisualRadius[2], Is.GreaterThan(optimized.TargetRadius(2) - .25f)
            .And.LessThan(optimized.TargetRadius(2)));
        AssertExactFloat(optimized.State.PassiveVisualRadius[6], optimized.TargetRadius(6), "Radius reached target");
        Assert.That(optimized.State.CurrentOceanLayerIndex[8] != 0 || optimized.State.CurrentOceanLayerIndex[9] != 1, Is.True);
        Assert.That(optimized.State.PassiveMovementSequence[8], Is.GreaterThanOrEqualTo(2u));

        before = reference.State.Position[4];
        var beforeLocal = reference.LocalPose(4);
        reference.MovePlanetForRadialReplay();
        optimized.MovePlanetForRadialReplay();
        MoveBoth(0f);
        Assert.That(optimized.State.Position[4], Is.EqualTo(before));
        MoveBoth(.01f);
        Assert.That(optimized.Runtime.LastMovementKinematicsSeconds, Is.Zero);
        AssertExactVector(optimized.LocalPose(4), beforeLocal, "Settled local pose after planet transform");
        Assert.That(optimized.State.Position[4], Is.Not.EqualTo(before));

        MoveBoth(.06f);
        var horizontalWork = optimized.Runtime.MovementPerformance.PassiveHorizontal;
        Assert.That(SelectedBatches(horizontalWork, horizontal), Is.EqualTo(1));
        Assert.That(horizontalWork.ReferenceFallbackBatches + horizontalWork.StagedFallbackBatches, Is.Zero);
        Assert.That(horizontalWork.Crossings, Is.GreaterThan(0));
        Assert.That(horizontalWork.CoastRejections, Is.GreaterThan(0));
        Assert.That(horizontalWork.LayerRemaps, Is.GreaterThan(0));

        var timesteps = new[] { .013f, .03125f, .0763f, .1f, 0f, .253f, .625f };
        for (int tick = 0; tick < 224; tick++)
        {
            if (tick == 23)
            {
                reference.SwapBackAndGrow(70);
                optimized.SwapBackAndGrow(70);
            }
            if (tick == 43)
            {
                reference.Runtime.DetailedPerformanceEnabled = false;
                optimized.Runtime.DetailedPerformanceEnabled = false;
            }
            if (tick == 67)
            {
                reference.SwapBackAndGrow(70);
                optimized.SwapBackAndGrow(70);
            }
            MoveBoth(timesteps[tick % timesteps.Length]);
        }
        Assert.That(optimized.State.PassiveWanderSequence[0], Is.GreaterThan(1u));

        reference.RegenerateRadialWorld(horizontal, RadialMode.ReferenceManaged);
        optimized.RegenerateRadialWorld(horizontal, RadialMode.OptimizedManaged);
        MoveBoth(.04f);
        MoveBoth(.06f);
        Assert.That(SelectedBatches(optimized.Runtime.MovementPerformance.PassiveHorizontal, horizontal), Is.EqualTo(1));
        Assert.That(optimized.Runtime.MovementPerformance.PassiveRadialFastPaths, Is.GreaterThan(0));
    }

    private static void AssertRadialReplay(Fixture actual, Fixture expected, string context)
    {
        Assert.That(actual.State.Count, Is.EqualTo(expected.State.Count), context);
        Assert.That(actual.State.StructuralVersion, Is.EqualTo(expected.State.StructuralVersion), context);
        AssertExactFloat(actual.Runtime.LastMovementKinematicsSeconds, expected.Runtime.LastMovementKinematicsSeconds, context);
        Assert.That(actual.Runtime.MovementPerformance.PassiveRadialRepairs,
            Is.EqualTo(expected.Runtime.MovementPerformance.PassiveRadialRepairs), context);
        for (int i = 0; i < actual.State.Count; i++)
        {
            var a = actual.State;
            var b = expected.State;
            string slot = $"{context}, slot {i}";
            AssertExactVector(a.PassiveDriftDirection[i], b.PassiveDriftDirection[i], slot + " direction");
            AssertExactVector(a.PassiveDriftTangent[i], b.PassiveDriftTangent[i], slot + " tangent");
            AssertExactFloat(a.PassiveVisualRadius[i], b.PassiveVisualRadius[i], slot + " radius");
            AssertExactVector(actual.LocalPose(i), expected.LocalPose(i), slot + " local pose");
            AssertExactVector(a.Position[i], b.Position[i], slot + " world pose");
            AssertExactFloat(a.PassiveWanderRate[i], b.PassiveWanderRate[i], slot + " wander rate");
            AssertExactFloat(a.PassiveTargetWanderRate[i], b.PassiveTargetWanderRate[i], slot + " target wander rate");
            AssertExactFloat(a.NextPassiveVerticalDriftTime[i], b.NextPassiveVerticalDriftTime[i], slot + " vertical deadline");
            AssertExactFloat(a.NextPassiveWanderUpdateTime[i], b.NextPassiveWanderUpdateTime[i], slot + " wander deadline");
            AssertExactFloat(a.MovementSeed[i], b.MovementSeed[i], slot + " movement seed");
            Assert.That((a.GeodesicCellIndex[i], a.CurrentOceanLayerIndex[i], a.PreferredOceanLayerIndex[i], a.Locomotion[i],
                a.PassiveMovementSequence[i], a.PassiveWanderSequence[i]),
                Is.EqualTo((b.GeodesicCellIndex[i], b.CurrentOceanLayerIndex[i], b.PreferredOceanLayerIndex[i], b.Locomotion[i],
                    b.PassiveMovementSequence[i], b.PassiveWanderSequence[i])), slot);
        }
    }

    private static void AssertExactFloat(float actual, float expected, string context)
    {
        int actualBits = BitConverter.SingleToInt32Bits(actual);
        int expectedBits = BitConverter.SingleToInt32Bits(expected);
        if (actualBits != expectedBits)
            Assert.Fail($"{context}: expected {expected:R} (0x{expectedBits:X8}), got {actual:R} (0x{actualBits:X8})");
    }

    private static void AssertExactVector(Vector3 actual, Vector3 expected, string context)
    {
        AssertExactFloat(actual.x, expected.x, context + ".x");
        AssertExactFloat(actual.y, expected.y, context + ".y");
        AssertExactFloat(actual.z, expected.z, context + ".z");
    }

    private sealed partial class Fixture
    {
        internal float TargetRadius(int i) => Grid.LayerCenterRadius[Grid.GetNodeIndex(
            State.GeodesicCellIndex[i], State.CurrentOceanLayerIndex[i])];

        internal Vector3 LocalPose(int i) => State.PassiveDriftDirection[i] * State.PassiveVisualRadius[i];

        internal void MovePlanetForRadialReplay()
        {
            root.transform.SetPositionAndRotation(new Vector3(9f, -3f, 1.25f), Quaternion.Euler(12f, -41f, 32f));
            root.transform.localScale = new Vector3(1.2f, .75f, 1.6f);
        }

        internal void PrepareRadialCases()
        {
            for (int i = 2; i < State.Count; i++)
            {
                Vector3 direction = Grid.SourceTopology.CellDirections[State.GeodesicCellIndex[i]];
                State.PassiveDriftDirection[i] = direction;
                State.PassiveDriftTangent[i] = GeodesicBiologyRuntime.CreateInitialPassiveTangent(direction, (uint)i);
                State.PassiveVisualRadius[i] = TargetRadius(i);
                State.NextPassiveVerticalDriftTime[i] = 100f;
            }
            State.PassiveVisualRadius[2] -= .25f;
            State.PassiveDriftDirection[3] = new Vector3(float.NaN, 0f, 0f);
            State.PassiveDriftTangent[3] = new Vector3(0f, float.PositiveInfinity, 0f);
            State.PassiveVisualRadius[3] = float.PositiveInfinity;
            State.PassiveDriftDirection[5] *= 2f;
            State.PassiveDriftTangent[5] = Vector3.zero;
            State.PassiveVisualRadius[5] = -0f;
            State.PassiveVisualRadius[6] -= .001f;
            State.Position[7] = new Vector3(float.NaN, float.NegativeInfinity, 0f);
            State.PassiveDriftDirection[7] = Vector3.zero;
            State.PassiveVisualRadius[7] = float.NaN;
            for (int i = 8; i <= 9; i++)
            {
                State.GeodesicCellIndex[i] = 0;
                State.CurrentOceanLayerIndex[i] = i - 8;
                State.MovementSeed[i] = .125f;
                State.NextPassiveVerticalDriftTime[i] = .02f;
            }
        }

        internal void RegenerateRadialWorld(PassiveMovementExecutionMode horizontal, RadialMode radial)
        {
            Runtime.Clear();
            Assert.That(Runtime.PassiveRadialPoseMode, Is.EqualTo(RadialMode.OptimizedManaged));
            Assert.That(Runtime.PassiveNativeStagingBytes + Runtime.PassiveWorldMirrorBytes, Is.Zero);
            State.Reset();
            agents.Clear();
            nextOrdinal = 0;
            var topology = GeodesicGridTopology.Build(2);
            var oceanMask = new bool[topology.CellCount];
            var floors = new float[topology.CellCount];
            Array.Fill(oceanMask, true);
            Array.Fill(floors, 7.9f);
            Grid = new GeodesicOceanLayerGrid(topology, new GeodesicTransportGraph(topology),
                oceanMask, floors, 8.3f, 1, new[] { 0f, 1f });
            typeof(GeodesicBiologyRuntime).GetField("planet", Private).SetValue(Runtime, root.GetComponent<PlanetGenerator>());
            typeof(GeodesicBiologyRuntime).GetField("grid", Private).SetValue(Runtime, Grid);
            Runtime.SetPassiveMovementOptions(new PassiveMovementOptions { Mode = horizontal, BatchSize = 64 });
            Runtime.SetPassiveRadialPoseMode(radial);
            Runtime.DetailedPerformanceEnabled = true;
            while (State.Count < 12) AddResident(forceBoundaryStarts: false);
        }
    }
}
