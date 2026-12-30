using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using Mode = PassiveMovementExecutionMode;
using Work = GeodesicBiologyRuntime.PassiveHorizontalWork;

public sealed partial class GeodesicPassiveBurstParityTests
{
    private const double DirectionLimit = 2e-7;
    private const double TangentLimit = 2e-6;
    private const double WanderLimit = 2e-7;
    private const double PositionPerRadiusLimit = 1e-6;
    private const double NormLimit = 5e-7;
    private const double OrthogonalityLimit = 1e-6;
    private static readonly float[] PackedReplaySteps = { .04f, .06f, .03f, .1f, 1.07f, .013f, 0f, .087f };

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void PackedBatchesMeetBoundedReferenceContract(int executionMode)
    {
        var mode = (Mode)executionMode;
        if (mode != Mode.StagedManaged) RequireBurst();
        using var oracle = new Fixture(Mode.ReferenceManaged);
        using var candidate = new Fixture(mode);
        var report = new MovementReport($"{mode} vs Reference Managed, independent batches with matched inputs");
        var cellsBefore = new int[oracle.State.Count];
        var worldToLocal = oracle.WorldToLocal;
        Assert.That(candidate.WorldToLocal, Is.EqualTo(worldToLocal), "Common planet transform");
        for (int step = 0; step < PackedReplaySteps.Length; step++)
        {
            // Rebase before each step so a previous continuous error cannot change this batch's input.
            // Compare and record the full outputs before any rebase.
            CopyMovementInputs(oracle.State, candidate.State);
            oracle.State.GeodesicCellIndex.Slice(0, cellsBefore.Length).CopyTo(cellsBefore);
            float dt = PackedReplaySteps[step];
            var (expected, actual) = AdvancePair(oracle, candidate, Mode.ReferenceManaged, mode, step + 1, dt);
            string frame = FormattableString.Invariant($"step {step + 1}, dt {dt:R}");
            CompareWork(report, actual, expected, frame);
            for (int slot = 0; slot < oracle.State.Count; slot++)
            {
                string location = $"{frame}, slot {slot}, input cell {cellsBefore[slot]}";
                CompareDiscreteState(report, oracle.State, candidate.State, slot, location);
                if (oracle.State.Locomotion[slot] != LocomotionType.PassiveDrift)
                {
                    // This fixture contains an anchored control with no passive integration.
                    report.Check(Finite(oracle.State.Position[slot]) && Finite(candidate.State.Position[slot]), $"{location}, nonfinite anchored position");
                    report.CheckDiscrete(ExactVector(oracle.State.Position[slot], candidate.State.Position[slot]), $"{location}, anchored position");
                    continue;
                }
                report.Observe(oracle, candidate, slot, location, worldToLocal,
                    MinimumDirectionLimit(oracle, cellsBefore[slot]));
                if (expected.ReferenceBatches != 0)
                    report.Check(!HasDryWinner(oracle, slot) && !HasDryWinner(candidate, slot), $"{location}, dry coastline winner after horizontal movement");
            }
        }
        var work = candidate.Runtime.MovementPerformance.PassiveHorizontal;
        report.Check(SelectedBatches(work, mode) > 0, "No requested backend batch was observed");
        report.Check(work.Crossings > 0 && work.CoastRejections > 0 && work.LayerRemaps > 0,
            "Expected a real crossing, a coast rejection and a layer remap");
        report.Finish();
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void SameBackendPackedReplayIsBitwiseDeterministic(int executionMode)
    {
        var mode = (Mode)executionMode;
        if (mode == Mode.BurstSequential || mode == Mode.BurstParallel) RequireBurst();
        AssertExactReplay(mode, mode, 32, 8);
    }

    [TestCase(1, 1)]
    [TestCase(31, 8)]
    [TestCase(70, 64)]
    [TestCase(129, 128)]
    public void PackedBurstSchedulesMatchWithSlotReuseAndGrowth(int population, int batchSize)
    {
        RequireBurst();
        AssertExactReplay(Mode.BurstSequential, Mode.BurstParallel, population, batchSize);
    }

    private static void AssertExactReplay(Mode expectedMode, Mode actualMode, int population, int batchSize)
    {
        using var expected = new Fixture(expectedMode, population, batchSize);
        using var actual = new Fixture(actualMode, population, batchSize);
        Assert.That(actual.Runtime.PassiveMovement.BatchSize, Is.EqualTo(batchSize));
        bool native = actualMode == Mode.BurstSequential || actualMode == Mode.BurstParallel;
        int step = 0;
        for (int pass = 0; pass < 3; pass++)
        {
            int previousCapacity = actual.Runtime.PassiveStagingCapacity;
            if (pass == 1)
            {
                expected.SwapBackAndGrow(2 * population + 1);
                actual.SwapBackAndGrow(2 * population + 1);
            }
            foreach (float dt in PackedReplaySteps)
            {
                var (a, b) = AdvancePair(expected, actual, expectedMode, actualMode, ++step, dt);
                string context = FormattableString.Invariant($"{actualMode}/{expectedMode}, step {step}, dt {dt:R}, population {actual.State.Count}, batch {batchSize}");
                Assert.That(WorkCounts(b), Is.EqualTo(WorkCounts(a)), context);
                Assert.That(actual.State.Count, Is.EqualTo(expected.State.Count), context);
                if (native && a.ProcessedInputs > 0) actual.AssertNativeBatchMatches(expected, (int)a.ProcessedInputs);
                for (int slot = 0; slot < expected.State.Count; slot++)
                {
                    AssertSlot(actual, expected, slot, context);
                    AssertFinitePackedPose(expected.State, slot, context);
                    AssertFinitePackedPose(actual.State, slot, context);
                }
            }
            if (pass == 1 && actualMode != Mode.ReferenceManaged)
                Assert.That(actual.Runtime.PassiveStagingCapacity, Is.GreaterThan(previousCapacity));
        }
        Assert.That(SelectedBatches(actual.Runtime.MovementPerformance.PassiveHorizontal, actualMode), Is.GreaterThan(0));
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void LongMovementReplayReportsTrajectorySeparation(int executionMode)
    {
        var mode = (Mode)executionMode;
        if (mode != Mode.StagedManaged) RequireBurst();
        const int population = 18;
        using var oracle = new Fixture(Mode.ReferenceManaged, population, forceBoundaryStarts: false);
        using var candidate = new Fixture(mode, population, forceBoundaryStarts: false);
        var report = new MovementReport($"{mode} vs Reference Managed, free-running 350 s replay");
        var worldToLocal = oracle.WorldToLocal;
        Assert.That(candidate.WorldToLocal, Is.EqualTo(worldToLocal), "Common planet transform");
        // Binary fractions totalling 0.5 s per cycle give both replays exactly the same 350 s schedule.
        var sequence = new[] { .0625f, .1875f, .125f, .09375f, .03125f, 0f };
        int frames = 700 * sequence.Length;
        var previousReference = new Vector3[population];
        var previousCandidate = new Vector3[population];
        var matchedHabitatHistory = new bool[population];
        Array.Fill(matchedHabitatHistory, true);
        var finalDirections = new ErrorSamples("Final direction separation (rad)");
        long samples = 0, cellMismatches = 0, layerMismatches = 0;
        int finalCellMismatches = 0, finalLayerMismatches = 0, dryReference = 0, dryCandidate = 0;
        double traveledReference = 0d, traveledCandidate = 0d, alongTrack = 0d, crossTrack = 0d;
        string firstCellMismatch = null, firstLayerMismatch = null;
        double time = 0d;
        for (int step = 1; step <= frames; step++)
        {
            float dt = sequence[(step - 1) % sequence.Length];
            AdvancePair(oracle, candidate, Mode.ReferenceManaged, mode, step, dt);
            time += dt;
            finalCellMismatches = finalLayerMismatches = 0;
            for (int slot = 0; slot < population; slot++)
            {
                var a = oracle.State;
                var b = candidate.State;
                string location = FormattableString.Invariant($"step {step}, t {time:R} s, dt {dt:R}, slot {slot}, cell {a.GeodesicCellIndex[slot]}/{b.GeodesicCellIndex[slot]}");
                bool cellMismatch = a.GeodesicCellIndex[slot] != b.GeodesicCellIndex[slot];
                bool layerMismatch = a.CurrentOceanLayerIndex[slot] != b.CurrentOceanLayerIndex[slot];
                if (cellMismatch)
                {
                    firstCellMismatch ??= location;
                    finalCellMismatches++;
                }
                if (layerMismatch)
                {
                    firstLayerMismatch ??= $"{location}, layer {a.CurrentOceanLayerIndex[slot]}/{b.CurrentOceanLayerIndex[slot]}";
                    finalLayerMismatches++;
                }
                matchedHabitatHistory[slot] &= !cellMismatch && !layerMismatch;
                if (matchedHabitatHistory[slot]) CompareEventState(report, a, b, slot, location);
                if (HasDryWinner(oracle, slot)) dryReference++;
                if (HasDryWinner(candidate, slot)) dryCandidate++;
                report.Observe(oracle, candidate, slot, location, worldToLocal);

                Vector3 referenceDirection = a.PassiveDriftDirection[slot];
                Vector3 actualDirection = b.PassiveDriftDirection[slot];
                if (step == frames) finalDirections.Add(Angle(referenceDirection, actualDirection), location);
                if (step > 1)
                {
                    traveledReference += Angle(previousReference[slot], referenceDirection);
                    traveledCandidate += Angle(previousCandidate[slot], actualDirection);
                }
                previousReference[slot] = referenceDirection;
                previousCandidate[slot] = actualDirection;
                Vector3 tangent = a.PassiveDriftTangent[slot];
                var (x, y, z) = Cross(referenceDirection, tangent);
                double dx = (double)actualDirection.x - referenceDirection.x;
                double dy = (double)actualDirection.y - referenceDirection.y;
                double dz = (double)actualDirection.z - referenceDirection.z;
                alongTrack += dx * tangent.x + dy * tangent.y + dz * tangent.z;
                crossTrack += dx * x + dy * y + dz * z;
            }
            samples += population;
            cellMismatches += finalCellMismatches;
            layerMismatches += finalLayerMismatches;
        }
        var referenceWork = oracle.Runtime.MovementPerformance.PassiveHorizontal;
        var candidateWork = candidate.Runtime.MovementPerformance.PassiveHorizontal;
        report.Check(SelectedBatches(candidateWork, mode) > 0, "No requested backend batch was observed");
        report.Check(dryReference + dryCandidate == 0, $"Dry coastline winners Reference/candidate {dryReference}/{dryCandidate}");
        report.Log($"Cell divergence {cellMismatches}/{samples} samples, final {finalCellMismatches}/{population}, first {firstCellMismatch ?? "none"}");
        report.Log($"Layer divergence {layerMismatches}/{samples} samples, final {finalLayerMismatches}/{population}, first {firstLayerMismatch ?? "none"}");
        report.Log($"Dry coastline winners Reference/candidate {dryReference}/{dryCandidate}");
        report.Log($"Crossings {referenceWork.Crossings}/{candidateWork.Crossings}, coast rejections {referenceWork.CoastRejections}/{candidateWork.CoastRejections}, layer remaps {referenceWork.LayerRemaps}/{candidateWork.LayerRemaps} (Reference/candidate)");
        report.Log(FormattableString.Invariant($"Mean travelled radians per resident {traveledReference / population:R}/{traveledCandidate / population:R}, mean signed along/cross-track projections {alongTrack / samples:R}/{crossTrack / samples:R}"));
        report.Log(finalDirections.Describe());
        report.Finish();
    }

    private static (Work expected, Work actual) AdvancePair(Fixture oracle, Fixture candidate, Mode expectedMode, Mode actualMode,
        int step, float dt)
    {
        var beforeExpected = oracle.Runtime.MovementPerformance.PassiveHorizontal;
        var beforeActual = candidate.Runtime.MovementPerformance.PassiveHorizontal;
        oracle.Move(dt);
        candidate.Move(dt);
        Work expected = default, actual = default;
        expected.AddSince(oracle.Runtime.MovementPerformance.PassiveHorizontal, beforeExpected);
        actual.AddSince(candidate.Runtime.MovementPerformance.PassiveHorizontal, beforeActual);
        AssertExecution(oracle, expected, expectedMode, step, dt);
        AssertExecution(candidate, actual, actualMode, step, dt);
        AssertBits(candidate.Runtime.LastMovementKinematicsSeconds, oracle.Runtime.LastMovementKinematicsSeconds,
            FormattableString.Invariant($"{actualMode}/{expectedMode}, step {step}, dt {dt:R}, due interval"));
        return (expected, actual);
    }

    private static void AssertExecution(Fixture fixture, Work work, Mode mode, int step, float dt)
    {
        var runtime = fixture.Runtime;
        float elapsed = runtime.LastMovementKinematicsSeconds;
        int expectedInputs = 0;
        // A zero-dt or empty call returns before updating the recorded elapsed time.
        // Positive elapsed work, including catch-up substeps, is one batch for the eligible slots.
        if (dt > 0f && elapsed > 0f)
        {
            for (int i = 0; i < fixture.State.Count; i++)
                if (fixture.State.Locomotion[i] == LocomotionType.PassiveDrift) expectedInputs++;
        }
        long due = expectedInputs > 0 ? 1 : 0;
        string context = FormattableString.Invariant($"requested {mode}, step {step}, dt {dt:R}, last kinematic elapsed {elapsed:R}")
            + $", expected due batches {due}, expected inputs {expectedInputs}, due/processed inputs {work.DueInputs}/{work.ProcessedInputs}"
            + $", actual batches Reference/Staged/Sequential/Parallel {work.ReferenceBatches}/{work.StagedBatches}/{work.BurstSequentialBatches}/{work.BurstParallelBatches}"
            + $", fallbacks Reference/Staged {work.ReferenceFallbackBatches}/{work.StagedFallbackBatches}"
            + $", Detailed {runtime.DetailedPerformanceEnabled}, Burst enabled {GeodesicBiologyRuntime.PassiveBurstAvailable}"
            + $", native minimum {runtime.PassiveMovement.MinimumNativeCount}, batch size {runtime.PassiveMovement.BatchSize}";
        Assert.That(work.ReferenceFallbackBatches, Is.Zero, $"{context}, reference fallback");
        Assert.That(work.StagedFallbackBatches, Is.Zero, $"{context}, staged fallback");
        Assert.That(SelectedBatches(work, mode), Is.EqualTo(due), $"{context}, selected backend batches");
        Assert.That(work.ReferenceBatches + work.StagedBatches + work.BurstSequentialBatches + work.BurstParallelBatches,
            Is.EqualTo(due), $"{context}, total backend batches");
        Assert.That(work.DueInputs, Is.EqualTo(expectedInputs), $"{context}, due inputs");
        Assert.That(work.ProcessedInputs, Is.EqualTo(expectedInputs), $"{context}, processed inputs");
    }

    private static long[] WorkCounts(Work work) => new[]
    {
        work.DueInputs, work.ProcessedInputs, work.Searches, work.NeighborVisits,
        work.Crossings, work.CoastRejections, work.LayerRemaps
    };

    private static void CompareWork(MovementReport report, Work actual, Work expected, string context)
    {
        string[] names = { "due inputs", "processed inputs", "searches", "neighbour visits", "crossings", "coast rejections", "layer remaps" };
        var a = WorkCounts(actual);
        var b = WorkCounts(expected);
        for (int i = 0; i < names.Length; i++)
            report.CheckDiscrete(a[i] == b[i], $"{context}, {names[i]} expected {b[i]}, actual {a[i]}");
    }

    private static void CopyMovementInputs(ReplicatorPopulationState from, ReplicatorPopulationState to)
    {
        int count = from.Count;
        Assert.That(to.Count, Is.EqualTo(count));
        from.Locomotion.Slice(0, count).CopyTo(to.Locomotion);
        from.MovementSeed.Slice(0, count).CopyTo(to.MovementSeed);
        from.Position.Slice(0, count).CopyTo(to.Position);
        from.PassiveVisualRadius.Slice(0, count).CopyTo(to.PassiveVisualRadius);
        from.PassiveDriftDirection.Slice(0, count).CopyTo(to.PassiveDriftDirection);
        from.PassiveDriftTangent.Slice(0, count).CopyTo(to.PassiveDriftTangent);
        from.PassiveWanderRate.Slice(0, count).CopyTo(to.PassiveWanderRate);
        from.PassiveTargetWanderRate.Slice(0, count).CopyTo(to.PassiveTargetWanderRate);
        from.NextPassiveWanderUpdateTime.Slice(0, count).CopyTo(to.NextPassiveWanderUpdateTime);
        from.NextPassiveVerticalDriftTime.Slice(0, count).CopyTo(to.NextPassiveVerticalDriftTime);
        from.PassiveMovementSequence.Slice(0, count).CopyTo(to.PassiveMovementSequence);
        from.PassiveWanderSequence.Slice(0, count).CopyTo(to.PassiveWanderSequence);
        from.GeodesicCellIndex.Slice(0, count).CopyTo(to.GeodesicCellIndex);
        from.CurrentOceanLayerIndex.Slice(0, count).CopyTo(to.CurrentOceanLayerIndex);
        from.PreferredOceanLayerIndex.Slice(0, count).CopyTo(to.PreferredOceanLayerIndex);
    }

    private static void CompareDiscreteState(MovementReport report, ReplicatorPopulationState a, ReplicatorPopulationState b,
        int i, string where)
    {
        report.CheckDiscrete(a.Locomotion[i] == b.Locomotion[i], $"{where}, locomotion");
        report.CheckDiscrete(a.GeodesicCellIndex[i] == b.GeodesicCellIndex[i], $"{where}, cell expected {a.GeodesicCellIndex[i]}, actual {b.GeodesicCellIndex[i]}");
        report.CheckDiscrete(a.CurrentOceanLayerIndex[i] == b.CurrentOceanLayerIndex[i], $"{where}, layer expected {a.CurrentOceanLayerIndex[i]}, actual {b.CurrentOceanLayerIndex[i]}");
        report.CheckDiscrete(a.PreferredOceanLayerIndex[i] == b.PreferredOceanLayerIndex[i], $"{where}, preferred layer");
        report.CheckDiscrete(SameBits(a.PassiveVisualRadius[i], b.PassiveVisualRadius[i]), $"{where}, radius for identical inputs");
        CompareEventState(report, a, b, i, where);
    }

    private static void CompareEventState(MovementReport report, ReplicatorPopulationState a, ReplicatorPopulationState b,
        int i, string where)
    {
        report.CheckDiscrete(a.PassiveMovementSequence[i] == b.PassiveMovementSequence[i], $"{where}, vertical RNG cursor");
        report.CheckDiscrete(a.PassiveWanderSequence[i] == b.PassiveWanderSequence[i], $"{where}, wander RNG cursor");
        report.CheckDiscrete(SameBits(a.MovementSeed[i], b.MovementSeed[i]), $"{where}, movement seed");
        report.CheckDiscrete(SameBits(a.PassiveTargetWanderRate[i], b.PassiveTargetWanderRate[i]), $"{where}, scheduled wander target");
        report.CheckDiscrete(SameBits(a.NextPassiveVerticalDriftTime[i], b.NextPassiveVerticalDriftTime[i]), $"{where}, vertical deadline");
        report.CheckDiscrete(SameBits(a.NextPassiveWanderUpdateTime[i], b.NextPassiveWanderUpdateTime[i]), $"{where}, wander deadline");
    }

    private static bool HasDryWinner(Fixture fixture, int slot)
    {
        var grid = fixture.Grid;
        var topology = grid.SourceTopology;
        var state = fixture.State;
        int candidate = GeodesicBiologyRuntime.FindCloserRealNeighbor(state.GeodesicCellIndex[slot], state.PassiveDriftDirection[slot],
            topology.CellDirections, topology.Neighbors6, topology.NeighborCounts);
        return candidate >= 0 && grid.ActiveLayerCountByCell[candidate] == 0;
    }

    private static double MinimumDirectionLimit(Fixture fixture, int cell)
    {
        var topology = fixture.Grid.SourceTopology;
        double limit = DirectionLimit;
        if ((uint)cell >= (uint)topology.CellCount) return limit;
        for (int slot = 0; slot < topology.NeighborCounts[cell]; slot++)
            limit = Math.Min(limit, 1e-4 * topology.NeighborAngularDistance(cell, slot));
        return limit;
    }

    private static bool SameBits(float a, float b) => BitConverter.SingleToInt32Bits(a) == BitConverter.SingleToInt32Bits(b);
    private static bool ExactVector(Vector3 a, Vector3 b) => SameBits(a.x, b.x) && SameBits(a.y, b.y) && SameBits(a.z, b.z);
    private static bool Finite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);

    private static void AssertFinitePackedPose(ReplicatorPopulationState state, int slot, string context)
    {
        Assert.That(Finite(state.Position[slot]), Is.True, $"{context}, slot {slot}, finite pose");
        if (state.Locomotion[slot] != LocomotionType.PassiveDrift) return;
        Assert.That(Finite(state.PassiveDriftDirection[slot]) && Finite(state.PassiveDriftTangent[slot])
            && float.IsFinite(state.PassiveWanderRate[slot]) && float.IsFinite(state.PassiveTargetWanderRate[slot])
            && float.IsFinite(state.PassiveVisualRadius[slot]) && state.PassiveVisualRadius[slot] > 0f,
            Is.True, $"{context}, slot {slot}, finite passive pose, rates and radius");
    }

    private static double Dot(Vector3 a, Vector3 b) => (double)a.x * b.x + (double)a.y * b.y + (double)a.z * b.z;
    private static (double x, double y, double z) Cross(Vector3 a, Vector3 b) =>
        ((double)a.y * b.z - (double)a.z * b.y, (double)a.z * b.x - (double)a.x * b.z, (double)a.x * b.y - (double)a.y * b.x);
    private static double Length(double x, double y, double z) => Math.Sqrt(x * x + y * y + z * z);

    private static double Angle(Vector3 a, Vector3 b)
    {
        var (x, y, z) = Cross(a, b);
        return Math.Atan2(Length(x, y, z), Dot(a, b));
    }

    private static double LocalError(Vector3 a, Vector3 b, Matrix4x4 worldToLocal)
    {
        // The fixtures use a common transform. Applying its linear part to the world delta cancels translation.
        double x = (double)a.x - b.x, y = (double)a.y - b.y, z = (double)a.z - b.z;
        return Length(worldToLocal.m00 * x + worldToLocal.m01 * y + worldToLocal.m02 * z,
            worldToLocal.m10 * x + worldToLocal.m11 * y + worldToLocal.m12 * z,
            worldToLocal.m20 * x + worldToLocal.m21 * y + worldToLocal.m22 * z);
    }

    private sealed class MovementReport
    {
        private readonly StringBuilder output;
        private readonly List<string> failures = new List<string>();
        private readonly List<string> discrete = new List<string>();
        private readonly ErrorSamples direction = new ErrorSamples("Direction error (rad)");
        private readonly ErrorSamples tangent = new ErrorSamples("Tangent error (rad)");
        private readonly ErrorSamples wander = new ErrorSamples("Wander error (rad/s)");
        private readonly ErrorSamples position = new ErrorSamples("Local position error / Reference radius");

        internal MovementReport(string title) => output = new StringBuilder(title);
        internal void Log(string message) => output.AppendLine().Append(message);
        internal void Check(bool condition, string message) { if (!condition) failures.Add(message); }
        internal void CheckDiscrete(bool condition, string message) { if (!condition) discrete.Add(message); }

        internal void Observe(Fixture oracle, Fixture candidate, int i, string where, Matrix4x4 worldToLocal, double? directionLimit = null)
        {
            var a = oracle.State;
            var b = candidate.State;
            CheckFrame(oracle, i, $"{where}, Reference");
            CheckFrame(candidate, i, $"{where}, candidate");
            double d = direction.Add(Angle(a.PassiveDriftDirection[i], b.PassiveDriftDirection[i]), where);
            double t = tangent.Add(Angle(a.PassiveDriftTangent[i], b.PassiveDriftTangent[i]), where);
            double w = wander.Add(Math.Abs((double)a.PassiveWanderRate[i] - b.PassiveWanderRate[i]), where);
            double p = position.Add(LocalError(a.Position[i], b.Position[i], worldToLocal) / a.PassiveVisualRadius[i], where);
            if (!directionLimit.HasValue) return;
            Check(d <= directionLimit.Value, FormattableString.Invariant($"{where}, direction {d:R} > {directionLimit.Value:R} rad"));
            Check(t <= TangentLimit, FormattableString.Invariant($"{where}, tangent {t:R} > {TangentLimit:R} rad"));
            Check(w <= WanderLimit, FormattableString.Invariant($"{where}, wander {w:R} > {WanderLimit:R} rad/s"));
            Check(p <= PositionPerRadiusLimit, FormattableString.Invariant($"{where}, local position/radius {p:R} > {PositionPerRadiusLimit:R}"));
        }

        private void CheckFrame(Fixture fixture, int i, string where)
        {
            var state = fixture.State;
            Vector3 d = state.PassiveDriftDirection[i], t = state.PassiveDriftTangent[i];
            float radius = state.PassiveVisualRadius[i];
            Check(Finite(d) && Finite(t) && Finite(state.Position[i]), $"{where}, nonfinite direction, tangent or position");
            Check(float.IsFinite(state.PassiveWanderRate[i]) && float.IsFinite(state.PassiveTargetWanderRate[i]), $"{where}, nonfinite wander");
            Check(float.IsFinite(radius) && radius > 0f, $"{where}, invalid radius {radius:R}");
            Check(Math.Abs(Math.Sqrt(Dot(d, d)) - 1d) <= NormLimit, $"{where}, direction norm");
            Check(Math.Abs(Math.Sqrt(Dot(t, t)) - 1d) <= NormLimit, $"{where}, tangent norm");
            Check(Math.Abs(Dot(d, t)) <= OrthogonalityLimit, $"{where}, tangent orthogonality");
            Check(fixture.Grid.IsNodeActive(state.GeodesicCellIndex[i], state.CurrentOceanLayerIndex[i]), $"{where}, inactive habitat");
        }

        internal void Finish()
        {
            foreach (var metric in new[] { direction, tangent, wander, position }) Log(metric.Describe());
            Log($"Exact-state or discrete mismatches {discrete.Count}");
            foreach (var mismatch in discrete) Log(mismatch);
            Log($"Geometry or bound violations {failures.Count}");
            // Keep the summary readable even if a systemic problem affects every sample.
            for (int i = 0; i < Math.Min(failures.Count, 32); i++) Log(failures[i]);
            TestContext.WriteLine(output.ToString());
            Assert.That(failures.Count + discrete.Count, Is.Zero, output.ToString());
        }
    }

    private sealed class ErrorSamples
    {
        private readonly string label;
        private readonly List<(double value, string where)> samples = new List<(double, string)>();

        internal ErrorSamples(string label) => this.label = label;

        internal double Add(double value, string where)
        {
            if (!double.IsFinite(value)) value = double.PositiveInfinity;
            samples.Add((value, where));
            return value;
        }

        internal string Describe()
        {
            if (samples.Count == 0) return $"{label}, no samples";
            samples.Sort((a, b) => a.value.CompareTo(b.value));
            return $"{label}, n={samples.Count}, {Percentile(.5, "P50")}, {Percentile(.95, "P95")}, {Percentile(.99, "P99")}, {Percentile(1, "max")}";
        }

        private string Percentile(double rank, string name)
        {
            var sample = samples[(int)Math.Ceiling(rank * samples.Count) - 1];
            return FormattableString.Invariant($"{name} {sample.value:R} ({sample.where})");
        }
    }
}
