using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class GeodesicHydrogenotrophyIntegrationTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [Test, Category("P6aVisualPreparation")]
    public void VisualPreparationModesMatchAcrossZeroOneAndMultipleStepsWithDivision()
    {
        using var reference = new Fixture(1d, 1d, withVents: true);
        using var optimized = new Fixture(1d, 1d, withVents: true);
        var settings = GeodesicBiologyTemperatureSettings.Default;
        settings.ReplicationMinEfficiency = .75f;
        settings.MutationChance = 1f;
        foreach (var fixture in new[] { reference, optimized })
        {
            fixture.SetPassiveMode(PassiveMovementExecutionMode.ReferenceManaged);
            fixture.SetDefaultVisualGrowth();
            fixture.PublishVentSource(130f);
            fixture.SeedInventory(GeodesicOceanResource.CO2, 1, 1d);
            fixture.SeedInventory(GeodesicOceanResource.H2, 1, 1d);
            fixture.AddVentAgent(fixture.VentPosition(.14f), .55f);
            fixture.AddVentAgent(fixture.VentPosition(.02f, 7.84f), .01f);
            fixture.State.Locomotion[0] = fixture.State.Locomotion[1] = LocomotionType.PassiveDrift;
            fixture.State.OptimalTempMin[0] = 150f;
            fixture.State.OptimalTempMax[0] = 450f;
            fixture.State.Size[0] = 1.875f;
            fixture.State.Size[1] = float.NaN;
            fixture.State.Age[1] = fixture.State.MaxLifespan[1];
        }
        double initialCarbon = reference.TotalCarbonAcrossLayers;
        long referenceParent = reference.AgentId(0), optimizedParent = optimized.AgentId(0);
        var a = new ReplicatorVisualPreparationTests.Capture(VisualPreparationExecutionMode.ReferenceManaged);
        var b = new ReplicatorVisualPreparationTests.Capture(VisualPreparationExecutionMode.OptimizedManaged);
        var aDiagnostics = new ReplicatorMovementDiagnostics();
        var bDiagnostics = new ReplicatorMovementDiagnostics();
        Set(aDiagnostics, "enabled", true);
        Set(bDiagnostics, "enabled", true);
        var mesh = new Mesh();
        var material = new Material(Shader.Find("Custom/InstancedReplicator"));
        try
        {
            int step = 0;
            long optimizedVisits = 0, fallbackVisits = 0;
            reference.ObserveRenderDiagnostics(aDiagnostics, 0, 0f);
            optimized.ObserveRenderDiagnostics(bDiagnostics, 0, 0f);
            foreach (int substeps in new[] { 0, 1, 0, 2, 0 })
            {
                for (int i = 0; i < substeps; i++)
                {
                    float rate = step == 0 ? 32f : 0f;
                    reference.Step(.0625f, rate, 6, settings);
                    optimized.Step(.0625f, rate, 6, settings);
                    step++;
                    AssertLifecycleStateMatches(reference, optimized, null, step, .0625f);
                    ReplicatorVisualPreparationTests.AssertPackedPresentation(reference.State, optimized.State);
                }
                if (substeps > 0)
                {
                    reference.ObserveRenderDiagnostics(aDiagnostics, step, substeps * .0625f);
                    optimized.ObserveRenderDiagnostics(bDiagnostics, step, substeps * .0625f);
                }
                reference.Present(a, mesh, material, aDiagnostics);
                var work = optimized.Present(b, mesh, material, bDiagnostics);
                optimizedVisits += work.OptimizedPassives;
                fallbackVisits += work.PassiveFallbacks;
                Assert.That(b.Trace, Is.EqualTo(a.Trace));
                ReplicatorVisualPreparationTests.AssertPackedPresentation(reference.State, optimized.State);
                AssertRenderDiagnosticSamples(aDiagnostics, bDiagnostics);
            }
            Assert.That(optimizedVisits, Is.Positive);
            Assert.That(fallbackVisits, Is.Positive);
            Assert.That(reference.Deaths, Is.EqualTo(new[] { DeathCause.OldAge }));
            Assert.That(reference.State.Count, Is.EqualTo(2));
            Assert.That(reference.AgentId(0), Is.EqualTo(referenceParent));
            Assert.That(optimized.AgentId(0), Is.EqualTo(optimizedParent));
            Assert.That(reference.AgentId(1), Is.GreaterThan(referenceParent));
            Assert.That(optimized.AgentId(1), Is.GreaterThan(optimizedParent));
            Assert.That(reference.State.Size[1], Is.EqualTo(1.875f));
            Assert.That(reference.State.VisualGrowth[1].divisionDurationSeconds, Is.Positive);
            Assert.That(reference.State.VisualGrowth[1].divisionElapsedSeconds, Is.EqualTo(.125f));
            Assert.That(optimized.NextLifecycleRandomValues(), Is.EqualTo(reference.NextLifecycleRandomValues()));
            Assert.That(reference.TotalCarbonAcrossLayers, Is.EqualTo(initialCarbon).Within(1e-7));
            Assert.That(optimized.TotalCarbonAcrossLayers, Is.EqualTo(reference.TotalCarbonAcrossLayers));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(material);
            UnityEngine.Object.DestroyImmediate(mesh);
        }
    }

    private static void AssertRenderDiagnosticSamples(ReplicatorMovementDiagnostics reference, ReplicatorMovementDiagnostics candidate)
    {
        var a = (List<ReplicatorMovementDiagnostics.TrackedOrganism>)Get(reference, "trackedOrganisms");
        var b = (List<ReplicatorMovementDiagnostics.TrackedOrganism>)Get(candidate, "trackedOrganisms");
        Assert.That(a.Count, Is.Positive);
        Assert.That(b.Count, Is.EqualTo(a.Count));
        for (int i = 0; i < a.Count; i++)
        {
            var x = b[i].latest;
            var y = a[i].latest;
            Assert.That((x.packedIndex, x.renderFrame, x.anomalies, b[i].alive),
                Is.EqualTo((y.packedIndex, y.renderFrame, y.anomalies, a[i].alive)));
            PassiveHorizontalEditModeAssertions.AssertVectorBits(x.renderedWorldPosition, y.renderedWorldPosition, "rendered position");
            PassiveHorizontalEditModeAssertions.AssertVectorBits(x.presentationOffsetWorld, y.presentationOffsetWorld, "render offset");
            PassiveHorizontalEditModeAssertions.AssertFloatBits(x.score, y.score, "movement diagnostic score");
        }
    }

    [TestCase(1d, 1d, 6.4f, .008d)]
    [TestCase(1d, .004d, 1.6f, .002d)]
    [TestCase(.003d, 1d, 2.4f, .003d)]
    public void RealRequestCompetitionCommitPipelineBalancesSubstrateLimits(double co2, double h2, float energy, double carbon)
    {
        using (var f = new Fixture(co2, h2))
        {
            double initial = f.TotalCarbon;
            f.AddAgent(); f.React();
            Assert.That(f.State.Energy[0], Is.EqualTo(energy).Within(2e-6));
            Assert.That(f.State.OrganicCStore[0], Is.EqualTo(carbon).Within(1e-8));
            Assert.That(f.TotalCarbon, Is.EqualTo(initial).Within(1e-7));
            f.AssertCleanAccounting();
        }
    }

    [Test]
    public void SixteenOrganismsShareBothLimitingInventoriesWithoutDuplicatingCarbon()
    {
        using (var f = new Fixture(.01d, .02d))
        {
            for (int i = 0; i < 16; i++) f.AddAgent();
            double initial = f.TotalCarbon;
            f.React();
            double carbon = 0d, energy = 0d;
            for (int i = 0; i < f.State.Count; i++)
            {
                carbon += f.State.OrganicCStore[i]; energy += f.State.Energy[i];
                Assert.That(f.State.OrganicCStore[i], Is.EqualTo(f.State.OrganicCStore[0]));
            }
            Assert.That(carbon, Is.EqualTo(.01d).Within(1e-8));
            Assert.That(energy, Is.EqualTo(8d).Within(2e-6));
            Assert.That(f.TotalCarbon, Is.EqualTo(initial).Within(1e-7));
            Assert.That(f.Inventory(GeodesicOceanResource.H2), Is.GreaterThanOrEqualTo(0d));
            f.AssertCleanAccounting();
        }
    }

    [Test]
    public void FullStoreDoesNotCompeteForResourcesOrDiscardItsExistingCarbon()
    {
        using (var f = new Fixture(.008d, .016d))
        {
            f.AddAgent(10f); f.AddAgent();
            double initial = f.TotalCarbon;
            f.React();
            Assert.That(f.State.OrganicCStore[0], Is.EqualTo(10f));
            Assert.That(f.State.Energy[0], Is.Zero);
            Assert.That(f.State.Energy[1], Is.EqualTo(6.4f).Within(1e-6));
            Assert.That(f.TotalCarbon, Is.EqualTo(initial).Within(1e-7));
            f.AssertCleanAccounting();
        }
    }

    [Test]
    public void ZeroWithdrawalNeverAwardsEnergyInTheRealPipeline()
    {
        using (var f = new Fixture(0d, 1d))
        {
            f.AddAgent(); f.React();
            Assert.That(f.State.Energy[0], Is.Zero);
            Assert.That(f.State.OrganicCStore[0], Is.Zero);
            Assert.That(f.Inventory(GeodesicOceanResource.H2), Is.EqualTo(1d));
            f.AssertCleanAccounting();
        }
    }

    [Test]
    public void HighVolumeTransfersAreMeasuredAndDiagnosticsDoNotChangeTheResult()
    {
        using (var observed = new Fixture(1d, 1d, 1e8d))
        using (var unobserved = new Fixture(1d, 1d, 1e8d))
        {
            observed.AddAgent(); unobserved.AddAgent();
            observed.React(true); unobserved.React(false);
            Assert.That(observed.State.Energy[0], Is.GreaterThan(0f));
            Assert.That(observed.Inventory(GeodesicOceanResource.CO2), Is.LessThan(1e8d));
            Assert.That(observed.State.Energy[0], Is.EqualTo(unobserved.State.Energy[0]));
            Assert.That(observed.State.OrganicCStore[0], Is.EqualTo(unobserved.State.OrganicCStore[0]));
            Assert.That(observed.Inventory(GeodesicOceanResource.CO2), Is.EqualTo(unobserved.Inventory(GeodesicOceanResource.CO2)));
            observed.AssertCleanAccounting();
        }
    }

    [TestCase(.3f)]
    [TestCase(.5f)]
    [TestCase(.7f)]
    public void ActualDivisionAndDeathRecyclingPreserveWholeSystemCarbon(float split)
    {
        using (var f = new Fixture(1d, 1d))
        {
            f.AddAgent(); f.React();
            double initial = f.TotalCarbon;
            float parentCarbon = f.State.OrganicCStore[0], parentEnergy = f.State.Energy[0];
            f.Lifecycle(1f, split);
            Assert.That(f.State.Count, Is.EqualTo(2), "Deterministic rate*dt=1 forces the existing eligible division path.");
            Assert.That(f.State.OrganicCStore[1], Is.EqualTo(parentCarbon * split));
            Assert.That((double)f.State.OrganicCStore[0] + f.State.OrganicCStore[1], Is.EqualTo(parentCarbon).Within(1e-9));
            Assert.That((double)f.State.Energy[0] + f.State.Energy[1], Is.EqualTo(parentEnergy - .2f).Within(1e-6));
            Assert.That(f.TotalCarbon, Is.EqualTo(initial).Within(1e-7));

            for (int i = 0; i < f.State.Count; i++) f.State.Age[i] = f.State.MaxLifespan[i] + 1f;
            f.Lifecycle(0f, split);
            Assert.That(f.State.Count, Is.Zero);
            Assert.That(f.Inventory(GeodesicOceanResource.OrganicC), Is.EqualTo(parentCarbon).Within(1e-9));
            Assert.That(f.TotalCarbon, Is.EqualTo(initial).Within(1e-7));
            double recycled = f.Inventory(GeodesicOceanResource.OrganicC);
            f.Lifecycle(0f, split);
            Assert.That(f.Inventory(GeodesicOceanResource.OrganicC), Is.EqualTo(recycled), "Removal/repeated lifecycle must not recycle twice.");
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void PreparedThermalSamplingMatchesReferenceAcrossVentSupportAndLayers(bool transformed)
    {
        using (var f = new Fixture(1d, 1d, withVents: true))
        {
            f.SetThermalMode(optimized: true);
            if (transformed) f.TransformPlanet();
            float center = f.AssertThermalParity(0, 1, f.VentPosition(0f));
            float gradient = f.AssertThermalParity(0, 1, f.VentPosition(.14f));
            Assert.That(center, Is.GreaterThan(gradient));
            Assert.That(gradient, Is.GreaterThan(290f));
            foreach (float offset in new[] { .079f, .08f, .081f, .199f, .2f, .201f })
                f.AssertThermalParity(0, 1, f.VentPosition(offset));
            Assert.That(f.AssertThermalParity(0, 1, f.VentPosition(.24f)), Is.EqualTo(290f));

            Assert.That(f.AssertThermalParity(0, 1, f.VentPosition(0f, 7.75f - .0001f)), Is.GreaterThan(290f));
            Assert.That(f.AssertThermalParity(0, 0, f.VentPosition(0f, 7.75f + .0001f)), Is.GreaterThan(300f));
            f.AssertThermalParity(f.NeighborCell, 1, f.WorldCellPosition(f.NeighborCell, 1));
            Assert.That(f.AssertThermalParity(f.FarCell, 0, f.WorldCellPosition(f.FarCell, 0)), Is.EqualTo(300f));
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void LifecycleThermalCacheFollowsMovementLayersAndPublishedTemperature(bool optimized)
    {
        using (var f = new Fixture(1d, 1d, withVents: true))
        {
            f.SetThermalMode(optimized);
            f.AddVentAgent(f.VentPosition(0f));
            float center = f.ReadLifecycleTemperature(0);
            Assert.That(f.ReadLifecycleTemperature(0), Is.EqualTo(center));
            f.State.Position[0] = f.VentPosition(.14f);
            float gradient = f.ReadLifecycleTemperature(0);
            Assert.That(gradient, Is.LessThan(center));
            f.State.CurrentOceanLayerIndex[0] = 0;
            float surface = f.ReadLifecycleTemperature(0);
            Assert.That(surface, Is.GreaterThan(gradient));

            f.PublishTemperature(310f, 290f);
            float warmed = f.ReadLifecycleTemperature(0);
            Assert.That(warmed, Is.GreaterThan(surface));
            var work = f.ThermalWork;
            Assert.That(work.CacheHits, Is.EqualTo(1));
            Assert.That(work.CacheMisses, Is.EqualTo(4));
            Assert.That(work.CacheKeyInvalidations, Is.EqualTo(3));
            Assert.That(work.InfluenceEvaluations, Is.GreaterThan(0));
            if (optimized) Assert.That(work.Candidates, Is.EqualTo(work.InfluenceEvaluations));
            else Assert.That(work.Candidates, Is.GreaterThan(work.InfluenceEvaluations));

            f.PublishVentSource(200f);
            Assert.That(f.ReadLifecycleTemperature(0), Is.LessThan(warmed));
            f.PublishTemperature(float.NaN, 290f);
            Assert.That(float.IsNaN(f.ReadLifecycleTemperature(0)), Is.True);
            f.PublishTemperature(310f, 290f);
            f.State.GeodesicCellIndex[0] = f.FarCell;
            f.State.Position[0] = f.WorldCellPosition(f.FarCell, 0);
            Assert.That(f.ReadLifecycleTemperature(0), Is.EqualTo(310f));
            f.State.Position[0] = new Vector3(float.NaN, 0f, 0f);
            Assert.That(float.IsNaN(f.ReadLifecycleTemperature(0)), Is.True);
            f.State.GeodesicCellIndex[0] = 0;
            f.State.Position[0] = f.VentPosition(0f);
            f.ClearThermalVents();
            Assert.That(f.ReadLifecycleTemperature(0), Is.EqualTo(310f));
        }
    }

    [Test]
    public void BurstLifecycleReadsMovedLayerAndPublishedBackground()
    {
        using var f = new Fixture(1d, 1d, withVents: true);
        f.SetThermalMode(true);
        f.EnableParallelThermalExecution();
        for (int i = 0; i < 2; i++)
        {
            f.AddVentAgent(f.WorldCellPosition(f.FarCell, 1));
            f.State.GeodesicCellIndex[i] = f.FarCell;
        }
        f.AssertBurstTemperatures(290f, 290f);
        f.State.Locomotion[0] = LocomotionType.PassiveDrift;
        f.State.NextPassiveVerticalDriftTime[0] = .01f;
        f.State.PrecisePassiveVerticalDeadline[0] = .01d;
        f.Move(.1f);
        Assert.That(f.State.CurrentOceanLayerIndex[0], Is.Zero);
        f.AssertBurstTemperatures(300f, 290f);
        f.PublishTemperature(315f, 278f);
        f.AssertBurstTemperatures(315f, 278f);
    }

    [Test]
    public void BurstLifecycleMatchesVentGradientAcrossBlocks()
    {
        using var f = new Fixture(1d, 1d, withVents: true);
        f.SetThermalMode(true);
        f.EnableParallelThermalExecution();
        var expected = new float[259];
        for (int i = 0; i < expected.Length; ++i)
        {
            Vector3 position = f.VentPosition(.05f + i * .0006f, 7.5f + (i % 19) * .01f);
            f.AddVentAgent(position);
            expected[i] = f.ReferenceTemperature(0, 1, position, 290f);
        }
        f.AssertBurstTemperatures(expected);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void BurstLifecycleSamplesIndividualVentPositionsAndReusedSlots(bool transformed)
    {
        using var f = new Fixture(1d, 1d, withVents: true);
        f.SetThermalMode(true);
        f.EnableParallelThermalExecution();
        f.AddVentAgent(f.VentPosition(0f));
        f.AddVentAgent(f.VentPosition(.14f));
        float Core() => f.AssertThermalParity(0, 1, f.State.Position[0]);
        float Edge() => f.AssertThermalParity(0, 1, f.State.Position[1]);
        Assert.That(Core(), Is.GreaterThan(Edge()));
        f.AssertBurstTemperatures(Core(), Edge());
        if (transformed) f.TransformPlanet();
        f.PublishVentSource(200f);
        f.State.Position[0] = f.VentPosition(.02f);
        foreach (float offset in new[] { .081f, .103f, .14f, .176f, .195f, .24f })
        {
            f.State.Position[1] = f.VentPosition(offset);
            f.AssertBurstTemperatures(Core(), Edge());
        }
        long survivor = f.AgentId(1);
        f.RemoveFirst();
        Assert.That(f.AgentId(0), Is.EqualTo(survivor));
        f.AddVentAgent(f.VentPosition(.11f));
        f.AssertBurstTemperatures(Core(), Edge());
        f.RebuildWithoutOutlets();
        f.AssertBurstTemperatures(290f, 290f);
    }

    [TestCase(false, false, false)]
    [TestCase(false, true, false)]
    [TestCase(true, false, false)]
    [TestCase(true, true, false)]
    [TestCase(true, true, true)]
    [Category("P15Lifecycle")]
    public void LifecyclePreservesThresholdBirthAndSwapBackTemperatureReads(bool optimizedSampling, bool optimizedExecution,
        bool parallelExecution)
    {
        if (parallelExecution && !GeodesicBiologyRuntime.LifecycleThermalBurstAvailable)
            Assert.Ignore("Burst is required for the parallel lifecycle case.");
        using (var f = new Fixture(1d, 1d, withVents: true))
        {
            f.SetThermalMode(optimized: true);
            Vector3 position = f.VentPosition(.14f);
            float threshold = f.AssertThermalParity(0, 1, position);
            f.SetThermalMode(optimizedSampling);
            f.EnableThermalExecution(optimizedExecution);
            if (parallelExecution) f.EnableParallelThermalExecution();
            f.SetStressMaintenanceMultiplier(1f);
            f.AddVentAgent(f.VentPosition(0f), .005f);
            long doomed = f.AgentId(0);
            f.State.Age[0] = f.State.MaxLifespan[0];
            float doomedTemperature = f.ReadLifecycleTemperature(0);
            f.AddVentAgent(position, .02f);
            f.State.OptimalTempMin[1] = threshold - 10f;
            f.State.OptimalTempMax[1] = threshold;
            f.AddVentAgent(position);
            long survivor = f.AgentId(2);
            f.State.OptimalTempMin[2] = threshold - 10f;
            f.State.OptimalTempMax[2] = BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(threshold) - 1);
            f.AddVentAgent(position);
            f.State.OptimalTempMin[3] = threshold - 8f;
            f.State.OptimalTempMax[3] = threshold - 4f;
            f.State.LethalTempMargin[3] = 8f;
            // Half thermal performance raises the .125 basal charge to exactly .1875.
            f.State.Energy[3] = .1875f;

            f.Lifecycle(1f, .5f, maintenance: .125f);
            if (parallelExecution) Assert.That(f.ParallelLifecycleCapacity, Is.GreaterThanOrEqualTo(4));
            Assert.That(f.State.Count, Is.EqualTo(3));
            Assert.That(f.AgentId(0), Is.Not.EqualTo(doomed));
            Assert.That(f.AgentId(2), Is.EqualTo(survivor));
            Assert.That(f.State.Age[0], Is.Zero);
            Assert.That(f.State.Position[0], Is.Not.EqualTo(position));
            Assert.That(f.State.CanReplicate[1], Is.True);
            Assert.That(f.State.CanReplicate[2], Is.False);
            Assert.That(f.State.OrganicCStore[0], Is.EqualTo(.01f));
            Assert.That(f.State.OrganicCStore[1], Is.EqualTo(.01f));
            float expectedDivisionEnergy = (2f - .125f - .2f) * .5f;
            Assert.That(f.State.Energy[0], Is.EqualTo(expectedDivisionEnergy));
            Assert.That(f.State.Energy[1], Is.EqualTo(expectedDivisionEnergy));
            Assert.That(f.Inventory(GeodesicOceanResource.OrganicC, 1), Is.EqualTo(.005d).Within(1e-9));
            float newborn = f.ReadLifecycleTemperature(0);
            Assert.That(newborn, Is.Not.EqualTo(doomedTemperature));
            Assert.That(newborn, Is.EqualTo(f.ReferenceTemperature(0, 1, f.State.Position[0], 290f)));
            Assert.That(f.State.CanReplicate[0], Is.EqualTo(newborn >= threshold - 10f && newborn <= threshold));
        }
    }

    [Test]
    public void ParallelLifecycleReplaysSparseEventsAcrossBlocksAndGrowth()
    {
        if (!GeodesicBiologyRuntime.LifecycleThermalBurstAvailable) Assert.Ignore("Burst required");
        using var scalar = new Fixture(1d, 1d, withVents: true);
        using var parallel = new Fixture(1d, 1d, withVents: true);
        foreach (var f in new[] { scalar, parallel })
        {
            f.UseManagerPalette(f == parallel);
            for (int i = 0; i < 256; i++)
            {
                f.AddVentAgent(f.VentPosition(.14f), i % 2 == 0 ? .02f : 0f);
                f.State.OptimalTempMin[i] = 270f;
                f.State.OptimalTempMax[i] = 450f;
                f.State.Metabolism[i] = MetabolismType.Photosynthesis;
            }
            f.Lifecycle(0f, .5f, trialSeconds: 0f);
            f.State.Energy[128] = 0f; // Funds the highest eligible parent in the lower block.
            f.Lifecycle(32f, .5f, cap: 256, trialSeconds: .5f);
            Assert.That(f.State.OrganicCStore[126], Is.EqualTo(.01f));
            Assert.That(f.State.OrganicCStore[130], Is.EqualTo(.02f));
            f.Lifecycle(32f, .5f, cap: 270, trialSeconds: .5f);
            Assert.That(f.State.Count, Is.EqualTo(270));
        }
        Assert.That(parallel.ParallelLifecycleCapacity, Is.GreaterThanOrEqualTo(256));
        Assert.That(parallel.NextLifecycleRandomValues(), Is.EqualTo(scalar.NextLifecycleRandomValues()));
        for (int i = 0; i < scalar.State.Count; i++)
        {
            Assert.That(parallel.State.Age[i], Is.EqualTo(scalar.State.Age[i]));
            Assert.That(parallel.State.Energy[i], Is.EqualTo(scalar.State.Energy[i]));
            Assert.That(parallel.State.OrganicCStore[i], Is.EqualTo(scalar.State.OrganicCStore[i]));
            Assert.That(parallel.State.Color[i], Is.EqualTo(scalar.State.Color[i]));
            Assert.That(parallel.AgentAt(i).color, Is.EqualTo(scalar.AgentAt(i).color));
        }
    }

    [TestCase(0f, false)]
    [TestCase(.5f, false)]
    [TestCase(.5f, true)]
    [Category("P15Lifecycle")]
    public void LifecyclePreservesCapOrderMortalityAndRandomStreams(float trialSeconds, bool oldAge)
    {
        if (!GeodesicBiologyRuntime.LifecycleThermalBurstAvailable)
            Assert.Ignore("Burst is required for parallel lifecycle parity.");
        using var scalar = new Fixture(1d, 1d, withVents: true);
        using var parallel = new Fixture(1d, 1d, withVents: true);
        parallel.EnableParallelThermalExecution();
        foreach (var f in new[] { scalar, parallel })
        {
            var settings = GeodesicBiologyTemperatureSettings.Default;
            settings.DirectDamageEnabled = true;
            settings.ExtremeHeatKelvin = 275f;
            settings.HeatExposureDeathSeconds = .125f;
            settings.StressMaintenanceMultiplier = 0f;
            settings.MutationChance = 1f;
            f.SetLifecycleSettings(settings);
            for (int i = 0; i < 4; i++)
            {
                f.AddVentAgent(f.VentPosition(.14f), .02f);
                f.State.OptimalTempMin[i] = 270f;
                f.State.OptimalTempMax[i] = 450f;
            }
            f.State.Metabolism[3] = MetabolismType.Photosynthesis;
            f.State.VisualGrowth[3].divisionDurationSeconds = 2f;
            f.State.VisualGrowth[3].divisionElapsedSeconds = .25f;
            f.State.OptimalTempMin[2] = 150f;
            f.State.OptimalTempMax[2] = 160f;
            f.State.Energy[2] = .125f;
            f.State.ColdTemperatureExposureSeconds[3] = 2f;
            f.State.HeatTemperatureExposureSeconds[3] = .1f;
            if (oldAge) f.State.Age[2] = f.State.MaxLifespan[2];
            long first = f.AgentId(0), parent = f.AgentId(1), blocked = f.AgentId(3);

            f.Lifecycle(32f, .5f, maintenance: .125f, cap: 4, trialSeconds: trialSeconds, recordDeaths: true);

            Assert.That(f.Deaths, Is.EqualTo(new[] { oldAge ? DeathCause.OldAge : DeathCause.EnergyDepletion }));
            Assert.That(f.AgentId(0), Is.EqualTo(first));
            Assert.That(f.AgentId(1), Is.EqualTo(parent));
            Assert.That(f.AgentId(2), Is.EqualTo(blocked), "Swap-back moved the parent that was blocked at cap.");
            Assert.That(f.State.ColdTemperatureExposureSeconds[2], Is.EqualTo(1f));
            Assert.That(f.State.HeatTemperatureExposureSeconds[2], Is.Zero);
            Assert.That(f.State.CanReplicate[2], Is.True);
            Assert.That(f.State.VisualGrowth[2].divisionElapsedSeconds, Is.EqualTo(1.25f));
            Assert.That(f.State.OrganicCStore[2], Is.EqualTo(.02f));
            Assert.That(f.State.OrganicCStore[0], Is.EqualTo(.02f));
            Assert.That(f.State.Count, Is.EqualTo(trialSeconds == 0f ? 3 : 4));
            if (trialSeconds != 0f)
            {
                Assert.That(f.State.OrganicCStore[1], Is.EqualTo(.01f));
                Assert.That(f.State.OrganicCStore[3], Is.EqualTo(.01f));
                Assert.That(f.State.Age[3], Is.Zero);
                Assert.That(f.State.ColdTemperatureExposureSeconds[3], Is.Zero);
                Assert.That(f.State.HeatTemperatureExposureSeconds[3], Is.Zero);
            }
        }

        Assert.That(parallel.ParallelLifecycleCapacity, Is.GreaterThanOrEqualTo(4));
        var expectedReproduction = new System.Random(123456);
        if (trialSeconds != 0f)
        {
            expectedReproduction.NextDouble(); // Only B gets a trial.
            expectedReproduction.NextDouble(); // Daughter movement seed.
        }
        var scalarNext = scalar.NextLifecycleRandomValues();
        Assert.That(scalarNext.Reproduction, Is.EqualTo(expectedReproduction.Next()));
        Assert.That(parallel.NextLifecycleRandomValues(), Is.EqualTo(scalarNext));
        Assert.That(parallel.LifecycleMaintenancePaid, Is.EqualTo(scalar.LifecycleMaintenancePaid));
        Assert.That(parallel.Inventory(GeodesicOceanResource.OrganicC, 1),
            Is.EqualTo(scalar.Inventory(GeodesicOceanResource.OrganicC, 1)));
        for (int i = 0; i < scalar.State.Count; i++)
        {
            Assert.That(parallel.State.Energy[i], Is.EqualTo(scalar.State.Energy[i]));
            Assert.That(parallel.State.Age[i], Is.EqualTo(scalar.State.Age[i]));
            Assert.That(parallel.State.Metabolism[i], Is.EqualTo(scalar.State.Metabolism[i]));
            Assert.That(parallel.State.OptimalTempMin[i], Is.EqualTo(scalar.State.OptimalTempMin[i]));
            Assert.That(parallel.State.OptimalTempMax[i], Is.EqualTo(scalar.State.OptimalTempMax[i]));
            Assert.That(parallel.State.Color[i], Is.EqualTo(scalar.State.Color[i]));
            Assert.That(parallel.AgentAt(i).color, Is.EqualTo(scalar.AgentAt(i).color));
        }
    }

    [TestCase(true, false)]
    [TestCase(true, true)]
    [TestCase(false, true)]
    public void ParallelRequestDemandPreservesDistinctVentTemperaturesWithinOneNode(bool native, bool transformed)
    {
        if (!GeodesicBiologyRuntime.ReactionDemandBurstAvailable)
            Assert.Ignore("Burst is required for the parallel request comparison.");

        using var serial = new Fixture(1d, 1d, withVents: true);
        using var parallel = new Fixture(1d, 1d, withVents: true);
        parallel.EnableParallelRequestDemand();
        parallel.SetThermalMode(native);
        foreach (var fixture in new[] { serial, parallel })
        {
            if (transformed) fixture.TransformPlanet();
            fixture.AddVentAgent(fixture.VentPosition(0f));
            fixture.AddVentAgent(fixture.VentPosition(.14f));
            fixture.Step(.5f, 0f, 10, GeodesicBiologyTemperatureSettings.Default);
            Assert.That(fixture.State.Count, Is.EqualTo(2));
            Assert.That(fixture.State.GeodesicCellIndex[0], Is.EqualTo(fixture.State.GeodesicCellIndex[1]));
            Assert.That(fixture.State.CurrentOceanLayerIndex[0], Is.EqualTo(fixture.State.CurrentOceanLayerIndex[1]));
            Assert.That(fixture.RequestTemperature(0), Is.GreaterThan(fixture.RequestTemperature(1)));
        }

        for (int i = 0; i < 2; i++)
        {
            parallel.AssertRequestSampling(i, native);
            Assert.That(parallel.RequestTemperature(i), Is.EqualTo(serial.RequestTemperature(i)));
            Assert.That(parallel.RequestTemperature(i), Is.EqualTo(
                parallel.ReferenceTemperature(0, 1, parallel.State.Position[i], 290f)));
            Assert.That(parallel.State.Energy[i], Is.EqualTo(serial.State.Energy[i]));
            Assert.That(parallel.State.OrganicCStore[i], Is.EqualTo(serial.State.OrganicCStore[i]));
        }
    }

    [Test]
    public void DemandMatchesScalarAcrossVentGradientAndPublicationChanges()
    {
        if (!GeodesicBiologyRuntime.ReactionDemandBurstAvailable) Assert.Ignore("Burst required.");
        using var f = new Fixture(1d, 1d, withVents: true);
        f.SetThermalMode(true);
        f.EnableParallelRequestDemand();
        const int count = 1025;
        var random = new System.Random(123456);
        for (int i = 0; i < count; ++i) f.AddVentAgent(f.VentPosition(0f));
        foreach (float background in new[] { 290f, 283.7412f, 312.8934f, 277.153f })
        {
            f.PublishTemperature(300f, background);
            for (int i = 0; i < count; ++i)
                f.State.Position[i] = f.VentPosition((float)random.NextDouble() * .22f,
                    7.48f + (float)random.NextDouble() * .2f);
            f.Step(.25f, 0f, count, GeodesicBiologyTemperatureSettings.Default);
            f.AssertRequestSampling(count - 1, true);
            for (int i = 0; i < count; ++i)
            {
                float reference = f.ReferenceTemperature(0, 1, f.State.Position[i], background);
                Assert.That(BitConverter.SingleToInt32Bits(f.RequestTemperature(i)),
                    Is.EqualTo(BitConverter.SingleToInt32Bits(reference)), $"slot {i} at {background:R} K");
            }
        }
    }

    [Test]
    public void DemandSamplesLayerAfterMovementAndRefreshesBothBackgrounds()
    {
        if (!GeodesicBiologyRuntime.ReactionDemandBurstAvailable) Assert.Ignore("Burst required.");
        using var f = new Fixture(1d, 1d, withVents: true);
        f.SetThermalMode(true);
        f.EnableParallelRequestDemand();
        for (int i = 0; i < 2; i++)
        {
            f.AddVentAgent(f.WorldCellPosition(f.FarCell, 1));
            f.State.GeodesicCellIndex[i] = f.FarCell;
        }
        void Check(float first, float second)
        {
            f.Step(.25f, 0f, 10, GeodesicBiologyTemperatureSettings.Default);
            f.AssertRequestSampling(0, true);
            f.AssertRequestSampling(1, true);
            Assert.That(f.RequestTemperature(0), Is.EqualTo(first));
            Assert.That(f.RequestTemperature(1), Is.EqualTo(second));
        }
        Check(290f, 290f);
        f.State.Locomotion[0] = LocomotionType.PassiveDrift;
        f.State.NextPassiveVerticalDriftTime[0] = .26f;
        f.State.PrecisePassiveVerticalDeadline[0] = .26d;
        Check(300f, 290f);
        Assert.That(f.State.CurrentOceanLayerIndex[0], Is.Zero);
        f.State.Locomotion[0] = LocomotionType.Anchored;
        f.PublishTemperature(315f, 278f);
        Check(315f, 278f);
    }

    [Test]
    public void ManagedModesMatchOrderedLifecycleAcrossVariableSteps() => CompareOrderedLifecycleAcrossVariableSteps(null);

    [Test]
    public void ActiveModesMatchReactionsAndOrderedLifecycle() =>
        CompareOrderedLifecycleAcrossVariableSteps(null, compareActive: true);

    [Test]
    public void LifecycleAttributionPreservesOrderedStateAndRandomStreams() =>
        CompareOrderedLifecycleAcrossVariableSteps(null, compareAttribution: true);

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void ColorAttributionObservesTheArrayUsedByTheOriginalAssignment(bool detailed, bool sampledVisit)
    {
        using var fixture = new Fixture(1d, 1d);
        fixture.AddAgent();
        fixture.AddAgent();
        fixture.EnableThermalExecution(true);
        fixture.SetupAttributionReplay(detailed, benchmarkWork: !detailed && sampledVisit, sampledVisit: sampledVisit);
        var first = fixture.AgentAt(0);
        var callbackTarget = fixture.AgentAt(1);
        var originalColors = fixture.State.NativeColor;
        // The packed color is already red, while the companion still needs the callback's result.
        originalColors[1] = Color.red;
        int calls = 0;
        fixture.SetColorResolver((_, _, _, _) =>
        {
            calls++;
            typeof(ReplicatorPopulationState).GetField("nativeColor", Private).SetValue(fixture.State, null);
            fixture.SetColorResolver(null);
            return Color.red;
        });

        try
        {
            fixture.Step(.03125f, 0f, 2, GeodesicBiologyTemperatureSettings.Default);
            Assert.That(originalColors[1], Is.EqualTo(Color.red));
            Assert.That(fixture.State.Color.Length, Is.Zero);
        }
        finally
        {
            typeof(ReplicatorPopulationState).GetField("nativeColor", Private).SetValue(fixture.State, originalColors);
        }
        Assert.That(callbackTarget.color, Is.EqualTo(Color.red));
        Assert.That(first.color, Is.EqualTo(Color.white));
        Assert.That(calls, Is.EqualTo(1));
        if (detailed)
            Assert.That(fixture.AttributionCounts[(int)LifecycleAttributionCounters.Counter.UnchangedPackedColor],
                Is.EqualTo(sampledVisit ? 1 : 0));
        else
            Assert.That(fixture.AttributionCounts, Is.Null);
        Assert.That(fixture.ThermalWork.Evaluated, Is.EqualTo(detailed || sampledVisit ? 2 : 0));
    }

    [Test]
    public void ColorResolverCanGrowPopulationWithoutWritingRetiredStorage()
    {
        using var f = new Fixture(1d, 1d);
        for (int i = 0; i < 4; i++)
        {
            f.AddAgent();
            f.State.Energy[i] = 1f;
        }
        uint storage = f.State.StorageVersion;
        f.SetColorResolver((_, _, _, _) =>
        {
            f.SetColorResolver(null);
            f.AddAgent();
            return Color.red;
        });
        f.Lifecycle(0f, .5f, trialSeconds: 0f);
        Assert.That(f.State.StorageVersion, Is.Not.EqualTo(storage));
        Assert.That(f.State.Color[3], Is.EqualTo(Color.red));
        Assert.That(f.AgentAt(3).color, Is.EqualTo(Color.red));
        Assert.That(f.State.Age[4], Is.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ColorCallbackExceptionPropagatesBeforeEitherColorWrite(bool detailed)
    {
        using var fixture = new Fixture(1d, 1d);
        fixture.AddAgent();
        fixture.AddAgent();
        fixture.EnableThermalExecution(true);
        fixture.SetupAttributionReplay(detailed);
        var exception = new InvalidOperationException("Color callback failed");
        int calls = 0;
        fixture.SetColorResolver((_, _, _, _) => { calls++; throw exception; });

        Assert.That(Assert.Throws<InvalidOperationException>(() =>
            fixture.Step(.03125f, 0f, 2, GeodesicBiologyTemperatureSettings.Default)), Is.SameAs(exception));
        Assert.That(calls, Is.EqualTo(1));
        Assert.That(fixture.State.Color[1], Is.EqualTo(Color.white));
        Assert.That(fixture.AgentAt(1).color, Is.EqualTo(Color.white));
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void PassiveModesMatchThermalReactionsAndLifecycleAcrossVariableSteps(int executionMode)
    {
        if (executionMode >= (int)PassiveMovementExecutionMode.BurstSequential && !GeodesicBiologyRuntime.PassiveBurstAvailable)
            Assert.Inconclusive("Burst is unavailable. Run with Burst enabled for native replay coverage.");
        CompareOrderedLifecycleAcrossVariableSteps((PassiveMovementExecutionMode)executionMode);
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [Category("P2bRadialPose")]
    public void RadialPoseModesMatchReactionsAndOrderedLifecycle(int executionMode)
    {
        if (executionMode >= (int)PassiveMovementExecutionMode.BurstSequential && !GeodesicBiologyRuntime.PassiveBurstAvailable)
            Assert.Inconclusive("Burst is unavailable. Run with Burst enabled for native replay coverage.");
        CompareOrderedLifecycleAcrossVariableSteps((PassiveMovementExecutionMode)executionMode, compareRadialPose: true);
    }

    private static void CompareOrderedLifecycleAcrossVariableSteps(PassiveMovementExecutionMode? passiveMode,
        bool compareRadialPose = false, bool compareActive = false, bool compareAttribution = false)
    {
        using var reference = new Fixture(1d, 1d, withVents: true);
        using var optimized = new Fixture(1d, 1d, withVents: true);
        reference.SetPassiveMode(compareRadialPose ? passiveMode.Value : PassiveMovementExecutionMode.ReferenceManaged);
        optimized.SetPassiveMode(passiveMode ?? PassiveMovementExecutionMode.ReferenceManaged);
        reference.SetRadialPoseMode(PassiveRadialPoseExecutionMode.ReferenceManaged);
        optimized.SetRadialPoseMode(compareRadialPose
            ? PassiveRadialPoseExecutionMode.OptimizedManaged : PassiveRadialPoseExecutionMode.ReferenceManaged);
        if (compareActive) optimized.SetActiveMode(ActiveMovementExecutionMode.OptimizedManaged);
        var settings = GeodesicBiologyTemperatureSettings.Default;
        settings.HeatExposureDeathSeconds = .0625f;
        settings.ReplicationMinEfficiency = .75f;
        settings.MutationChance = 1f;
        var fixtures = new[] { reference, optimized };
        var carbonBefore = new double[fixtures.Length];
        for (int i = 0; i < fixtures.Length; i++)
        {
            var f = fixtures[i];
            f.EnableThermalExecution(compareActive || passiveMode.HasValue || compareAttribution || i != 0);
            if (compareAttribution) f.SetupAttributionReplay(i != 0);
            f.SetThermalMode(optimized: true);
            f.PublishVentSource(130f);
            f.SeedInventory(GeodesicOceanResource.CO2, 1, 1d);
            f.SeedInventory(GeodesicOceanResource.H2, 1, 1d);
            for (int agent = 0; agent < 4; agent++)
                f.AddVentAgent(f.VentPosition(.14f), .02f);
            f.AddVentAgent(f.VentPosition(.02f, 7.84f));
            foreach (int doomed in new[] { 0, 2, 3 })
            {
                f.State.OptimalTempMin[doomed] = 150f;
                f.State.OptimalTempMax[doomed] = 160f;
                f.State.HeatTemperatureExposureSeconds[doomed] = 1f;
            }
            f.State.Age[0] = f.State.MaxLifespan[0];
            f.State.CurrentOceanLayerIndex[0] = f.State.PreferredOceanLayerIndex[0] = 0;
            f.State.Position[0] = f.WorldCellPosition(0, 0);
            f.State.Energy[2] = 0f;
            f.State.OptimalTempMin[1] = 150f;
            f.State.OptimalTempMax[1] = 450f;
            f.State.Locomotion[4] = LocomotionType.PassiveDrift;
            f.State.OptimalTempMin[4] = 310f;
            f.State.OptimalTempMax[4] = 450f;
            carbonBefore[i] = f.TotalCarbonAcrossLayers;
            long parent = f.AgentId(1), survivor = f.AgentId(4);
            Vector3 beforeMovement = f.State.Position[4];
            Assert.That(f.ReferenceTemperature(0, 1, beforeMovement, 290f), Is.EqualTo(290f));

            f.Step(.0625f, 16f, 4, settings);
            Assert.That(f.Deaths, Is.EqualTo(new[] { DeathCause.TemperatureTooHigh, DeathCause.EnergyDepletion, DeathCause.OldAge }));
            Assert.That(f.State.Count, Is.EqualTo(3));
            Assert.That(f.AgentId(0), Is.GreaterThan(survivor), "The last swap-back moved the new daughter.");
            Assert.That(f.AgentId(1), Is.EqualTo(parent));
            Assert.That(f.AgentId(2), Is.EqualTo(survivor), "Swap-back also moved the already visited survivor.");
            Assert.That(f.State.Age[0], Is.Zero);
            Assert.That(f.State.ColdTemperatureExposureSeconds[0], Is.Zero);
            Assert.That(f.State.HeatTemperatureExposureSeconds[0], Is.Zero);
            Assert.That(f.State.LethalTempMargin[0], Is.Not.EqualTo(f.State.LethalTempMargin[1]));
            Assert.That(f.State.Age[2], Is.EqualTo(.0625f));
            Assert.That(f.State.Position[2], Is.Not.EqualTo(beforeMovement));
            Assert.That(f.State.CanReplicate[2], Is.True, "Readiness uses the post-movement vent exposure.");
            var work = f.ThermalWork;
            float movedTemperature = f.ReadLifecycleTemperature(2);
            Assert.That(movedTemperature, Is.GreaterThan(290f));
            Assert.That(f.ReadLifecycleTemperature(2), Is.EqualTo(movedTemperature));
            Assert.That(f.ThermalWork.CacheMisses, Is.EqualTo(work.CacheMisses + 1));
            Assert.That(f.ThermalWork.CacheHits, Is.EqualTo(work.CacheHits + 1));
            if (compareActive)
                f.State.Locomotion[1] = LocomotionType.Flagellum;
        }
        int step = 1;
        AssertLifecycleStateMatches(reference, optimized, passiveMode, step, .0625f);

        foreach (var (dt, cap, rate) in new[] { (.1875f, 3, 16f), (.025f, 4, 0f), (.125f, 4, 4f), (.03125f, 4, 4f) })
        {
            foreach (var f in fixtures)
            {
                f.Step(dt, rate, cap, settings);
                if (cap == 3) Assert.That(f.State.Count, Is.EqualTo(3), "At capacity the gated reproduction does not create a daughter.");
            }
            AssertLifecycleStateMatches(reference, optimized, passiveMode, ++step, dt);
            if (compareActive) AssertActiveStateBits(reference.State, optimized.State);
        }
        for (int i = 0; i < fixtures.Length; i++)
        {
            Assert.That(fixtures[i].Inventory(GeodesicOceanResource.CO2, 1), Is.LessThan(1d));
            Assert.That(fixtures[i].TotalCarbonAcrossLayers, Is.EqualTo(carbonBefore[i]).Within(1e-7));
        }
        if (passiveMode.HasValue) AssertPassiveBackend(optimized.PassiveWork, passiveMode.Value);
        if (compareRadialPose)
        {
            AssertPassiveBackend(reference.PassiveWork, passiveMode.Value);
            Assert.That(optimized.NextLifecycleRandomValues(), Is.EqualTo(reference.NextLifecycleRandomValues()));
        }
        if (compareActive)
        {
            Assert.That(optimized.ActiveWork.ActiveOptimizedSlots, Is.Positive);
            Assert.That(optimized.NextLifecycleRandomValues(), Is.EqualTo(reference.NextLifecycleRandomValues()));
        }
        if (compareAttribution)
        {
            Assert.That(reference.AttributionCounts, Is.Null);
            Assert.That(optimized.AttributionCounts[(int)LifecycleAttributionCounters.Counter.Optimal], Is.Positive);
            Assert.That(optimized.AttributionCounts[(int)LifecycleAttributionCounters.Counter.UnchangedPackedColor], Is.Positive);
            Assert.That(optimized.AttributionCounts[(int)LifecycleAttributionCounters.Counter.DivisionTrials], Is.Positive);
            Assert.That(optimized.ThermalWork.Evaluated, Is.EqualTo(reference.ThermalWork.Evaluated));
            Assert.That(optimized.NextLifecycleRandomValues(), Is.EqualTo(reference.NextLifecycleRandomValues()));
        }
    }

    [TestCase(true, true)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    public void ActiveModesMatchPackedMovementAcrossEvents(bool chemotaxis, bool metabolism)
    {
        using var reference = new Fixture(1d, 1d, withVents: true);
        using var optimized = new Fixture(1d, 1d, withVents: true);
        optimized.SetActiveMode(ActiveMovementExecutionMode.OptimizedManaged);
        foreach (var f in new[] { reference, optimized })
            f.PrepareActiveMovementCases(chemotaxis, metabolism);

        foreach (float dt in new[] { 0f, .000001f, .099999f, .025f, .275f, .1f, .25f, .25f })
        {
            foreach (var f in new[] { reference, optimized })
            {
                if (dt == .275f)
                {
                    f.TransformPlanet();
                    f.PublishTemperature(320f, 275f);
                    f.SeedInventory(GeodesicOceanResource.H2, 1, -1d);
                }
                f.Move(dt);
            }
            AssertActiveStateBits(reference.State, optimized.State);
        }
        var expected = reference.ActiveWork;
        var work = optimized.ActiveWork;
        Assert.That(work.ActiveOptimizedSlots, Is.Positive);
        Assert.That(work.ActiveExceptionalFallbacks, Is.Positive);
        Assert.That(work.ActiveEntryRepairs, Is.Positive);
        Assert.That(work.ActiveZeroSubstepSlots, Is.Positive);
        Assert.That(work.ActiveMultiSubstepSlots, Is.Positive);
        Assert.That(work.ActiveSingleSubstepSlots, Is.Positive);
        Assert.That(work.CellCrossings, Is.Positive);
        Assert.That(optimized.ActiveCounter("landBoundaryRejections"), Is.Positive);
        Assert.That(work.ActiveDepthRejections, Is.Positive);
        Assert.That(work.Senses, Is.Positive);
        Assert.That(work.Senses, Is.LessThan(work.IntegrationSteps));
        Assert.That(work.VerticalTrials, Is.Positive);
        Assert.That(work.ActiveVerticalArrivals, Is.Positive);
        Assert.That(optimized.ActiveCounter("activeLayerTransitions"), Is.Positive);
        Assert.That(optimized.ActiveCounter("energyLimitedSteps"), Is.Positive);
        Assert.That((work.IntegrationSteps, work.Senses, work.HabitatObservations, work.CellCrossings,
                work.VerticalTrials, work.ActiveVerticalArrivals, work.ActiveDepthRejections),
            Is.EqualTo((expected.IntegrationSteps, expected.Senses, expected.HabitatObservations, expected.CellCrossings,
                expected.VerticalTrials, expected.ActiveVerticalArrivals, expected.ActiveDepthRejections)));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ParallelMovementPublishesMixedSlotsBeforeNextSlice(bool precise)
    {
        if (!GeodesicBiologyRuntime.PassiveBurstAvailable) Assert.Ignore("Burst required");
        using var scalar = new Fixture(1d, 1d, withVents: true);
        using var jobs = new Fixture(1d, 1d, withVents: true);
        foreach (var f in new[] { scalar, jobs })
        {
            f.PrepareActiveMovementCases(true, true);
            f.UseMovementJobs(f == jobs);
            f.State.PreciseDeadlines = precise;
            for (int i = 10; i < 145; ++i)
            {
                f.AddVentAgent(f.WorldCellPosition(0, 1));
                f.State.Locomotion[i] = i % 3 == 0 ? LocomotionType.Amoeboid : LocomotionType.PassiveDrift;
                f.State.MovementSeed[i] = i / 145f;
            }
            f.State.NextPassiveVerticalDriftTime[9] = .01f;
            f.State.PrecisePassiveVerticalDeadline[9] = .01;
        }
        foreach (float dt in new[] { .04f, .06f, .1f, .1f, .1f, .2f, .1f, .1f })
        {
            foreach (var f in new[] { scalar, jobs })
            {
                if (dt == .2f) f.TransformPlanet();
                f.Move(dt);
            }
            AssertActiveStateBits(scalar.State, jobs.State);
            for (int i = 0; i < jobs.State.Count; i++)
            {
                AssertBits(jobs.State.PassiveWanderRate[i], scalar.State.PassiveWanderRate[i], "wander");
                AssertBits(jobs.State.PassiveTargetWanderRate[i], scalar.State.PassiveTargetWanderRate[i], "target");
                AssertBits(jobs.State.PrecisePassiveWanderDeadline[i], scalar.State.PrecisePassiveWanderDeadline[i], "wander time");
                AssertBits(jobs.State.PrecisePassiveVerticalDeadline[i], scalar.State.PrecisePassiveVerticalDeadline[i], "drift time");
                AssertBits(jobs.State.NextPassiveWanderUpdateTime[i], scalar.State.NextPassiveWanderUpdateTime[i], "float wander time");
                AssertBits(jobs.State.NextPassiveVerticalDriftTime[i], scalar.State.NextPassiveVerticalDriftTime[i], "float drift time");
            }
        }
        Assert.That(jobs.SwimSteps, Is.Positive);
        Assert.That(jobs.PassiveWork.BurstParallelBatches, Is.Positive);
        Assert.That(jobs.ActiveWork.CellCrossings, Is.Positive);
        Assert.That(jobs.ActiveCounter("landBoundaryRejections"), Is.Positive);
        Assert.That(jobs.ActiveCounter("activeLayerTransitions"), Is.Positive);
        Assert.That(jobs.ActiveWork.ActiveVerticalArrivals, Is.Positive);
        Assert.That(jobs.ActiveWork.ActiveDepthRejections, Is.Positive);
    }

    private static void AssertActiveStateBits(ReplicatorPopulationState reference, ReplicatorPopulationState candidate)
    {
        Assert.That(candidate.Count, Is.EqualTo(reference.Count));
        for (int i = 0; i < reference.Count; i++)
        {
            string slot = $"active replay slot {i}";
            Assert.That(candidate.GeodesicCellIndex[i], Is.EqualTo(reference.GeodesicCellIndex[i]), slot);
            Assert.That(candidate.CurrentOceanLayerIndex[i], Is.EqualTo(reference.CurrentOceanLayerIndex[i]), slot);
            Assert.That(candidate.PreferredOceanLayerIndex[i], Is.EqualTo(reference.PreferredOceanLayerIndex[i]), slot);
            Assert.That(candidate.Locomotion[i], Is.EqualTo(reference.Locomotion[i]), slot);
            AssertBits(candidate.ActiveMovement[i], reference.ActiveMovement[i], $"{slot} memory");
            AssertBits(candidate.Position[i], reference.Position[i], $"{slot} position");
            AssertBits(candidate.Rotation[i], reference.Rotation[i], $"{slot} rotation");
            AssertBits(candidate.CurrentDirection[i], reference.CurrentDirection[i], $"{slot} direction");
            AssertBits(candidate.MoveDirection[i], reference.MoveDirection[i], $"{slot} heading");
            AssertBits(candidate.DesiredMoveDirection[i], reference.DesiredMoveDirection[i], $"{slot} desired heading");
            AssertBits(candidate.PassiveDriftDirection[i], reference.PassiveDriftDirection[i], $"{slot} local direction");
            AssertBits(candidate.PassiveDriftTangent[i], reference.PassiveDriftTangent[i], $"{slot} local tangent");
            AssertBits(candidate.PassiveVisualRadius[i], reference.PassiveVisualRadius[i], $"{slot} radius");
            AssertBits(candidate.Energy[i], reference.Energy[i], $"{slot} energy");
            AssertBits(candidate.TumbleProbability[i], reference.TumbleProbability[i], $"{slot} hazard");
            AssertBits(candidate.LastHabitatValue[i], reference.LastHabitatValue[i], $"{slot} habitat value");
        }
    }

    private static void AssertBits(object candidate, object reference, string label)
    {
        if (candidate is float single)
            Assert.That(BitConverter.SingleToInt32Bits(single), Is.EqualTo(BitConverter.SingleToInt32Bits((float)reference)), label);
        else if (candidate is double number)
            Assert.That(BitConverter.DoubleToInt64Bits(number), Is.EqualTo(BitConverter.DoubleToInt64Bits((double)reference)), label);
        else if (candidate.GetType().IsPrimitive)
            Assert.That(candidate, Is.EqualTo(reference), label);
        else
            foreach (var field in candidate.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public))
                AssertBits(field.GetValue(candidate), field.GetValue(reference), label + "." + field.Name);
    }

#if UNITY_EDITOR
    [Test]
    public void ActiveCallbackFallbackObservesEarlierPoseAndChangesLaterSlot()
    {
        using var reference = new Fixture(1d, 1d, withVents: true);
        using var optimized = new Fixture(1d, 1d, withVents: true);
        optimized.SetActiveMode(ActiveMovementExecutionMode.OptimizedManaged);
        foreach (var f in new[] { reference, optimized })
        {
            f.PrepareActiveMovementCases(true, true);
            Vector3 priorPose = f.State.Position[0];
            var observed = new List<int>();
            f.SetSteeringOverride((slot, state, observation) =>
            {
                observed.Add(slot);
                if (slot == 0) state.Energy[1] = 0f;
                if (slot == 1)
                {
                    Assert.That(state.Position[0], Is.Not.EqualTo(priorPose));
                    Assert.That(state.Energy[1], Is.Zero);
                }
                return observation;
            });
            f.Move(.1f);
            Assert.That(observed.Take(2), Is.EqualTo(new[] { 0, 1 }));
        }
        AssertActiveStateBits(reference.State, optimized.State);
        Assert.That(optimized.ActiveWork.ActiveCallbackFallbacks, Is.Positive);
        Assert.That(optimized.ActiveWork.ActiveOptimizedSlots, Is.Zero);
        Assert.That(optimized.ActiveWork.ActiveReferenceSlots, Is.EqualTo(reference.ActiveWork.ActiveReferenceSlots));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [Category("P2bRadialPose")]
    public void RadialPoseRevalidatesAfterActiveSteeringCallback(int executionMode)
    {
        var horizontal = (PassiveMovementExecutionMode)executionMode;
        if (executionMode >= (int)PassiveMovementExecutionMode.BurstSequential && !GeodesicBiologyRuntime.PassiveBurstAvailable)
            Assert.Inconclusive("Burst is unavailable. Run with Burst enabled for native boundary coverage.");
        using var reference = new Fixture(1d, 1d, withVents: true);
        using var optimized = new Fixture(1d, 1d, withVents: true);
        reference.SetRadialPoseMode(PassiveRadialPoseExecutionMode.ReferenceManaged);
        optimized.SetRadialPoseMode(PassiveRadialPoseExecutionMode.OptimizedManaged);
        var settings = GeodesicBiologyTemperatureSettings.Default;
        foreach (var f in new[] { reference, optimized })
        {
            f.EnableThermalExecution(true);
            f.SetThermalMode(true);
            f.SetPassiveMode(horizontal);
            Vector3 oldPosition = f.WorldCellPosition(0, 1);
            for (int i = 0; i < 3; i++) f.AddVentAgent(oldPosition);
            f.State.Locomotion[0] = LocomotionType.PassiveDrift;
            f.State.Locomotion[1] = LocomotionType.Amoeboid;
            var oldDirection = oldPosition.normalized;
            f.State.PassiveDriftDirection[0] = oldDirection;
            f.State.PassiveDriftTangent[0] = GeodesicBiologyRuntime.CreateInitialPassiveTangent(oldDirection, 5u);
            f.State.PassiveVisualRadius[0] = oldPosition.magnitude;
            bool observed = false;
            f.SetSteeringOverride((slot, state, observation) =>
            {
                if (observed) return observation;
                observed = true;
                Assert.That(slot, Is.EqualTo(1));
                Assert.That(state.PassiveDriftDirection[0], Is.Not.EqualTo(oldDirection));
                Assert.That(state.Position[0], Is.EqualTo(oldPosition));
                Assert.That(state.CurrentOceanLayerIndex[0], Is.EqualTo(1));
                state.PassiveDriftDirection[0] = Vector3.zero;
                state.PassiveDriftTangent[0] = new Vector3(float.NaN, 0f, 0f);
                state.PassiveVisualRadius[0] = float.PositiveInfinity;
                state.CurrentOceanLayerIndex[0] = 0;
                state.NextPassiveVerticalDriftTime[0] = 10f;
                // This slot missed the due horizontal batch because it was anchored.
                state.Locomotion[2] = LocomotionType.PassiveDrift;
                return observation;
            });
            f.Step(.1f, 0f, 10, settings);
            Assert.That(observed, Is.True);
            Assert.That(f.State.PreferredOceanLayerIndex[0], Is.Zero);
            Assert.That(f.State.PassiveVisualRadius[0], Is.GreaterThan(oldPosition.magnitude));
            Assert.That(f.State.PassiveDriftDirection[2].sqrMagnitude, Is.GreaterThan(.9f));
            Assert.That(f.RadialPoseRepairs, Is.EqualTo(2));
            AssertPassiveBackend(f.PassiveWork, horizontal, expectedBatches: 1);
        }
        AssertLifecycleStateMatches(reference, optimized, horizontal, 1, .1f);
        Assert.That(optimized.State.ActiveMovement[1].sequence, Is.EqualTo(reference.State.ActiveMovement[1].sequence));
        PassiveHorizontalEditModeAssertions.AssertVectorBits(optimized.State.MoveDirection[1], reference.State.MoveDirection[1],
            "Active heading after the callback", allowNaN: false);
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void ActiveEditorHookSeesHorizontalApplyBeforePassiveLayerAndPose(int executionMode)
    {
        if (executionMode >= (int)PassiveMovementExecutionMode.BurstSequential && !GeodesicBiologyRuntime.PassiveBurstAvailable)
            Assert.Inconclusive("Burst is unavailable. Run with Burst enabled for native boundary coverage.");
        using var f = new Fixture(1d, 1d, withVents: true);
        f.EnableThermalExecution(true);
        f.SetThermalMode(true);
        f.SetPassiveMode((PassiveMovementExecutionMode)executionMode);
        f.SetRadialPoseMode(PassiveRadialPoseExecutionMode.ReferenceManaged);
        f.AddVentAgent(f.WorldCellPosition(0, 1));
        f.AddVentAgent(f.WorldCellPosition(0, 1));
        f.AddVentAgent(f.WorldCellPosition(0, 1));
        f.State.Locomotion[0] = LocomotionType.PassiveDrift;
        f.State.Locomotion[1] = LocomotionType.Amoeboid;
        Vector3 before = f.State.Position[0];
        var direction = before.normalized;
        f.State.PassiveDriftDirection[0] = direction;
        f.State.PassiveDriftTangent[0] = GeodesicBiologyRuntime.CreateInitialPassiveTangent(direction, 5u);
        f.State.PassiveVisualRadius[0] = before.magnitude;
        bool observed = false;
        f.SetSteeringOverride((slot, state, observation) =>
        {
            if (!observed)
            {
                Assert.That(slot, Is.EqualTo(1));
                Assert.That(state.PassiveDriftDirection[0], Is.Not.EqualTo(direction));
                Assert.That(state.CurrentOceanLayerIndex[0], Is.EqualTo(1));
                Assert.That(state.Position[0], Is.EqualTo(before));
                state.CurrentOceanLayerIndex[0] = 0;
                state.NextPassiveVerticalDriftTime[0] = 10f;
                observed = true;
            }
            return observation;
        });
        f.Step(.1f, 0f, 10, GeodesicBiologyTemperatureSettings.Default);
        Assert.That(observed, Is.True);
        Assert.That(f.State.PreferredOceanLayerIndex[0], Is.Zero);
        Assert.That(f.State.PassiveVisualRadius[0], Is.GreaterThan(before.magnitude));
        Assert.That(f.State.Position[0], Is.Not.EqualTo(before));
        Assert.That(f.State.Locomotion[2], Is.EqualTo(LocomotionType.Anchored));
        AssertPassiveBackend(f.PassiveWork, (PassiveMovementExecutionMode)executionMode);
    }
#endif

    private static void AssertPassiveBackend(GeodesicBiologyRuntime.PassiveHorizontalWork work,
        PassiveMovementExecutionMode mode, string context = null, long? expectedBatches = null)
    {
        long batches = mode switch
        {
            PassiveMovementExecutionMode.BurstSequential => work.BurstSequentialBatches,
            PassiveMovementExecutionMode.BurstParallel => work.BurstParallelBatches,
            PassiveMovementExecutionMode.StagedManaged => work.StagedBatches,
            _ => work.ReferenceBatches
        };
        if (expectedBatches.HasValue) Assert.That(batches, Is.EqualTo(expectedBatches.Value), context);
        else Assert.That(batches, Is.GreaterThan(0), context);
        Assert.That(work.ReferenceFallbackBatches, Is.Zero, context);
        Assert.That(work.StagedFallbackBatches, Is.Zero, context);
    }

    [TestCase(false)]
    [TestCase(true)]
    [Category("P15Lifecycle")]
    public void ThermalSettingsReplacedByAReentrantCallbackUseOuterDuration(bool optimized)
    {
        using var f = new Fixture(1d, 1d);
        f.EnableThermalExecution(optimized);
        if (optimized) f.EnableParallelThermalExecution();
        f.AddAgent();
        f.AddAgent();
        f.State.Energy[0] = f.State.Energy[1] = 1f;
        f.State.ColdTemperatureExposureSeconds[0] = 1f;
        f.State.HeatTemperatureExposureSeconds[0] = 1f;
        f.SetColorResolver((_, _, _, _) =>
        {
            Assert.That(f.State.ColdTemperatureExposureSeconds[0], Is.EqualTo(1f));
            Assert.That(f.State.HeatTemperatureExposureSeconds[0], Is.EqualTo(1f));
            f.SetColorResolver(null);
            f.Step(.75f, 0f, 10, GeodesicBiologyTemperatureSettings.Default, empty: true);
            return Color.white;
        });
        f.Lifecycle(0f, .5f, .25f);
        Assert.That(f.ParallelLifecycleCapacity, Is.Zero);
        Assert.That(f.State.ColdTemperatureExposureSeconds[0], Is.EqualTo(.75f));
        Assert.That(f.State.HeatTemperatureExposureSeconds[0], Is.EqualTo(.75f));
    }

    private static void AssertLifecycleStateMatches(Fixture reference, Fixture optimized,
        PassiveMovementExecutionMode? passiveMode, int step, float dt)
    {
        var passiveWork = optimized.PassiveWork;
        string context = $"requested {passiveMode ?? PassiveMovementExecutionMode.ReferenceManaged}, step {step}, dt {dt:R}, "
            + PassiveHorizontalEditModeAssertions.DescribeBackends(passiveWork);
        if (passiveMode.HasValue)
        {
            var referenceWork = reference.PassiveWork;
            long expectedBatches = referenceWork.ReferenceBatches + referenceWork.StagedBatches
                + referenceWork.BurstSequentialBatches + referenceWork.BurstParallelBatches;
            AssertPassiveBackend(passiveWork, passiveMode.Value, context, expectedBatches);
        }
        Assert.That(optimized.Deaths, Is.EqualTo(reference.Deaths));
        Assert.That(optimized.State.Count, Is.EqualTo(reference.State.Count));
        var expected = reference.State;
        var actual = optimized.State;
        for (int i = 0; i < expected.Count; i++)
        {
            string slot = $"{context}, packed slot {i}, organism actual/expected {optimized.AgentId(i)}/{reference.AgentId(i)}, "
                + $"cell {actual.GeodesicCellIndex[i]}/{expected.GeodesicCellIndex[i]}, "
                + $"layer {actual.CurrentOceanLayerIndex[i]}/{expected.CurrentOceanLayerIndex[i]}";
            if (passiveMode.HasValue)
            {
                PassiveHorizontalEditModeAssertions.AssertFloatBits(actual.PassiveWanderRate[i], expected.PassiveWanderRate[i],
                    $"{slot}, PassiveWanderRate");
                PassiveHorizontalEditModeAssertions.AssertVectorBits(actual.PassiveDriftDirection[i], expected.PassiveDriftDirection[i],
                    $"{slot}, PassiveDriftDirection");
                PassiveHorizontalEditModeAssertions.AssertVectorBits(actual.PassiveDriftTangent[i], expected.PassiveDriftTangent[i],
                    $"{slot}, PassiveDriftTangent");
                PassiveHorizontalEditModeAssertions.AssertFloatBits(actual.PassiveVisualRadius[i], expected.PassiveVisualRadius[i],
                    $"{slot}, PassiveVisualRadius");
                PassiveHorizontalEditModeAssertions.AssertVectorBits(actual.Position[i], expected.Position[i],
                    $"{slot}, Position", allowNaN: false);
                PassiveHorizontalEditModeAssertions.AssertFloatBits(actual.PassiveTargetWanderRate[i], expected.PassiveTargetWanderRate[i],
                    $"{slot}, PassiveTargetWanderRate");
                PassiveHorizontalEditModeAssertions.AssertFloatBits(actual.NextPassiveVerticalDriftTime[i], expected.NextPassiveVerticalDriftTime[i],
                    $"{slot}, NextPassiveVerticalDriftTime");
                PassiveHorizontalEditModeAssertions.AssertFloatBits(actual.NextPassiveWanderUpdateTime[i], expected.NextPassiveWanderUpdateTime[i],
                    $"{slot}, NextPassiveWanderUpdateTime");
                Assert.That(actual.PassiveMovementSequence[i], Is.EqualTo(expected.PassiveMovementSequence[i]), $"{slot}, vertical RNG cursor");
                Assert.That(actual.PassiveWanderSequence[i], Is.EqualTo(expected.PassiveWanderSequence[i]), $"{slot}, wander RNG cursor");
                Assert.That(actual.PreferredOceanLayerIndex[i], Is.EqualTo(expected.PreferredOceanLayerIndex[i]), $"{slot}, preferred layer");
            }
            else Assert.That(actual.Position[i], Is.EqualTo(expected.Position[i]));
            Assert.That(actual.CurrentOceanLayerIndex[i], Is.EqualTo(expected.CurrentOceanLayerIndex[i]), $"{slot}, CurrentOceanLayerIndex");
            Assert.That(actual.GeodesicCellIndex[i], Is.EqualTo(expected.GeodesicCellIndex[i]), $"{slot}, GeodesicCellIndex");
            Assert.That(actual.Metabolism[i], Is.EqualTo(expected.Metabolism[i]));
            Assert.That(actual.Locomotion[i], Is.EqualTo(expected.Locomotion[i]));
            Assert.That(actual.CanReplicate[i], Is.EqualTo(expected.CanReplicate[i]));
            foreach (var (value, baseline) in new[]
            {
                (actual.Energy[i], expected.Energy[i]), (actual.OrganicCStore[i], expected.OrganicCStore[i]),
                (actual.Age[i], expected.Age[i]), (actual.MovementSeed[i], expected.MovementSeed[i]),
                (actual.ColdTemperatureExposureSeconds[i], expected.ColdTemperatureExposureSeconds[i]),
                (actual.HeatTemperatureExposureSeconds[i], expected.HeatTemperatureExposureSeconds[i]),
                (actual.OptimalTempMin[i], expected.OptimalTempMin[i]), (actual.OptimalTempMax[i], expected.OptimalTempMax[i]),
                (actual.LethalTempMargin[i], expected.LethalTempMargin[i])
            })
                Assert.That(BitConverter.SingleToInt32Bits(value), Is.EqualTo(BitConverter.SingleToInt32Bits(baseline)), $"slot {i}");
        }
        foreach (var resource in new[] { GeodesicOceanResource.CO2, GeodesicOceanResource.H2, GeodesicOceanResource.OrganicC })
            for (int layer = 0; layer <= 1; layer++)
                Assert.That(optimized.Inventory(resource, layer), Is.EqualTo(reference.Inventory(resource, layer)));
        Assert.That(optimized.ThermalWork.Evaluated, Is.EqualTo(reference.ThermalWork.Evaluated));
    }

    [Test]
    public void HudCensusLeavesSelectedOrganismAndLifecycleRandomStreamsUnchanged()
    {
        using var control = new Fixture(.1d, .1d, withVents: true);
        using var trial = new Fixture(.1d, .1d, withVents: true);
        control.AddVentAgent(control.WorldCellPosition(0, 1));
        trial.AddVentAgent(trial.WorldCellPosition(0, 1));
        var selectedBefore = trial.ReadSelectedGrowth();
        var reference = new ReplicatorHudPresenter { ReuseFrameStatistics = false };
        var candidate = new ReplicatorHudPresenter { ReuseFrameStatistics = true };

        Assert.That(trial.PrepareHudCensus(reference, 42), Is.True);
        Assert.That(trial.PrepareHudCensus(reference, 42), Is.True);
        Assert.That(trial.PrepareHudCensus(candidate, 42), Is.True);
        Assert.That(trial.PrepareHudCensus(candidate, 42), Is.False);
        Assert.That(trial.ReadSelectedGrowth(), Is.EqualTo(selectedBefore));
        Assert.That(trial.NextLifecycleRandomValues(), Is.EqualTo(control.NextLifecycleRandomValues()));
    }

    private sealed class Fixture : IDisposable
    {
        private readonly GameObject root;
        private readonly GeodesicOceanResourceField resources;
        private readonly GeodesicBiologyRuntime runtime = new GeodesicBiologyRuntime();
        private readonly GeodesicBiologyDiagnostics diagnostics = new GeodesicBiologyDiagnostics();
        private readonly List<Replicator> agents = new List<Replicator>();
        private readonly GeodesicOceanLayerGrid grid;
        private GeodesicExperiencedTemperatureField experienced;
        private GeodesicOceanTemperatureField ocean;
        private float[] surfaceKelvin, subsurfaceKelvin;
        private double thermalTick;
        public readonly ReplicatorPopulationState State = new ReplicatorPopulationState();
        public readonly List<DeathCause> Deaths = new List<DeathCause>();
        public GeodesicBiologyRuntime.LifecycleThermalWork ThermalWork => runtime.PerformanceWorkTotals.LifecycleThermal;
        public long[] AttributionCounts => runtime.LifecycleAttributionTotals;

        public void SetupAttributionReplay(bool detailed, bool benchmarkWork = true, bool sampledVisit = true)
        {
            runtime.DetailedPerformanceEnabled = detailed;
            runtime.BenchmarkWorkCountersEnabled = benchmarkWork;
            // Ordinal 76 selects slot 1. Ordinal 75 selects slot 56, outside the two-slot color fixture.
            Set(runtime, "biologySteps", sampledVisit ? 75L : 74L);
            runtime.SetMetabolicColorResolver(TestColor);
        }
        public GeodesicBiologyRuntime.PassiveHorizontalWork PassiveWork => runtime.MovementPerformance.PassiveHorizontal;

        public void SetPassiveMode(PassiveMovementExecutionMode mode) =>
            runtime.SetPassiveMovementOptions(new PassiveMovementOptions { Mode = mode });

        public void SetRadialPoseMode(PassiveRadialPoseExecutionMode mode) => runtime.SetPassiveRadialPoseMode(mode);
        public void SetActiveMode(ActiveMovementExecutionMode mode) => runtime.SetActiveMovementMode(mode);
        public GeodesicBiologyRuntime.MovementWork ActiveWork => runtime.MovementPerformance;
        public long ActiveCounter(string name) => (long)Get(runtime, name);
        public void Move(float dt) => Invoke(runtime, "RunGeodesicMovement", dt, agents, State);

        public bool PrepareHudCensus(ReplicatorHudPresenter presenter, int frame) =>
            presenter.PreparePopulationStatistics(agents, frame);

        public GeodesicGrowthSnapshot ReadSelectedGrowth()
        {
            Assert.That(runtime.TryGetGrowthSnapshot(0, agents, State, true, .1f, .1f, 2f, 5, 1f, 1f / 30f,
                out var snapshot), Is.True);
            return snapshot;
        }

        public void SetDefaultVisualGrowth() => runtime.SetVisualGrowthSettings(ReplicatorVisualGrowthSettings.Default);

        public void ObserveRenderDiagnostics(ReplicatorMovementDiagnostics observer, int step, float dt) =>
            observer.ObserveSimulationStep(agents, State, root.transform, grid, step, step * .0625d, dt, dt);

        public ReplicatorRenderSystem.RenderWork Present(ReplicatorVisualPreparationTests.Capture capture, Mesh mesh, Material material,
            ReplicatorMovementDiagnostics observer) =>
            capture.Render(agents, State, mesh, material, root.transform, ReplicatorVisualGrowthSettings.Default, diagnostics: observer);

        public long SwimSteps => runtime.ParallelActiveSteps;
        public void UseMovementJobs(bool enabled)
        {
            runtime.DetailedPerformanceEnabled = false;
            runtime.MovementParallelMinimumCount = enabled ? 1 : int.MaxValue;
            SetPassiveMode(PassiveMovementExecutionMode.BurstParallel);
        }

        public void PrepareActiveMovementCases(bool chemotaxis, bool metabolism)
        {
            runtime.DetailedPerformanceEnabled = true;
            var settings = GeodesicLocomotionSettings.Default;
            settings.verticalSpeedMetersPerSecond = 1000f;
            runtime.SetLocomotionSettings(settings, new ReplicatorSteeringSystem.Settings
            {
                ActiveMovementMetabolismSuitabilityEnabled = metabolism,
                AmoeboidSenseInterval = .2f, FlagellumSenseInterval = .3f,
                MovementSuitabilityImprovementThreshold = .05f, MovementSuitabilityWorseningThreshold = .05f
            }, 4f, .7f, 1.2f, .5f, 1.5f, 0f, 0f, 0f, false, 0f);
            runtime.SetChemotaxisABContext(chemotaxis, false, 0d);
            Set(runtime, "movementHydrogenCo2", .002f);
            Set(runtime, "movementHydrogenH2", .002f);
            Set(runtime, "movementSulfurCO2", .002f);
            Set(runtime, "movementSulfurH2S", .002f);
            Set(runtime, "sulfurActivity", 1f);
            Set(runtime, "fermentationNeed", .002f);
            foreach (var resource in new[] { GeodesicOceanResource.CO2, GeodesicOceanResource.H2, GeodesicOceanResource.H2S, GeodesicOceanResource.OrganicC })
                SeedInventory(resource, 1, 1d);

            var topology = grid.SourceTopology;
            int shallow = topology.Neighbors6[2];
            grid.ActiveLayerCountByCell[shallow] = 1;
            Vector3 center = topology.CellDirections[0];
            for (int i = 0; i < 10; i++)
            {
                AddVentAgent(WorldCellPosition(0, 1));
                State.Locomotion[i] = i == 9 ? LocomotionType.PassiveDrift : i % 2 == 0 ? LocomotionType.Flagellum : LocomotionType.Amoeboid;
                State.Metabolism[i] = i switch
                {
                    1 => MetabolismType.SulfurChemosynthesis,
                    2 => MetabolismType.Fermentation,
                    3 => MetabolismType.Methanotrophy,
                    _ => MetabolismType.Hydrogenotrophy
                };
                int target = i switch { 0 => NeighborCell, 1 => topology.Neighbors6[0], 2 => shallow, _ => 0 };
                Vector3 targetDirection = topology.CellDirections[target];
                Vector3 direction = i < 3 ? Vector3.Slerp(center, targetDirection, .49999f) : center;
                Vector3 tangent = i < 3 ? Vector3.ProjectOnPlane(targetDirection, direction).normalized
                    : GeodesicBiologyRuntime.CreateInitialPassiveTangent(center, 9u);
                int node = grid.GetNodeIndex(0, 1);
                float radius = i == 4 ? grid.LayerOuterRadius[node] : grid.LayerCenterRadius[node];
                State.Position[i] = root.transform.TransformPoint(direction * radius);
                State.PassiveDriftDirection[i] = i == 3 ? Vector3.zero : direction;
                State.PassiveDriftTangent[i] = i == 3 ? new Vector3(float.NaN, 0f, 0f) : tangent;
                State.PassiveVisualRadius[i] = i == 3 ? float.PositiveInfinity : radius;
                State.ActiveMovement[i] = new GeodesicActiveMovementState
                {
                    initialized = true, desiredTangentLocal = tangent, verticalCountdown = i == 4 ? 0f : 20f,
                    verticalDirection = -1, verticalTargetLayer = 1, verticalMoving = i == 5,
                    pendingSeconds = i == 6 ? float.NaN : 0f
                };
            }
            State.CurrentOceanLayerIndex[7] = 99;
            State.Energy[8] = .00001f;
        }
        public long RadialPoseRepairs => runtime.MovementPerformance.PassiveRadialRepairs;
        public (int Reproduction, int TemperatureMutation) NextLifecycleRandomValues() =>
            (((System.Random)Get(runtime, "reproductionRandom")).Next(), ((System.Random)Get(runtime, "temperatureMutationRandom")).Next());

#if UNITY_EDITOR
        public void SetSteeringOverride(Func<int, ReplicatorPopulationState, GeodesicTaxisObservation, GeodesicTaxisObservation> hook) =>
            runtime.DiagnosticSteeringObservationOverride = hook;
#endif
        public int NeighborCell => grid.SourceTopology.Neighbors6[1];
        public int FarCell { get; private set; }

        public Fixture(double co2, double h2, double volume = 1d, bool withVents = false)
        {
            root = new GameObject("isolated hydrogenotrophy transaction fixture");
            root.SetActive(false); // Seed the test authorities directly.
            var planet = root.AddComponent<PlanetGenerator>();
            resources = root.AddComponent<GeodesicOceanResourceField>();
            var topology = GeodesicGridTopology.Build(withVents ? 1 : 0);
            var graph = new GeodesicTransportGraph(topology);
            var mask = new bool[topology.CellCount]; var floor = new float[topology.CellCount];
            for (int i = 0; i < mask.Length; i++) { mask[i] = true; floor[i] = 7.5f; }
            int land = topology.Neighbors6[0];
            if (withVents) { mask[land] = false; floor[land] = 8.1f; }
            grid = new GeodesicOceanLayerGrid(topology, graph, mask, floor, 8f, withVents ? 2 : 1,
                withVents ? new[] { 0f, .5f, 1f } : new[] { 0f, 1f });
            grid.PhysicalLayerVolumeKm3[0] = volume; // Explicit physical-volume unit fixture.
            var concentrations = new double[7 * grid.NodeCapacity];
            concentrations[0] = co2; concentrations[(int)GeodesicOceanResource.H2 * grid.NodeCapacity] = h2;
            Set(resources, "sourceGrid", grid); Set(resources, "nodeCapacity", grid.NodeCapacity);
            Set(resources, "concentrationsByResourceThenNode", concentrations);
            Set(resources, "resourceMayHaveSpatialVariation", new bool[7]); Set(resources, "initialized", true);
            Set(runtime, "planet", planet); Set(runtime, "resources", resources); Set(runtime, "grid", grid);
            foreach (string name in new[] { "demand", "availabilityFactor", "delta" }) Set(runtime, name, new double[7 * grid.NodeCapacity]);
            foreach (string name in new[] { "stamps", "lightStamps", "touched" }) Set(runtime, name, new int[grid.NodeCapacity]);
            var temperatures = new float[grid.NodeCapacity]; var temperatureStamps = new int[grid.NodeCapacity];
            for (int i = 0; i < temperatures.Length; i++) { temperatures[i] = 300f; temperatureStamps[i] = 1; }
            Set(runtime, "temperatureByNode", temperatures); Set(runtime, "temperatureStamps", temperatureStamps);
            Set(runtime, "oxygenByNode", new float[grid.NodeCapacity]); Set(runtime, "lightByNode", new float[grid.NodeCapacity]);
            Set(runtime, "reproductionRandom", new System.Random(123456));
            Set(runtime, "temperatureMutationRandom", new System.Random(123456));
            Set(runtime, "temperatureSettings", new GeodesicBiologyTemperatureSettings { ReplicationMinEfficiency = .15f, StressMaintenanceMultiplier = 1f });
            runtime.SetVisualGrowthSettings(new ReplicatorVisualGrowthSettings { daughterSeparationDistance = 0f });
            runtime.SetAccountingDiagnostics(diagnostics);
            if (withVents) InitializeThermalFields(planet, land);
        }

        private void InitializeThermalFields(PlanetGenerator planet, int land)
        {
            var surface = root.AddComponent<GeodesicSurfaceTemperatureField>();
            ocean = root.AddComponent<GeodesicOceanTemperatureField>();
            experienced = root.AddComponent<GeodesicExperiencedTemperatureField>();
            surfaceKelvin = new float[grid.CellCount];
            subsurfaceKelvin = new float[grid.NodeCapacity];
            Set(surface, "initialized", true);
            Set(surface, "runtimeCellCount", grid.CellCount);
            Set(surface, "surfaceTemperatureKelvinByCell", surfaceKelvin);
            Set(ocean, "surfaceField", surface);
            Set(ocean, "sourceGrid", grid);
            Set(ocean, "initialized", true);
            Set(ocean, "subsurfaceTemperatureKelvinByNode", subsurfaceKelvin);
            Set(runtime, "oceanTemperature", ocean);
            Set(runtime, "experiencedTemperature", experienced);
            Set(experienced, "generator", planet);
            Set(experienced, "resources", resources);
            Set(experienced, "ocean", ocean);
            var directions = grid.SourceTopology.CellDirections;
            Set(experienced, "outlets", new[]
            {
                new GeodesicVentOutlet(GeodesicVentHabitat.Submarine, 0, 1, 0, directions[0] * 7.5f, directions[0], .81f, .08f),
                new GeodesicVentOutlet(GeodesicVentHabitat.Terrestrial, land, -1, 1, directions[land] * 8.1f, directions[land], 1f, .08f),
                new GeodesicVentOutlet(GeodesicVentHabitat.Submarine, NeighborCell, 1, 2,
                    directions[NeighborCell] * 7.5f, directions[NeighborCell], .64f, .08f)
            });
            Invoke(experienced, "BuildLookup");
            for (int cell = 0; cell < grid.CellCount; cell++)
                if (grid.IsNodeActive(cell, 0) && Vector3.Dot(directions[0], directions[cell]) < Vector3.Dot(directions[0], directions[FarCell]))
                    FarCell = cell;
            PublishTemperature(300f, 290f);
            Set(runtime, "temperatureSettings", new GeodesicBiologyTemperatureSettings { ReplicationMinEfficiency = 1f });
            runtime.SetVisualGrowthSettings(new ReplicatorVisualGrowthSettings { daughterSeparationDistance = .02f });
        }

        public void SetThermalMode(bool optimized) => runtime.SetLifecycleThermalSamplingMode(
            optimized ? LifecycleThermalSamplingMode.Optimized : LifecycleThermalSamplingMode.Reference);

        public void EnableThermalExecution(bool optimized)
        {
            runtime.SetLifecycleThermalExecutionMode(optimized
                ? LifecycleThermalExecutionMode.OptimizedManaged : LifecycleThermalExecutionMode.ReferenceManaged);
            runtime.DetailedPerformanceEnabled = true;
        }

        public void UseManagerPalette(bool parallel)
        {
            var palette = new GeodesicBiologyRuntime.LifecycleColorSettings(true, .2f,
                ReplicatorManager.MethanogenRenderColor, ReplicatorManager.MethanotrophRenderColor);
            Color Resolve(float age, float life, float energy, MetabolismType type) =>
                ReplicatorManager.CalculateAgentColor(age, life, energy, type, palette);
            SetColorResolver(Resolve);
            if (!parallel) return;
            runtime.LifecycleParallelMinimumCount = 1;
            runtime.SetLifecyclePublicationCallbacks(Resolve, null, palette);
        }

        public void EnableParallelThermalExecution()
        {
            runtime.DetailedPerformanceEnabled = false;
            runtime.LifecycleParallelMinimumCount = 1;
            runtime.SetLifecyclePublicationCallbacks(TestColor, RecordLifecycleDeath);
        }

        private static Color TestColor(float age, float remaining, float energy, MetabolismType metabolism) => Color.white;

        private void RecordLifecycleDeath(MetabolismType metabolism, DeathCause cause) => Deaths.Add(cause);

        public void EnableParallelRequestDemand() => runtime.ReactionDemandParallelMinimumCount = 1;

        public void AssertRequestSampling(int index, bool native)
        {
            var results = Get(runtime, "reactionDemandResults");
            object result = results.GetType().GetProperty("Item").GetValue(results, new object[] { index });
            Assert.That(Get(result, "Prepared"), Is.True);
            Assert.That(Get(result, "SampledInBurst"), Is.EqualTo(native));
            if (native && root.transform.localToWorldMatrix.isIdentity)
                Assert.That(NativeBufferLength("lifecycleInputs"), Is.Zero, "No slot staging for identity planets");
        }

        public float RequestTemperature(int index)
        {
            object request = ((Array)Get(runtime, "requests")).GetValue(index);
            return (float)request.GetType().GetField("Temperature").GetValue(request);
        }

        public void SetStressMaintenanceMultiplier(float multiplier)
        {
            var settings = (GeodesicBiologyTemperatureSettings)Get(runtime, "temperatureSettings");
            settings.StressMaintenanceMultiplier = multiplier;
            Set(runtime, "temperatureSettings", settings);
        }

        public void SetColorResolver(Func<float, float, float, MetabolismType, Color> resolver) =>
            runtime.SetMetabolicColorResolver(resolver);

        public void TransformPlanet()
        {
            root.transform.SetPositionAndRotation(new Vector3(3f, -7f, 11f), Quaternion.Euler(17f, 39f, -13f));
            root.transform.localScale = new Vector3(.75f, 1.5f, 1.2f);
        }

        public Vector3 VentPosition(float offset, float radius = 7.6f)
        {
            Vector3 normal = grid.SourceTopology.CellDirections[0];
            Vector3 tangent = Vector3.Cross(normal, Vector3.forward).normalized;
            return root.transform.TransformPoint(normal * radius + tangent * offset);
        }

        public Vector3 WorldCellPosition(int cell, int layer) => root.transform.TransformPoint(
            grid.SourceTopology.CellDirections[cell] * grid.LayerCenterRadius[grid.GetNodeIndex(cell, layer)]);

        public float ReferenceTemperature(int cell, int layer, Vector3 position, float background) =>
            experienced.HasLocalInfluenceCandidates(cell, layer)
                ? experienced.SampleKnownOceanTemperature(cell, layer, position, background, false, out _, out _) : background;

        public float AssertThermalParity(int cell, int layer, Vector3 position)
        {
            float background = ocean.GetLayerTemperatureKelvin(cell, layer);
            var lookup = experienced.GetLifecycleOceanVentLookup(grid);
            Assert.That(lookup, Is.Not.Null);
            float optimized = lookup.TryGetCandidateRange(cell, out int start, out int end)
                ? lookup.SampleTemperature(start, end, position, background, false, out _) : background;
            float reference = ReferenceTemperature(cell, layer, position, background);
            Assert.That(BitConverter.SingleToInt32Bits(optimized), Is.EqualTo(BitConverter.SingleToInt32Bits(reference)));
            return reference;
        }

        public void PublishTemperature(float surface, float subsurface)
        {
            Array.Fill(surfaceKelvin, surface);
            Array.Fill(subsurfaceKelvin, subsurface);
            Set(ocean, "liveCompletedOceanTemperatureTick", ++thermalTick);
            Invoke(runtime, "RefreshTemperatureCache");
        }

        public void PublishVentSource(float celsius)
        {
            Set(ocean, "submarineVentSourceTemperatureC", celsius);
            Invoke(runtime, "BeginBiologicalThermalStep");
        }

        public void RemoveFirst() => GeodesicBiologyRuntime.RemoveAgentAtSwapBack(0, agents, State);

        public void RebuildWithoutOutlets()
        {
            Set(experienced, "outlets", Array.Empty<GeodesicVentOutlet>());
            Invoke(experienced, "BuildLookup");
        }

        public void AssertBurstTemperatures(params float[] expected)
        {
            if (!GeodesicBiologyRuntime.LifecycleThermalBurstAvailable) Assert.Ignore("Burst required.");
            for (int i = 0; i < expected.Length; ++i)
            {
                // Efficiency must be exactly one. A one-ULP error crosses the gate in either direction.
                State.OptimalTempMin[i] = State.OptimalTempMax[i] = expected[i];
                State.LethalTempMargin[i] = .001f;
                State.CanReplicate[i] = false;
            }
            Lifecycle(0f, .5f, dt: .1f, trialSeconds: 0f);
            Assert.That(runtime.LastLifecycleSampledInBurst, Is.True);
            Assert.That(State.Count, Is.EqualTo(expected.Length));
            for (int i = 0; i < expected.Length; ++i)
                Assert.That(State.CanReplicate[i], Is.True, $"slot {i} expected {expected[i]:R} K");
        }

        public void ClearThermalVents() => experienced.Clear();

        public void AddVentAgent(Vector3 position, float carbon = 0f)
        {
            AddAgent(carbon);
            int index = State.Count - 1;
            State.CurrentOceanLayerIndex[index] = State.PreferredOceanLayerIndex[index] = 1;
            State.Position[index] = position;
            State.Energy[index] = 2f;
        }

        public long AgentId(int index) => agents[index].DiagnosticId;
        public Replicator AgentAt(int index) => agents[index];

        public float ReadLifecycleTemperature(int index)
        {
            var prepared = runtime.ThermalSamplingMode == LifecycleThermalSamplingMode.Optimized
                ? experienced.GetLifecycleOceanVentLookup(grid) : null;
            return (float)Invoke(runtime, "GetBiologicalTemperature", index, State, prepared, true);
        }

        public void AddAgent(float carbon = 0f)
        {
            var agent = new Replicator(grid.SourceTopology.CellDirections[0] * 7.9f, Quaternion.identity, 100f,
                Color.white, default, .5f, MetabolismType.Hydrogenotrophy, LocomotionType.Anchored);
            GeodesicBiologyRuntime.InitializeFounderBiologicalState(agent, 0, 0, new Vector2(290f, 310f), 20f, 0f, 0f, .002f);
            agent.organicCStore = carbon;
            agents.Add(agent); State.AddAgentFromReplicatorData(agent);
        }

        public double Inventory(GeodesicOceanResource resource, int layer = 0) => resources.GetNodeInventory(0, layer, resource);
        public void SeedInventory(GeodesicOceanResource resource, int layer, double amount) =>
            resources.ApplyDirectExchangeInventory(resource, grid.GetNodeIndex(0, layer), amount);

        public double TotalCarbonAcrossLayers =>
            TotalCarbon + Inventory(GeodesicOceanResource.CO2, 1) + Inventory(GeodesicOceanResource.OrganicC, 1);

        public double TotalCarbon
        {
            get
            {
                double total = Inventory(GeodesicOceanResource.CO2) + Inventory(GeodesicOceanResource.OrganicC);
                for (int i = 0; i < State.Count; i++) total += State.OrganicCStore[i];
                return total;
            }
        }

        public void React(bool observe = true) =>
            GeodesicReactionTestPipeline.React(runtime, State, 10f, observe);

        public void SetLifecycleSettings(GeodesicBiologyTemperatureSettings settings) =>
            Set(runtime, "temperatureSettings", settings);

        private int NativeBufferLength(string name)
        {
            object buffer = Get(runtime, name);
            return (int)buffer.GetType().GetProperty("Length").GetValue(buffer);
        }

        public int ParallelLifecycleCapacity => NativeBufferLength("lifecycleEvents");
        public double LifecycleMaintenancePaid => (double)Get(runtime, "maintenancePaid");

        public void Lifecycle(float rate, float split, float dt = 1f, float maintenance = 0f,
            int cap = 10, float? trialSeconds = null, bool recordDeaths = false) =>
            Invoke(runtime, "RunLifecycle", dt, agents, State, maintenance, rate, true, .2f, .5f, 2f, split, cap,
                recordDeaths ? (Action<MetabolismType, DeathCause>)RecordLifecycleDeath : null,
                false, false, trialSeconds);

        public void Step(float dt, float rate, int cap, GeodesicBiologyTemperatureSettings settings, bool empty = false)
        {
            using var emptyState = empty ? new ReplicatorPopulationState() : null;
            runtime.Step(dt, empty ? new List<Replicator>() : agents, emptyState ?? State,
                maintenance: .01f, hydrogenCo2: .002f, hydrogenH2: .002f, hydrogenEnergy: .5f, hydrogenStoreFraction: 1f,
                hydrogenO2InhibitionEnabled: false, o2ComfortMax: 0f, o2StressMax: 0f, hydrogenMinimumO2Efficiency: 0f,
                sulfurCo2: 0f, sulfurH2s: 0f, sulfurEnergy: 0f, methaneCo2: 0f, methaneH2: 0f, methaneEnergy: 0f,
                methanotrophyCh4: 0f, methanotrophyO2: 0f, methanotrophyEnergy: 0f, photoCo2: 0f, photoEnergy: 0f,
                maxStore: 10f, reproductionRate: rate, carbonDivision: true, divisionCost: .2f, replicationCost: .5f,
                divisionMultiple: 2f, childSplit: .5f, maxPopulation: cap,
                registerDeathCause: (_, cause) => Deaths.Add(cause), configuredTemperatureSettings: settings);
        }

        public void AssertCleanAccounting()
        {
            var reactions = (GeodesicBiologyDiagnostics.ReactionAccounting[])Get(diagnostics, "reactions");
            var r = reactions[(int)MetabolismType.Hydrogenotrophy];
            Assert.That(r.modelViolations, Is.Zero);
            Assert.That(r.measuredViolations, Is.Zero);
            Assert.That(r.inputTransferViolations, Is.Zero);
            Assert.That(r.zeroMeasuredInputWithEnergy, Is.Zero);
            Assert.That(r.capLoss, Is.Zero);
            Assert.That(Math.Abs(r.measuredCarbonResidual), Is.LessThan(1e-7));
            Assert.That((long)Get(diagnostics, "transferViolations"), Is.Zero);
        }

        public void Dispose()
        {
            runtime.Clear();
            State.Dispose();
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static void Set(object target, string name, object value) => target.GetType().GetField(name, Private).SetValue(target, value);
    private static object Get(object target, string name) => target.GetType().GetField(name, Private).GetValue(target);
    private static object Invoke(object target, string name, params object[] values) => target.GetType().GetMethod(name, Private).Invoke(target, values);
}
