using System;
using System.Text;
using NUnit.Framework;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using Kernel = GeodesicBiologyRuntime.PassiveHorizontalJob;
using Runtime = GeodesicBiologyRuntime;

public sealed partial class GeodesicPassiveBurstParityTests
{
    [TestCase("grazing coast", 0f, -.1f, 1.8f, 0)]
    [TestCase("zero wander", .1f, 0f, 0f, 2)]
    [TestCase("short interpolation", .1f, -.1f, 1.8f, 0)]
    [TestCase("catch-up interpolation", 1.05f, -.1f, 1.8f, 0)]
    [TestCase("catch-up failing slot", 1.05f, -.1f, 1.8f, 2)]
    [TestCase("projection quotient", 0f, 0f, 0f, 0)]
    public void ArithmeticCheckpointsMatchCompiledBurst(string scenario, float elapsed, float current, float target, int slot)
    {
        RequireBurst();
        using var managed = new NativeArray<ProbeValue>((int)Checkpoint.Count, Allocator.TempJob);
        using var compiled = new NativeArray<ProbeValue>((int)Checkpoint.Count, Allocator.TempJob);
        // Use the reported float operands and reconstructed intermediate vectors as fixed inputs.
        // Changes in one probe cannot shift the inputs to other probes.
        bool projectionQuotient = elapsed == 0f && current == 0f;
        bool coast = elapsed == 0f && !projectionQuotient;
        int substeps = Mathf.Clamp(Mathf.CeilToInt(elapsed / Runtime.PassiveKinematicsIntervalSeconds), 1, 8);
        int integrationValues = substeps * (int)IntegrationStage.Count;
        using var managedIntegration = new NativeArray<Vector3>(integrationValues, Allocator.TempJob);
        using var compiledIntegration = new NativeArray<Vector3>(integrationValues, Allocator.TempJob);
        var job = new ArithmeticProbeJob
        {
            Elapsed = elapsed, Current = current, Target = target, Epsilon = Mathf.Epsilon,
            IntegrationDt = elapsed / substeps, Substeps = substeps,
            Direction = slot == 2 ? new Vector3(.423585176f, .5676041f, .7059753f) : new Vector3(.4242641f, .565685451f, .707106769f),
            Tangent = slot == 2 ? new Vector3(-.264695734f, .8228877f, -.502784252f) : new Vector3(.1582121f, .7225522f, -.672969043f),
            Vector = coast ? new Vector3(.7074604f, .706752956f, 0f) : new Vector3(-.264695734f, .8228877f, -.502784252f),
            Normal = coast ? new Vector3(.707106769f, -.707106769f, 0f) : new Vector3(.423532248f, .567768693f, .705874741f),
            NormalizationInput = coast ? new Vector3(.706752956f, .7074604f, 0f) : new Vector3(-.264780432f, .822774172f, -.502925396f),
            Values = managed, Integration = managedIntegration
        };
        if (projectionQuotient)
        {
            job.Vector = Vector3.right;
            job.Normal = new Vector3(7f, 1f, 0f);
        }
        job.Execute();
        job.Values = compiled;
        job.Integration = compiledIntegration;
        job.Run();
        Assert.That(managed[(int)Checkpoint.ExecutedWithBurst].Rounded, Is.Zero, "Managed execution proof");
        Assert.That(compiled[(int)Checkpoint.ExecutedWithBurst].Rounded, Is.EqualTo(1f), "Compiled Burst execution proof");

        var report = new StringBuilder(FormattableString.Invariant(
            $"{scenario}, slot {slot}, elapsed {elapsed:R}, current {current:R}, target {target:R}, compiled proof 1/0"));
        int productionDifferences = 0;
        for (int i = 1; i < (int)Checkpoint.Count; i++)
        {
            var checkpoint = (Checkpoint)i;
            var expected = managed[i];
            var actual = compiled[i];
            int expectedBits = BitConverter.SingleToInt32Bits(expected.Rounded);
            int actualBits = BitConverter.SingleToInt32Bits(actual.Rounded);
            bool production = i >= (int)Checkpoint.KernelWanderRate && i <= (int)Checkpoint.KernelProjectedZ;
            if (production && expectedBits != actualBits) productionDifferences++;
            AppendFloatDifference(report, checkpoint.ToString(), expected.Rounded, actual.Rounded, expectedBits, actualBits);
            if (expected.Evaluated != actual.Evaluated)
            {
                report.Append(FormattableString.Invariant(
                    $", before float store {expected.Evaluated:R} vs {actual.Evaluated:R}, abs {Math.Abs(expected.Evaluated - actual.Evaluated):R}"));
            }
        }
        if (elapsed > 0f)
        {
            report.AppendLine().Append(FormattableString.Invariant($"Integration differences, substep dt {job.IntegrationDt:R}"));
            for (int i = 0; i < integrationValues; i++)
            {
                var stage = (IntegrationStage)(i % (int)IntegrationStage.Count);
                string field = $"substep {i / (int)IntegrationStage.Count + 1}, {stage}";
                int differences = AppendVectorDifferences(report, field, managedIntegration[i], compiledIntegration[i]);
                if (stage == IntegrationStage.Cross || stage == IntegrationStage.Direction || stage == IntegrationStage.Tangent)
                    productionDifferences += differences;
            }
        }
        TestContext.WriteLine(report.ToString());
        Assert.That(productionDifferences, Is.Zero, report.ToString());
        AssertVectorBits(RecordedVector(compiled, Checkpoint.KernelCrossX), Vector3.Cross(job.Normal, job.Vector), "Compiled cross vs Unity");
        if (projectionQuotient)
            AssertVectorBits(RecordedVector(compiled, Checkpoint.KernelProjectedX),
                Vector3.ProjectOnPlane(job.Vector, job.Normal), "Compiled projection quotient vs Unity");
    }

    private static Vector3 RecordedVector(NativeArray<ProbeValue> values, Checkpoint first) =>
        new Vector3(values[(int)first].Rounded, values[(int)first + 1].Rounded, values[(int)first + 2].Rounded);

    [Test]
    public void FirstDuePackedBatchReportsArithmeticDifferences()
    {
        RequireBurst();
        const float firstFrameDt = .04f, dueFrameDt = .06f;
        const float elapsed = Runtime.PassiveKinematicsIntervalSeconds;
        using var oracle = new Fixture(PassiveMovementExecutionMode.ReferenceManaged);
        using var oracleHorizontalOnly = new Fixture(PassiveMovementExecutionMode.ReferenceManaged);
        using var staged = new Fixture(PassiveMovementExecutionMode.StagedManaged);
        using var burst = new Fixture(PassiveMovementExecutionMode.BurstSequential);
        using var parallel = new Fixture(PassiveMovementExecutionMode.BurstParallel);
        foreach (var fixture in new[] { oracle, oracleHorizontalOnly, staged, burst, parallel })
        {
            fixture.Move(firstFrameDt);
            Assert.That(fixture.Runtime.LastMovementKinematicsSeconds, Is.Zero, "Idle first frame");
        }
        AssertSlot(oracleHorizontalOnly, oracle, 0, "Reference idle-frame state before horizontal replay");
        var (referenceInput, referenceOutput) = oracleHorizontalOnly.ReplayReferenceHorizontalSlot(dueFrameDt, elapsed);
        foreach (var fixture in new[] { oracle, staged, burst, parallel })
        {
            fixture.Move(dueFrameDt);
            AssertBits(fixture.Runtime.LastMovementKinematicsSeconds, elapsed, "First due interval");
        }
        Assert.That(oracle.Runtime.MovementPerformance.PassiveHorizontal.ReferenceBatches, Is.EqualTo(1));

        // Gather finishes before dispatch, and Execute reads the saved input without mutating it.
        var (input, stagedOutput) = staged.ReadFirstHorizontalSlot(PassiveMovementExecutionMode.StagedManaged);
        var (burstInput, burstOutput) = burst.ReadFirstHorizontalSlot(PassiveMovementExecutionMode.BurstSequential);
        var (parallelInput, parallelOutput) = parallel.ReadFirstHorizontalSlot(PassiveMovementExecutionMode.BurstParallel);
        Assert.That(stagedOutput.ExecutedWithBurst, Is.Zero);
        Assert.That(burstOutput.ExecutedWithBurst, Is.EqualTo(1));
        Assert.That(parallelOutput.ExecutedWithBurst, Is.EqualTo(1));
        Assert.That(input.Cell, Is.Zero, "Slot 0 starts beside the fixture's single land cell");
        AssertPackedProbeInput(input, referenceInput, "Staged Managed");
        AssertPackedProbeInput(burstInput, referenceInput, "Burst Sequential");
        AssertPackedProbeInput(parallelInput, referenceInput, "Burst Parallel");
        foreach (var fixture in new[] { staged, burst, parallel }) fixture.AssertGatheredTopologyMatches(oracleHorizontalOnly.Grid);

        var grid = oracleHorizontalOnly.Grid;
        var topology = grid.SourceTopology;
        int land = topology.Neighbors6[input.Cell * 6];
        Vector3 referenceDirection = input.Direction, referenceTangent = input.Tangent;
        Runtime.AdvancePassiveKinematics(ref referenceDirection, ref referenceTangent,
            Runtime.EvolvePassiveWanderRate(input.WanderRate, input.TargetWanderRate, elapsed), elapsed);
        // The fixture masks a single land cell. Only replay this branch if both actual jobs rejected it without crossing.
        bool traceCoast = stagedOutput.CoastRejections == 1 && burstOutput.CoastRejections == 1
            && stagedOutput.Crossings == 0 && burstOutput.Crossings == 0
            && grid.ActiveLayerCountByCell[land] == 0
            && Runtime.FindCloserRealNeighbor(input.Cell, referenceDirection, topology.CellDirections,
                topology.Neighbors6, topology.NeighborCounts) == land;
        int traceLength = (int)IntegrationStage.Count + (traceCoast ? (int)CoastStage.Count : 0);
        using var managedTrace = new NativeArray<Vector3>(traceLength, Allocator.TempJob);
        using var burstTrace = new NativeArray<Vector3>(traceLength, Allocator.TempJob);
        using var managedValues = new NativeArray<ProbeValue>((int)Checkpoint.Count, Allocator.TempJob);
        using var burstValues = new NativeArray<ProbeValue>((int)Checkpoint.Count, Allocator.TempJob);
        var job = new ArithmeticProbeJob
        {
            Elapsed = elapsed, IntegrationDt = elapsed, Substeps = 1, Epsilon = Mathf.Epsilon,
            Current = input.WanderRate, Target = input.TargetWanderRate,
            Direction = input.Direction, Tangent = input.Tangent, TraceOnly = true,
            TraceCoast = traceCoast, Ocean = topology.CellDirections[input.Cell], Land = topology.CellDirections[land],
            Values = managedValues, Integration = managedTrace
        };
        job.Execute();
        job.Values = burstValues;
        job.Integration = burstTrace;
        job.Run();
        Assert.That(managedValues[(int)Checkpoint.ExecutedWithBurst].Rounded, Is.Zero);
        Assert.That(burstValues[(int)Checkpoint.ExecutedWithBurst].Rounded, Is.EqualTo(1f));

        var report = new StringBuilder(FormattableString.Invariant(
            $"Step 2, frame dt {dueFrameDt:R}, elapsed {elapsed:R}, substeps {job.Substeps}, integration dt {job.IntegrationDt:R}, projection epsilon {job.Epsilon:R}"));
        report.AppendLine().Append($"Packed slot 0, cell {input.Cell}, layer {input.Layer}, staged/Sequential/Parallel compiled proof 0/1/1, zero fallbacks");
        report.AppendLine().Append("Repaired operands and staged topology mirrors match the Reference horizontal-only replay");
        report.AppendLine().Append(FormattableString.Invariant(
            $"Repaired direction {input.Direction.ToString("R")}, tangent {input.Tangent.ToString("R")}, wander {input.WanderRate:R}, target {input.TargetWanderRate:R}"));
        for (int neighborSlot = 0; neighborSlot < topology.NeighborCounts[input.Cell]; neighborSlot++)
        {
            int neighbor = topology.Neighbors6[input.Cell * 6 + neighborSlot];
            report.AppendLine().Append($"Neighbor {neighborSlot}, cell {neighbor}, center {topology.CellDirections[neighbor].ToString("R")}, active layers {grid.ActiveLayerCountByCell[neighbor]}");
        }
        report.AppendLine().Append($"Coast rejections staged/Burst {stagedOutput.CoastRejections}/{burstOutput.CoastRejections}, coast replay {traceCoast}");
        report.AppendLine().Append($"Horizontal output cell/layer Reference {referenceOutput.Cell}/{referenceOutput.Layer}, Staged {stagedOutput.Cell}/{stagedOutput.Layer}, "
            + $"Sequential {burstOutput.Cell}/{burstOutput.Layer}, Parallel {parallelOutput.Cell}/{parallelOutput.Layer}");
        AppendReferenceTrace(report, referenceInput, referenceOutput, elapsed, job.Ocean, job.Land, traceCoast, managedTrace);
        AppendVectorDifferences(report, "Actual Reference advance vs staged replay Direction", referenceDirection, managedTrace[(int)IntegrationStage.Direction]);
        AppendVectorDifferences(report, "Actual Reference advance vs staged replay Tangent", referenceTangent, managedTrace[(int)IntegrationStage.Tangent]);
        report.AppendLine().Append("Staged vs Burst replay, in execution order");
        foreach (var checkpoint in new[] { Checkpoint.KernelWanderRate, Checkpoint.TurnAngle, Checkpoint.TravelAngle })
        {
            float expected = managedValues[(int)checkpoint].Rounded;
            float actual = burstValues[(int)checkpoint].Rounded;
            int expectedBits = BitConverter.SingleToInt32Bits(expected);
            int actualBits = BitConverter.SingleToInt32Bits(actual);
            if (expectedBits != actualBits)
                AppendFloatDifference(report, checkpoint.ToString(), expected, actual, expectedBits, actualBits);
        }
        for (int i = 0; i < (int)IntegrationStage.Count; i++)
            AppendVectorDifferences(report, ((IntegrationStage)i).ToString(), managedTrace[i], burstTrace[i]);
        for (int i = (int)IntegrationStage.Count; i < traceLength; i++)
            AppendVectorDifferences(report, ((CoastStage)(i - (int)IntegrationStage.Count)).ToString(), managedTrace[i], burstTrace[i]);
        AppendVectorDifferences(report, "Actual staged vs Burst post-traverse Direction", stagedOutput.Direction, burstOutput.Direction);
        AppendVectorDifferences(report, "Actual staged vs Burst post-traverse Tangent", stagedOutput.Tangent, burstOutput.Tangent);
        AppendVectorDifferences(report, "Actual Sequential vs Parallel post-traverse Direction", burstOutput.Direction, parallelOutput.Direction);
        AppendVectorDifferences(report, "Actual Sequential vs Parallel post-traverse Tangent", burstOutput.Tangent, parallelOutput.Tangent);
        AppendVectorDifferences(report, "Original Reference loop vs actual staged post-traverse Direction", referenceOutput.Direction, stagedOutput.Direction);
        AppendVectorDifferences(report, "Original Reference loop vs actual staged post-traverse Tangent", referenceOutput.Tangent, stagedOutput.Tangent);
        if (traceCoast)
        {
            int direction = (int)IntegrationStage.Count + (int)CoastStage.NudgedDirection;
            int tangent = (int)IntegrationStage.Count + (int)CoastStage.AlignedTangent;
            AppendVectorDifferences(report, "Actual staged vs staged coast replay Direction", stagedOutput.Direction, managedTrace[direction]);
            AppendVectorDifferences(report, "Actual staged vs staged coast replay Tangent", stagedOutput.Tangent, managedTrace[tangent]);
            AppendVectorDifferences(report, "Actual Burst vs Burst coast replay Direction", burstOutput.Direction, burstTrace[direction]);
            AppendVectorDifferences(report, "Actual Burst vs Burst coast replay Tangent", burstOutput.Tangent, burstTrace[tangent]);
        }
        AppendAfterMovementDifferences(report, "Reference", referenceOutput, oracle);
        AppendAfterMovementDifferences(report, "Staged Managed", stagedOutput, staged);
        AppendAfterMovementDifferences(report, "Burst Sequential", burstOutput, burst);
        AppendAfterMovementDifferences(report, "Burst Parallel", parallelOutput, parallel);
        TestContext.WriteLine(report.ToString());
    }

    private static void AssertPackedProbeInput(Runtime.PassiveHorizontalInput actual, Runtime.PassiveHorizontalInput expected, string mode)
    {
        Assert.That(actual.Cell, Is.EqualTo(expected.Cell), $"{mode} input cell");
        Assert.That(actual.Layer, Is.EqualTo(expected.Layer), $"{mode} input layer");
        AssertVectorBits(actual.Direction, expected.Direction, $"{mode} repaired input Direction");
        AssertVectorBits(actual.Tangent, expected.Tangent, $"{mode} repaired input Tangent");
        AssertBits(actual.WanderRate, expected.WanderRate, $"{mode} input WanderRate");
        AssertBits(actual.TargetWanderRate, expected.TargetWanderRate, $"{mode} input TargetWanderRate");
    }

    private static void AppendAfterMovementDifferences(StringBuilder report, string mode, Runtime.PassiveHorizontalOutput horizontal, Fixture fixture)
    {
        AppendVectorDifferences(report, $"{mode}, horizontal output vs packed after movement Direction", horizontal.Direction, fixture.State.PassiveDriftDirection[0]);
        AppendVectorDifferences(report, $"{mode}, horizontal output vs packed after movement Tangent", horizontal.Tangent, fixture.State.PassiveDriftTangent[0]);
    }

    private static void AppendReferenceTrace(StringBuilder report, Runtime.PassiveHorizontalInput input,
        Runtime.PassiveHorizontalOutput horizontal, float elapsed, Vector3 ocean, Vector3 land,
        bool traceCoast, NativeArray<Vector3> staged)
    {
        float rate = Runtime.EvolvePassiveWanderRate(input.WanderRate, input.TargetWanderRate, elapsed);
        float turn = Mathf.Clamp(rate, -Runtime.PassiveMaximumWanderRateRadiansPerSecond,
            Runtime.PassiveMaximumWanderRateRadiansPerSecond) * elapsed;
        Vector3 side = Vector3.Cross(input.Direction, input.Tangent);
        Vector3 turnInput = input.Tangent + side * turn;
        Vector3 turned = turnInput.normalized;
        float travel = Runtime.PassiveAngularSpeedRadiansPerSecond * elapsed;
        Vector3 advanceInput = input.Direction + turned * travel;
        Vector3 direction = advanceInput.normalized;
        Vector3 projected = Vector3.ProjectOnPlane(turned, direction);
        Vector3 tangent = projected.normalized;
        var integration = new[] { side, turnInput, turned, advanceInput, direction, projected, tangent };
        report.AppendLine().Append("Reference vs staged replay, in execution order");
        for (int i = 0; i < integration.Length; i++)
            AppendVectorDifferences(report, ((IntegrationStage)i).ToString(), integration[i], staged[i]);
        if (!traceCoast) return;

        Vector3 bisector = (land - ocean).normalized;
        float penetration = Vector3.Dot(direction, bisector);
        if (penetration > 0f) direction = (direction - 2f * penetration * bisector).normalized;
        Vector3 boundary = Vector3.ProjectOnPlane(bisector, direction);
        Vector3 reflected = tangent;
        if (boundary.sqrMagnitude > 1e-10f)
        {
            Vector3 normal = boundary;
            normal.Normalize();
            reflected = (tangent - 2f * Vector3.Dot(tangent, normal) * normal).normalized;
        }
        Vector3 nudged = (direction + ocean * 1e-7f).normalized;
        Vector3 aligned = Vector3.ProjectOnPlane(reflected, nudged).normalized;
        var coast = new[] { bisector, new Vector3(penetration, 0f, 0f), direction, boundary, reflected, nudged,
            Vector3.ProjectOnPlane(reflected, nudged), aligned };
        for (int i = 0; i < coast.Length; i++)
            AppendVectorDifferences(report, ((CoastStage)i).ToString(), coast[i], staged[integration.Length + i]);
        AppendVectorDifferences(report, "Original Reference loop vs Reference coast replay Direction", horizontal.Direction, nudged);
        AppendVectorDifferences(report, "Original Reference loop vs Reference coast replay Tangent", horizontal.Tangent, aligned);
    }

    private static int AppendVectorDifferences(StringBuilder report, string field, Vector3 expected, Vector3 actual)
    {
        int differences = 0;
        for (int component = 0; component < 3; component++)
        {
            int expectedBits = BitConverter.SingleToInt32Bits(expected[component]);
            int actualBits = BitConverter.SingleToInt32Bits(actual[component]);
            if (expectedBits == actualBits) continue;
            char axis = "xyz"[component];
            AppendFloatDifference(report, $"{field}.{axis}", expected[component], actual[component], expectedBits, actualBits);
            differences++;
        }
        return differences;
    }

    private static void AppendFloatDifference(StringBuilder report, string field, float expected, float actual,
        int expectedBits, int actualBits)
    {
        report.AppendLine().Append(FormattableString.Invariant(
            $"{field}: expected {expected:R} (0x{expectedBits:X8}), actual {actual:R} (0x{actualBits:X8})"));
        report.Append(FormattableString.Invariant(
            $", abs {Math.Abs((double)expected - actual):R}, ULPs {Math.Abs(OrderedBits(expectedBits) - OrderedBits(actualBits))}"));
    }

    private enum Checkpoint
    {
        ExecutedWithBurst,
        ClampedTarget, Response, InterpolationDelta, InterpolationProduct, UnityWanderRate,
        DotX, DotY, DotZ, DotSum, UnityDot,
        CrossX, CrossY, CrossZ,
        SquareX, SquareY, SquareZ, SquaredSum, SquareRoot, UnityMagnitude,
        UnityDivisionX, UnityDivisionY, UnityDivisionZ,
        ProjectionNormalSquared, ProjectionScale, ProjectionProductX, ProjectionProductY, ProjectionProductZ,
        KernelWanderRate, KernelMagnitude, KernelNormalizedX, KernelNormalizedY, KernelNormalizedZ,
        KernelCrossX, KernelCrossY, KernelCrossZ,
        KernelProjectedX, KernelProjectedY, KernelProjectedZ,
        TurnAngle, TravelAngle,
        Count
    }

    private enum IntegrationStage
    {
        Cross, TurnInput, TurnedTangent, AdvanceInput, Direction, ProjectedTangent, Tangent, Count
    }

    private enum CoastStage
    {
        Bisector, Penetration, ReflectedDirection, BoundaryNormal, ReflectedTangent, NudgedDirection, ProjectedCoastTangent, AlignedTangent, Count
    }

    private struct ProbeValue
    {
        internal double Evaluated;
        internal float Rounded;
    }

    [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Strict, FloatPrecision = FloatPrecision.Standard)]
    private struct ArithmeticProbeJob : IJob
    {
        internal float Elapsed, Current, Target, Epsilon, IntegrationDt;
        internal int Substeps;
        internal Vector3 Vector, Normal, NormalizationInput;
        internal Vector3 Direction, Tangent, Ocean, Land;
        internal bool TraceOnly, TraceCoast;
        [WriteOnly] internal NativeArray<ProbeValue> Values;
        [WriteOnly] internal NativeArray<Vector3> Integration;

        public void Execute()
        {
            byte compiled = 1;
            MarkManaged(ref compiled);
            Record(Checkpoint.ExecutedWithBurst, compiled);
            float wander = Kernel.EvolveWanderRate(Current, Target, Elapsed);
            Record(Checkpoint.KernelWanderRate, wander);
            if (TraceOnly)
            {
                CaptureIntegration(wander);
                return;
            }

            float target = Mathf.Clamp(Target, -Runtime.PassiveMaximumWanderRateRadiansPerSecond,
                Runtime.PassiveMaximumWanderRateRadiansPerSecond);
            float response = Mathf.Clamp01(Mathf.Max(0f, Elapsed) / Runtime.PassiveWanderResponseSeconds);
            Record(Checkpoint.ClampedTarget, target);
            Record(Checkpoint.Response, response);
            Record(Checkpoint.InterpolationDelta, target - Current);
            Record(Checkpoint.InterpolationProduct, (target - Current) * response);
            Record(Checkpoint.UnityWanderRate, Runtime.EvolvePassiveWanderRate(Current, Target, Elapsed));

            Record(Checkpoint.DotX, Vector.x * Normal.x);
            Record(Checkpoint.DotY, Vector.y * Normal.y);
            Record(Checkpoint.DotZ, Vector.z * Normal.z);
            Record(Checkpoint.DotSum, Vector.x * Normal.x + Vector.y * Normal.y + Vector.z * Normal.z);
            Record(Checkpoint.UnityDot, Vector3.Dot(Vector, Normal));
            RecordVector(Checkpoint.CrossX, Vector3.Cross(Normal, Vector));

            var value = NormalizationInput;
            Record(Checkpoint.SquareX, value.x * value.x);
            Record(Checkpoint.SquareY, value.y * value.y);
            Record(Checkpoint.SquareZ, value.z * value.z);
            double squared = value.x * value.x + value.y * value.y + value.z * value.z;
            Record(Checkpoint.SquaredSum, squared);
            Record(Checkpoint.SquareRoot, Math.Sqrt(squared));
            float magnitude = value.magnitude;
            Record(Checkpoint.UnityMagnitude, magnitude);
            Record(Checkpoint.UnityDivisionX, value.x / magnitude);
            Record(Checkpoint.UnityDivisionY, value.y / magnitude);
            Record(Checkpoint.UnityDivisionZ, value.z / magnitude);

            float square = Vector3.Dot(Normal, Normal);
            float scale = Vector3.Dot(Vector, Normal) / square;
            Record(Checkpoint.ProjectionNormalSquared, square);
            Record(Checkpoint.ProjectionScale, scale);
            Record(Checkpoint.ProjectionProductX, Normal.x * scale);
            Record(Checkpoint.ProjectionProductY, Normal.y * scale);
            Record(Checkpoint.ProjectionProductZ, Normal.z * scale);

            Record(Checkpoint.KernelMagnitude, Kernel.Magnitude(value));
            RecordVector(Checkpoint.KernelNormalizedX, Kernel.Normalize(value));
            RecordVector(Checkpoint.KernelCrossX, Kernel.Cross(Normal, Vector));
            RecordVector(Checkpoint.KernelProjectedX, Kernel.ProjectOnPlane(Vector, Normal, Epsilon));
            CaptureIntegration(wander);
        }

        private void CaptureIntegration(float wander)
        {
            float turnAngle = Mathf.Clamp(wander, -Runtime.PassiveMaximumWanderRateRadiansPerSecond,
                Runtime.PassiveMaximumWanderRateRadiansPerSecond) * IntegrationDt;
            float travelAngle = Runtime.PassiveAngularSpeedRadiansPerSecond * IntegrationDt;
            Record(Checkpoint.TurnAngle, turnAngle);
            Record(Checkpoint.TravelAngle, travelAngle);
            if (!(IntegrationDt > 0f)) return;

            // Replay only the current-cell integration sequence, using the job's mathematical helpers.
            Vector3 direction = Direction;
            Vector3 tangent = Tangent;
            for (int step = 0; step < Substeps; step++)
            {
                Vector3 side = Kernel.Cross(direction, tangent);
                Vector3 turnInput = tangent + side * turnAngle;
                Vector3 turned = Kernel.Normalize(turnInput);
                Vector3 advanceInput = direction + turned * travelAngle;
                direction = Kernel.Normalize(advanceInput);
                Vector3 projected = Kernel.ProjectOnPlane(turned, direction, Epsilon);
                tangent = Kernel.Normalize(projected);
                int offset = step * (int)IntegrationStage.Count;
                Integration[offset + (int)IntegrationStage.Cross] = side;
                Integration[offset + (int)IntegrationStage.TurnInput] = turnInput;
                Integration[offset + (int)IntegrationStage.TurnedTangent] = turned;
                Integration[offset + (int)IntegrationStage.AdvanceInput] = advanceInput;
                Integration[offset + (int)IntegrationStage.Direction] = direction;
                Integration[offset + (int)IntegrationStage.ProjectedTangent] = projected;
                Integration[offset + (int)IntegrationStage.Tangent] = tangent;
            }
            if (TraceCoast) CaptureCoast(direction, tangent);
        }

        private void CaptureCoast(Vector3 direction, Vector3 tangent)
        {
            int offset = Substeps * (int)IntegrationStage.Count;
            Vector3 bisector = Kernel.Normalize(Land - Ocean);
            float penetration = Kernel.CoastDot(direction, bisector);
            if (penetration > 0f) direction = Kernel.Normalize(direction - 2f * penetration * bisector);
            Vector3 boundaryNormal = Kernel.ProjectOnPlane(bisector, direction, Epsilon);
            Integration[offset + (int)CoastStage.Bisector] = bisector;
            Integration[offset + (int)CoastStage.Penetration] = new Vector3(penetration, 0f, 0f);
            Integration[offset + (int)CoastStage.ReflectedDirection] = direction;
            Integration[offset + (int)CoastStage.BoundaryNormal] = boundaryNormal;
            if (boundaryNormal.sqrMagnitude > 1e-10f)
            {
                boundaryNormal = Kernel.Normalize(boundaryNormal);
                tangent = Kernel.Normalize(tangent - 2f * Kernel.CoastDot(tangent, boundaryNormal) * boundaryNormal);
            }
            Integration[offset + (int)CoastStage.ReflectedTangent] = tangent;
            direction = Kernel.Normalize(direction + Ocean * 1e-7f);
            Integration[offset + (int)CoastStage.NudgedDirection] = direction;
            Vector3 projected = Kernel.ProjectCoastTangent(tangent, direction, Epsilon);
            Integration[offset + (int)CoastStage.ProjectedCoastTangent] = projected;
            Integration[offset + (int)CoastStage.AlignedTangent] = Kernel.Normalize(projected);
        }

        [BurstDiscard]
        private static void MarkManaged(ref byte compiled) => compiled = 0;

        private void Record(Checkpoint checkpoint, double evaluated) =>
            Values[(int)checkpoint] = new ProbeValue { Evaluated = evaluated, Rounded = (float)evaluated };

        private void RecordVector(Checkpoint firstComponent, Vector3 value)
        {
            Record(firstComponent, value.x);
            Record(firstComponent + 1, value.y);
            Record(firstComponent + 2, value.z);
        }
    }
}
