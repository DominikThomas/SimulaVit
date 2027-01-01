using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

[Category("P6aVisualPreparation")]
public sealed class ReplicatorVisualPreparationTests
{
    private static readonly int[] ColorProperties =
    {
        Shader.PropertyToID("_BaseColor"), Shader.PropertyToID("_Color"), Shader.PropertyToID("_EmissionColor")
    };

    [Test]
    public void MotionSnapshotFollowsSurvivorsAndPreservesGlobeRadius()
    {
        var globe = new GameObject("Motion presentation globe");
        var mesh = new Mesh();
        var material = new Material(Shader.Find("Custom/InstancedReplicator"));
        using var state = new ReplicatorPopulationState();
        try
        {
            Transform planet = globe.transform;
            planet.SetPositionAndRotation(new Vector3(3f, -7f, 11f), Quaternion.Euler(17f, 39f, -13f));
            planet.localScale = new Vector3(.75f, 1.5f, 1.2f);
            var renderer = new ReplicatorRenderSystem();
            var agents = new List<Replicator>();
            void Add(Vector3 local)
            {
                var agent = new Replicator(planet.TransformPoint(local), Quaternion.identity, 20f,
                    Color.white, default, .3f, MetabolismType.Hydrogenotrophy);
                agents.Add(agent);
                state.AddAgentFromReplicatorData(agent);
            }

            Add(Vector3.forward * 8f); // dies
            Add(Vector3.right * 8f);   // discontinuous move
            Add(Vector3.up * 8f);      // survives swap-back and changes radius
            var limits = new Vector2(.01f, .5f);
            renderer.CaptureMotionSnapshot(agents, state, planet.worldToLocalMatrix, limits, limits, limits);
            GeodesicBiologyRuntime.RemoveAgentAtSwapBack(0, agents, state);
            Add(Vector3.back * 8f);
            // Use an ordinary arc for the survivor and a teleport for the other existing agent.
            state.Position[0] = planet.TransformPoint(new Vector3(.05f, 1f, 0f).normalized * 8.2f);
            state.Position[1] = planet.TransformPoint(Vector3.left * 8f);
            Vector3[] authority = state.Position.Slice(0, agents.Count).ToArray();
            var displayed = new Vector3[agents.Count];
            renderer.TestSubmission = (count, matrices, _) =>
            {
                Assert.That(count, Is.EqualTo(displayed.Length));
                for (int i = 0; i < count; i++) displayed[i] = matrices[i].GetColumn(3);
            };
            renderer.RenderAgents(agents, state, mesh, material, geodesicVisualGrowth: true, planet: planet, motionFraction: .5f);
            Vector3 onGlobe = planet.InverseTransformPoint(displayed[0]);
            Assert.That(onGlobe.magnitude, Is.EqualTo(8.1f).Within(1e-5f));
            Assert.That(onGlobe.x, Is.InRange(.1f, .3f));
            Assert.That(displayed[1], Is.EqualTo(authority[1]));
            Assert.That(displayed[2], Is.EqualTo(authority[2]));
            Assert.That(state.Position.Slice(0, agents.Count).ToArray(), Is.EqualTo(authority));

            renderer.RenderAgents(agents, state, mesh, material, geodesicVisualGrowth: true, planet: planet);
            Assert.That(displayed, Is.EqualTo(authority));
        }
        finally
        {
            Object.DestroyImmediate(material);
            Object.DestroyImmediate(mesh);
            Object.DestroyImmediate(globe);
        }
    }

    [TestCase(0, false)]
    [TestCase(5, false)]
    [TestCase(1022, false)]
    [TestCase(1023, false)]
    [TestCase(1024, false)]
    [TestCase(1022, true)]
    public void ActualSubmissionArgumentsMatchAcrossBatchBoundaries(int passive, bool anchored)
    {
        using var pair = new Pair();
        for (int i = 0; i < passive; i++) pair.Add(i);
        if (anchored) pair.Add(passive, LocomotionType.Anchored);
        var (reference, optimized) = pair.Render();
        Assert.That(reference.OptimizedPassives, Is.Zero);
        Assert.That(optimized.OptimizedPassives, Is.EqualTo(passive));
        Assert.That(optimized.PassiveFallbacks, Is.Zero);
        int records = passive + (anchored ? 2 : 0);
        Assert.That(optimized.Records, Is.EqualTo(records));
        Assert.That(optimized.Batches, Is.EqualTo((records + 1022) / 1023));
        if (anchored) Assert.That(pair.Candidate.BatchSizes, Is.EqualTo(new[] { 1023, 1 }));
    }

    [Test]
    public void ShadowObserverReadsActualMatricesWithoutChangingPackedStateOrSubmission()
    {
        using var pair = new Pair();
        for (int i = 0; i < 1025; i++)
            pair.Add(i, i == 1022 ? LocomotionType.Anchored : (LocomotionType)(i % 3));
        var observed = new List<int>();
        pair.Candidate.Renderer.VisibilityBatchObserver = matrices =>
        {
            int batch = observed.Count;
            observed.Add(matrices.Length);
            Assert.That(pair.Candidate.BatchSizes[batch], Is.EqualTo(matrices.Length));
            int traceStart = pair.Candidate.Trace.Count -
                ReplicatorRenderSystem.BatchCapacity * 4 * ColorProperties.Length - matrices.Length * 16;
            for (int slot = 0; slot < matrices.Length; slot++)
                for (int element = 0; element < 16; element++)
                    Assert.That(BitConverter.SingleToInt32Bits(matrices[slot][element]),
                        Is.EqualTo(pair.Candidate.Trace[traceStart + slot * 16 + element]));
        };
        var (reference, optimized) = pair.Render();
        Assert.That(observed, Is.EqualTo(pair.Reference.BatchSizes));
        Assert.That(optimized.Records, Is.EqualTo(reference.Records));
        Assert.That(optimized.Batches, Is.EqualTo(reference.Batches));
    }

    [Test]
    public void GrowthRepairsDivisionMixedLocomotionAndSwapBackMatchAcrossFrames()
    {
        using var pair = new Pair();
        for (int i = 0; i < 32; i++)
            pair.Add(i, i < 24 ? LocomotionType.PassiveDrift : (LocomotionType)(i % 4));
        foreach (var state in pair.States)
        {
            state.Size[0] = 0f;
            state.Size[1] = float.PositiveInfinity;
            state.Size[2] = .00001f;
            state.Size[3] = 123f;
            state.VisualGrowth[4] = default;
            state.VisualGrowth[5].carbonBaseline = float.NaN;
            state.VisualGrowth[6].divisionStartOffsetLocal = new Vector3(.04f, .01f, 0f);
            state.VisualGrowth[7].divisionStartOffsetLocal = new Vector3(float.MaxValue, 0f, 0f);
            state.VisualGrowth[8].divisionBirthDirectionLocal = new Vector3(float.NaN, 0f, 0f);
            state.VisualGrowth[9].diameterMultiplier = float.NaN;
            state.VisualGrowth[10].growthProgress = 1.001f;
            state.VisualGrowth[11].cycleStartDiameterMultiplier = -1f;
            state.VisualGrowth[12].divisionStartDiameterMultiplier = float.PositiveInfinity;
            state.VisualGrowth[13].divisionElapsedSeconds = -1f;
            state.VisualGrowth[14].divisionDurationSeconds = 6f;
            state.VisualGrowth[15].divisionStartOffsetLocal = new Vector3(-0f, 0f, -0f);
            ReplicatorVisualGrowth.BeginDivision(ref state.VisualGrowth[16], .125f, .91f, new Vector3(.02f, .03f, 0f),
                Vector3.up, pair.Settings.Sanitized(), .3f);
            state.VisualGrowth[17].divisionElapsedSeconds = state.VisualGrowth[17].divisionDurationSeconds = .65f;
            state.VisualGrowth[17].divisionStartOffsetLocal = Vector3.one * .006f;
            state.OrganicCStore[18] = float.NegativeInfinity;
            state.BiomassTarget[19] = float.NaN;
            state.VisualGrowth[20].carbonBaseline = -0f;
            state.VisualGrowth[21].cycleStartDiameterMultiplier = .003f;
            state.VisualGrowth[22].cycleStartDiameterMultiplier = .999f;
        }

        var (_, first) = pair.Render();
        Assert.That(first.OptimizedPassives, Is.Positive);
        Assert.That(first.PassiveFallbacks, Is.GreaterThanOrEqualTo(15));
        Assert.That(first.Dividing, Is.Positive);
        Assert.That(first.Corrections, Is.Positive);
        pair.Render(); // Paused frame, including a live division with exactly the same elapsed time.
        pair.RemoveAt(2);
        pair.Add(90);
        pair.Add(91); // Exceeds the previous packed capacity of 32.
        foreach (var state in pair.States)
        {
            ReplicatorVisualGrowth.AdvanceDivision(ref state.VisualGrowth[16], .75f);
            state.OrganicCStore[3] = .38f;
        }
        Assert.That(pair.Render().Optimized.Dividing, Is.Zero);

        Assert.That(pair.Render(usePacked: false).Optimized.OptimizedPassives, Is.Zero);
        Assert.That(pair.Render(usePacked: true, matchPacked: false).Optimized.OptimizedPassives, Is.Zero);
        Assert.That(pair.Render(geodesic: false).Optimized.OptimizedPassives, Is.Zero);
        for (int regeneration = 0; regeneration < 2; regeneration++)
        {
            pair.Reset();
            Assert.That(pair.Render().Optimized.Records, Is.Zero);
            pair.Add(41);
            Assert.That(pair.Render().Optimized.OptimizedPassives, Is.EqualTo(1));
        }
    }

    [TestCase(1f, 1f)]
    [TestCase(.971f, .73f)]
    [TestCase(.806f, 0f)]
    public void GrowthProgressMatchesAtEndpointsAndAroundTheDeadband(float maximum, float smoothing)
    {
        var settings = ReplicatorVisualGrowthSettings.Default;
        settings.maximumDiameterMultiplier = maximum;
        settings.growthCurveSmoothing = smoothing;
        settings = settings.Sanitized();
        float volume = maximum * maximum * maximum;
        float boundary = .002f;
        int bits = BitConverter.SingleToInt32Bits(boundary);
        var previous = new[] { 0f, .002f, .75f };
        var carbons = new[] { -0f, 0f, float.Epsilon, BitConverter.Int32BitsToSingle(bits - 1), boundary,
            BitConverter.Int32BitsToSingle(bits + 1), .25f, .749f, .752f, 1f, 1.1f, float.NaN, float.PositiveInfinity };
        foreach (float progress in previous)
        foreach (float carbon in carbons)
        foreach (float threshold in new[] { -0f, float.NaN, 1f, .75f, float.PositiveInfinity })
        {
            var reference = new ReplicatorVisualState { initialized = true, growthProgress = progress, diameterMultiplier = .8f };
            var optimized = reference;
            Assert.That(ReplicatorVisualGrowth.Update(ref reference, carbon, threshold, settings), Is.False);
            Assert.That(ReplicatorVisualGrowth.TryUpdateOrdinaryPassive(ref optimized, carbon, threshold, settings, volume), Is.True);
            var expected = new List<int>();
            var actual = new List<int>();
            WriteVisual(expected, reference);
            WriteVisual(actual, optimized);
            Assert.That(actual, Is.EqualTo(expected), $"carbon {carbon:R}, threshold {threshold:R}, progress {progress:R}");
        }
    }

    internal static void AssertPackedPresentation(ReplicatorPopulationState reference, ReplicatorPopulationState candidate)
    {
        var expected = new List<int>();
        var actual = new List<int>();
        Assert.That(candidate.Count, Is.EqualTo(reference.Count));
        for (int i = 0; i < reference.Count; i++)
        {
            Write(expected, reference.Size[i]); WriteVisual(expected, reference.VisualGrowth[i]);
            Write(actual, candidate.Size[i]); WriteVisual(actual, candidate.VisualGrowth[i]);
        }
        Assert.That(actual, Is.EqualTo(expected));
    }

    internal static void WriteVisual(List<int> output, in ReplicatorVisualState visual)
    {
        output.Add(visual.initialized ? 1 : 0);
        Write(output, visual.carbonBaseline);
        Write(output, visual.cycleStartDiameterMultiplier);
        Write(output, visual.growthProgress);
        Write(output, visual.diameterMultiplier);
        Write(output, visual.divisionElapsedSeconds);
        Write(output, visual.divisionDurationSeconds);
        Write(output, visual.divisionStartDiameterMultiplier);
        Write(output, visual.divisionStartOffsetLocal);
        Write(output, visual.divisionBirthDirectionLocal);
    }

    private static void Write(List<int> output, float value) => output.Add(BitConverter.SingleToInt32Bits(value));
    private static void Write(List<int> output, Vector3 value)
    {
        Write(output, value.x); Write(output, value.y); Write(output, value.z);
    }

    internal sealed class Capture
    {
        public readonly ReplicatorRenderSystem Renderer;
        public readonly List<int> BatchSizes = new List<int>();
        public readonly List<int> Trace = new List<int>();

        public Capture(VisualPreparationExecutionMode mode)
        {
            Renderer = new ReplicatorRenderSystem { PreparationMode = mode, TrackPreparation = true };
        }

        public ReplicatorRenderSystem.RenderWork Render(List<Replicator> agents, ReplicatorPopulationState packed,
            Mesh mesh, Material material, Transform planet, ReplicatorVisualGrowthSettings settings, bool geodesic = true,
            ReplicatorMovementDiagnostics diagnostics = null)
        {
            Trace.Clear();
            BatchSizes.Clear();
            Renderer.TestSubmission = (count, matrices, properties) =>
            {
                BatchSizes.Add(count);
                Trace.Add(-1);
                Trace.Add(count);
                for (int i = 0; i < count; i++)
                    for (int element = 0; element < 16; element++) Write(Trace, matrices[i][element]);
                foreach (int property in ColorProperties)
                {
                    Vector4[] values = properties.GetVectorArray(property);
                    Assert.That(values.Length, Is.EqualTo(ReplicatorRenderSystem.BatchCapacity));
                    for (int i = 0; i < values.Length; i++)
                    {
                        Vector4 value = values[i];
                        if (i >= count) Assert.That(value, Is.EqualTo(Vector4.zero));
                        Write(Trace, value.x); Write(Trace, value.y); Write(Trace, value.z); Write(Trace, value.w);
                    }
                }
            };
            Renderer.TestPassiveObservation = (agent, position, offset) =>
            {
                Trace.Add(-2);
                int slot = agents.IndexOf(agent);
                Trace.Add(slot);
                Write(Trace, position);
                Write(Trace, offset);
                if (packed != null && packed.Count == agents.Count)
                {
                    Write(Trace, packed.Size[slot]);
                    WriteVisual(Trace, packed.VisualGrowth[slot]);
                }
            };
            Renderer.RenderAgents(agents, packed, mesh, material, diagnostics, geodesic, settings, 2f, planet);
            Write(Trace, Renderer.MinimumVisualDiameter);
            Write(Trace, Renderer.AverageVisualDiameter);
            Write(Trace, Renderer.MaximumVisualDiameter);
            Trace.Add(Renderer.CurrentlyDividing);
            Trace.Add((int)Renderer.InvalidVisualStateCorrections);
            return Renderer.TakeRenderWork();
        }
    }

    private sealed class Pair : IDisposable
    {
        private readonly GameObject planet = new GameObject("Packed render parity planet");
        private readonly Mesh mesh = new Mesh();
        private readonly Material material = new Material(Shader.Find("Custom/InstancedReplicator"));
        private readonly List<Replicator> agents = new List<Replicator>();
        private readonly ReplicatorManager manager;
        private static readonly MethodInfo ColorResolver =
            typeof(ReplicatorManager).GetMethod("CalculateAgentColor", BindingFlags.Instance | BindingFlags.NonPublic);
        public readonly ReplicatorPopulationState[] States = { new ReplicatorPopulationState(), new ReplicatorPopulationState() };
        public readonly Capture Reference = new Capture(VisualPreparationExecutionMode.ReferenceManaged);
        public readonly Capture Candidate = new Capture(VisualPreparationExecutionMode.OptimizedManaged);
        public readonly ReplicatorVisualGrowthSettings Settings;

        public Pair()
        {
            planet.SetActive(false);
            manager = planet.AddComponent<ReplicatorManager>();
            manager.colorByEnergy = true;
            planet.transform.SetPositionAndRotation(new Vector3(3f, -7f, 11f), Quaternion.Euler(17f, 39f, -13f));
            planet.transform.localScale = new Vector3(.75f, 1.5f, 1.2f);
            Settings = new ReplicatorVisualGrowthSettings
            {
                minimumDiameterMultiplier = .67f, maximumDiameterMultiplier = .973f,
                growthCurveSmoothing = .78f, divisionAnimationDuration = .65f
            };
        }

        public void Add(int seed, LocomotionType locomotion = LocomotionType.PassiveDrift)
        {
            var metabolism = (MetabolismType)(seed % 8);
            var color = (Color)ColorResolver.Invoke(manager, new object[] { seed % 2 == 0 ? .25f : 5f,
                seed % 3 == 0 ? .03f : 5f, seed % 7 / 4f, metabolism });
            var agent = new Replicator(planet.transform.TransformPoint(new Vector3(.01f * seed, 8f, -.3f)),
                Quaternion.Euler(19f, seed % 360, 12f), 25f, color, default, seed * .34f, metabolism, locomotion)
            {
                currentDirection = Vector3.up, moveDirection = seed % 2 == 0 ? Vector3.forward : Vector3.zero,
                size = .1f + seed % 19 * .13f, biomassTarget = .05f + (seed % 4) * .1f,
                organicCStore = seed % 7 * .09f
            };
            agents.Add(agent);
            foreach (var state in States)
            {
                state.AddAgentFromReplicatorData(agent);
                ref var visual = ref state.VisualGrowth[state.Count - 1];
                ReplicatorVisualGrowth.InitializeCycle(ref visual, seed % 3 * .015f, Settings.Sanitized());
            }
        }

        public void RemoveAt(int index)
        {
            foreach (var state in States) state.RemoveAgentAtSwapBack(index);
            agents[index] = agents[^1];
            agents.RemoveAt(agents.Count - 1);
        }

        public void Reset()
        {
            foreach (var state in States) state.Reset();
            agents.Clear();
            Reference.Renderer.ResetVisualDiagnostics();
            Candidate.Renderer.ResetVisualDiagnostics();
        }

        public (ReplicatorRenderSystem.RenderWork Reference, ReplicatorRenderSystem.RenderWork Optimized) Render(
            bool usePacked = true, bool matchPacked = true, bool geodesic = true)
        {
            using var emptyState = usePacked && !matchPacked ? new ReplicatorPopulationState() : null;
            var expected = Reference.Render(agents, usePacked ? emptyState ?? States[0] : null,
                mesh, material, planet.transform, Settings, geodesic);
            var actual = Candidate.Render(agents, usePacked ? emptyState ?? States[1] : null,
                mesh, material, planet.transform, Settings, geodesic);
            Assert.That(Candidate.Trace, Is.EqualTo(Reference.Trace));
            Assert.That(Candidate.BatchSizes, Is.EqualTo(Reference.BatchSizes));
            AssertPackedPresentation(States[0], States[1]);
            Assert.That(actual.Records, Is.EqualTo(expected.Records));
            Assert.That(actual.GrowthUpdates, Is.EqualTo(expected.GrowthUpdates));
            Assert.That(actual.Corrections, Is.EqualTo(expected.Corrections));
            return (expected, actual);
        }

        public void Dispose()
        {
            foreach (var state in States) state.Dispose();
            Object.DestroyImmediate(material);
            Object.DestroyImmediate(mesh);
            Object.DestroyImmediate(planet);
        }
    }
}
