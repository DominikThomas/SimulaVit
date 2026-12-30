using NUnit.Framework;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Math = System.Math;

public sealed class GeodesicBiologyRuntimeTests
{
    [Test]
    public void NativeFieldsFollowSlotsThroughGrowthSwapBackResetAndDisposal()
    {
        using var state = new ReplicatorPopulationState();
        var agent = new Replicator(Vector3.up, Quaternion.identity, 100f, Color.white,
            default, .5f, MetabolismType.Hydrogenotrophy);
        for (int i = 0; i < 9; i++)
        {
            agent.energy = i + .5f;
            agent.coldTemperatureExposureSeconds = i + 1f;
            agent.heatTemperatureExposureSeconds = i + 2f;
            agent.canReplicate = i % 2 == 0;
            state.AddAgentFromReplicatorData(agent);
        }

        var readOnlyEnergy = state.ReadOnlyEnergy;
        for (int i = 0; i < state.Count; i++)
        {
            Assert.That(readOnlyEnergy[i], Is.EqualTo(i + .5f));
            Assert.That(state.ColdTemperatureExposureSeconds[i], Is.EqualTo(i + 1f));
            Assert.That(state.HeatTemperatureExposureSeconds[i], Is.EqualTo(i + 2f));
            Assert.That(state.CanReplicate[i], Is.EqualTo(i % 2 == 0));
        }
        state.Energy[8] = 17f;
        Assert.That(readOnlyEnergy[8], Is.EqualTo(17f));
        state.RemoveAgentAtSwapBack(2);
        Assert.That(state.Count, Is.EqualTo(8));
        Assert.That(state.Energy[2], Is.EqualTo(17f));
        Assert.That(state.Energy[8], Is.Zero);
        Assert.That(state.ColdTemperatureExposureSeconds[2], Is.EqualTo(9f));
        Assert.That(state.HeatTemperatureExposureSeconds[2], Is.EqualTo(10f));
        Assert.That(state.CanReplicate[2], Is.True);
        Assert.That(state.ColdTemperatureExposureSeconds[8], Is.Zero);
        Assert.That(state.HeatTemperatureExposureSeconds[8], Is.Zero);

        state.Reset();
        Assert.That(state.Count, Is.Zero);
        agent.energy = .25f;
        agent.coldTemperatureExposureSeconds = .5f;
        agent.heatTemperatureExposureSeconds = .75f;
        agent.canReplicate = false;
        state.AddAgentFromReplicatorData(agent);
        Assert.That(state.ReadOnlyEnergy[0], Is.EqualTo(.25f));
        Assert.That(state.ColdTemperatureExposureSeconds[0], Is.EqualTo(.5f));
        Assert.That(state.HeatTemperatureExposureSeconds[0], Is.EqualTo(.75f));
        Assert.That(state.CanReplicate[0], Is.False);
        state.Dispose();
        Assert.That(state.Count, Is.Zero);
        Assert.Throws<System.ObjectDisposedException>(() => state.AddAgentFromReplicatorData(agent));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void FounderWithDirectionButMissingTangentMovesOnFirstKinematicTick(bool delayed)
    {
        Vector3 direction = new Vector3(0.31f, 0.87f, -0.38f).normalized;
        var agent = new Replicator(direction * 7.78f, Quaternion.identity, 100f, Color.white,
            default, 0.37f, MetabolismType.Hydrogenotrophy, LocomotionType.PassiveDrift);
        using var state = new ReplicatorPopulationState();
        state.AddAgentFromReplicatorData(agent);
        state.GeodesicCellIndex[0] = 12;
        state.CurrentOceanLayerIndex[0] = 4;
        state.PassiveDriftDirection[0] = direction;
        state.PassiveVisualRadius[0] = 7.78f;
        if (delayed) GeodesicBiologyRuntime.InitializePassiveSchedulesAtSpawn(state, 0, 300f);
        float nextVertical = state.NextPassiveVerticalDriftTime[0];
        float nextWander = state.NextPassiveWanderUpdateTime[0];

        EnsureKinematicsForTest(state, Matrix4x4.identity);
        Vector3 tangent = state.PassiveDriftTangent[0];
        Assert.That(tangent.magnitude, Is.EqualTo(1f).Within(1e-5f));
        Assert.That(Mathf.Abs(Vector3.Dot(direction, tangent)), Is.LessThan(1e-5f));
        Vector3 moved = direction;
        GeodesicBiologyRuntime.AdvancePassiveKinematics(ref moved, ref tangent, 0f,
            GeodesicBiologyRuntime.PassiveKinematicsIntervalSeconds);
        Assert.That((moved - direction).magnitude, Is.GreaterThan(1e-5f));
        Assert.That(state.Position[0], Is.EqualTo(agent.position));
        Assert.That(state.PassiveVisualRadius[0], Is.EqualTo(7.78f));
        Assert.That(state.GeodesicCellIndex[0], Is.EqualTo(12));
        Assert.That(state.CurrentOceanLayerIndex[0], Is.EqualTo(4));
        Assert.That(state.NextPassiveVerticalDriftTime[0], Is.EqualTo(nextVertical));
        Assert.That(state.NextPassiveWanderUpdateTime[0], Is.EqualTo(nextWander));
    }

    [Test]
    public void KinematicInitializationPreservesValidStateAndRepairsMissingRadius()
    {
        var agent = new Replicator(Vector3.up * 7.78f, Quaternion.identity, 100f, Color.white,
            default, 0.37f, MetabolismType.Hydrogenotrophy);
        using var state = new ReplicatorPopulationState();
        state.AddAgentFromReplicatorData(agent);
        state.PassiveDriftDirection[0] = Vector3.up;
        state.PassiveDriftTangent[0] = Vector3.right;
        EnsureKinematicsForTest(state, Matrix4x4.identity);
        Assert.That(state.PassiveVisualRadius[0], Is.EqualTo(7.78f).Within(1e-5f));
        EnsureKinematicsForTest(state, Matrix4x4.identity);
        Assert.That(state.PassiveDriftDirection[0], Is.EqualTo(Vector3.up));
        Assert.That(state.PassiveDriftTangent[0], Is.EqualTo(Vector3.right));
    }

    [Test]
    public void ChildKinematicInitializationUsesPlanetLocalPosition()
    {
        Matrix4x4 transform = Matrix4x4.TRS(new Vector3(12f, -4f, 3f),
            Quaternion.Euler(20f, 40f, 10f), Vector3.one);
        Vector3 local = new Vector3(1f, 2f, 3f).normalized * 7.78f;
        var agent = new Replicator(transform.MultiplyPoint3x4(local), Quaternion.identity,
            100f, Color.white, default, 0.9f, MetabolismType.Hydrogenotrophy);
        using var state = new ReplicatorPopulationState();
        state.AddAgentFromReplicatorData(agent);
        EnsureKinematicsForTest(state, transform.inverse);
        Assert.That((state.PassiveDriftDirection[0] - local.normalized).magnitude, Is.LessThan(1e-5f));
        Assert.That(state.PassiveVisualRadius[0], Is.EqualTo(7.78f).Within(1e-5f));
        Assert.That(state.PassiveDriftTangent[0].magnitude, Is.EqualTo(1f).Within(1e-5f));
        Assert.That(Mathf.Abs(Vector3.Dot(state.PassiveDriftDirection[0], state.PassiveDriftTangent[0])), Is.LessThan(1e-5f));
    }

    private static void EnsureKinematicsForTest(ReplicatorPopulationState state, Matrix4x4 worldToLocal)
    {
        var method = typeof(GeodesicBiologyRuntime).GetMethod("EnsurePassiveKinematicState",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.That(method, Is.Not.Null);
        method.Invoke(new GeodesicBiologyRuntime(), new object[] { 0, state, worldToLocal });
    }

    [Test]
    public void ZeroDelayKeepsImmediateFounderSchedule()
    {
        var schedule = new GeodesicFounderSpawnSchedule();
        schedule.Configure(0d, 0f, 50);
        Assert.That(schedule.IsPending, Is.False);
    }

    [Test]
    public void DelayedFounderScheduleWaitsForSimulatedTimeAndSpawnsExactlyOnce()
    {
        var schedule = new GeodesicFounderSpawnSchedule();
        schedule.Configure(0d, 300f, 50);
        Assert.That(schedule.IsPending, Is.True);
        Assert.That(schedule.TryConsume(299.999d, out _), Is.False);
        Assert.That(schedule.TryConsume(300d, out int requested), Is.True);
        Assert.That(requested, Is.EqualTo(50));
        Assert.That(schedule.TryConsume(301d, out _), Is.False);
    }

    [Test]
    public void PausedClockDoesNotAdvanceDelayAndClearCancelsOldWorld()
    {
        var schedule = new GeodesicFounderSpawnSchedule();
        schedule.Configure(10d, 300f, 50);
        Assert.That(schedule.TryConsume(10d, out _), Is.False);
        schedule.Clear();
        Assert.That(schedule.TryConsume(1000d, out _), Is.False);
        schedule.Configure(25d, 100f, 12);
        Assert.That(schedule.SpawnAtSimulationTime, Is.EqualTo(125d));
    }

    [Test]
    public void DelayedFounderStartsAtZeroAgeAndSchedulesMovementFromSpawnTime()
    {
        var agent = new Replicator(Vector3.up, Quaternion.identity, 10f, Color.white, default, 0.25f,
            MetabolismType.Hydrogenotrophy, LocomotionType.PassiveDrift);
        GeodesicBiologyRuntime.InitializeFounderBiologicalState(agent, 2, 1,
            new Vector2(293.15f, 343.15f), 20f, 0.3f, 0f, 0.2f);
        using var state = new ReplicatorPopulationState();
        state.AddAgentFromReplicatorData(agent);
        GeodesicBiologyRuntime.InitializePassiveSchedulesAtSpawn(state, 0, 300f);
        Assert.That(state.Age[0], Is.Zero);
        Assert.That(state.NextPassiveWanderUpdateTime[0], Is.GreaterThan(300f));
        Assert.That(state.NextPassiveVerticalDriftTime[0], Is.GreaterThan(300f));

        using var secondState = new ReplicatorPopulationState();
        secondState.AddAgentFromReplicatorData(agent);
        GeodesicBiologyRuntime.InitializePassiveSchedulesAtSpawn(secondState, 0, 300f);
        Assert.That(secondState.NextPassiveWanderUpdateTime[0], Is.EqualTo(state.NextPassiveWanderUpdateTime[0]));
        Assert.That(secondState.NextPassiveVerticalDriftTime[0], Is.EqualTo(state.NextPassiveVerticalDriftTime[0]));
    }

    [Test]
    public void HydrogenotrophyActivityFractionScalesTheEntireReferenceTick()
    {
        var result = GeodesicBiologyRuntime.CalculateHydrogenotrophyTick(0.5f, 0.01f, 0.02f, 8f,
            0.8f, 1f, 1f, 1f);
        Assert.That(result.AchievedExtent, Is.EqualTo(.8d).Within(1e-6));
        Assert.That(result.Co2Withdrawal, Is.EqualTo(0.008d).Within(1e-6));
        Assert.That(result.H2Withdrawal, Is.EqualTo(0.016d).Within(1e-6));
        Assert.That(result.EnergyGain, Is.EqualTo(6.4f).Within(1e-6f));
        Assert.That(result.OrganicCIncrease, Is.EqualTo(0.008f).Within(1e-6f));
        Assert.That(result.EnergyGain, Is.Not.EqualTo(0.05f).Within(1e-6f));
    }

    [TestCase(0.5f, 1f, 1f, 3.2f, 0.004f, 0.008f, TestName = "HalfSubstrateScalesEverything")]
    [TestCase(1f, 0.5f, 1f, 3.2f, 0.004f, 0.008f, TestName = "HalfTemperatureScalesEverything")]
    [TestCase(0.5f, 0.5f, 1f, 1.6f, 0.002f, 0.004f, TestName = "SubstrateAndTemperatureMultiply")]
    [TestCase(1f, 1f, 0.5f, 3.2f, 0.004f, 0.008f, TestName = "O2InhibitionScalesWithoutO2Consumption")]
    public void HydrogenotrophyModifiersScaleTheWholeReaction(float substrate, float temperature, float oxygen,
        float expectedEnergy, float expectedCo2, float expectedH2)
    {
        var result = GeodesicBiologyRuntime.CalculateHydrogenotrophyTick(0.5f, 0.01f, 0.02f, 8f,
            0.8f, temperature, oxygen, substrate);
        Assert.That(result.EnergyGain, Is.EqualTo(expectedEnergy).Within(1e-6f));
        Assert.That(result.Co2Withdrawal, Is.EqualTo(expectedCo2).Within(1e-6));
        Assert.That(result.H2Withdrawal, Is.EqualTo(expectedH2).Within(1e-6));
        // Hydrogenotrophy has no O2 stoichiometric input; oxygen only changes achieved extent.
        Assert.That(result.OrganicCIncrease, Is.EqualTo(expectedCo2).Within(1e-6f));
    }

    [Test]
    public void PlanetSceneSerializesAuthoritativeHydrogenotrophySettings()
    {
        string scene = File.ReadAllText("Assets/PlanetScene.unity");
        StringAssert.Contains("hydrogenotrophyH2PerTick: 0.02", scene);
        StringAssert.Contains("hydrogenotrophyCO2PerTick: 0.01", scene);
        StringAssert.Contains("hydrogenotrophyEnergyPerTick: 8", scene);
        StringAssert.Contains("hydrogenotrophyStoreFraction: 0.8", scene);
        StringAssert.DoesNotContain("hydrogenotrophyEnergyPerTick: 0.05", scene);
    }

    [TestCase(0, 1f)]
    [TestCase(1, 0.55f)]
    [TestCase(2, 0f)]
    [TestCase(4, 0f)]
    public void PhotosyntheticLightUsesFirstPhaseDepthProfile(int layer, float expected)
    {
        Assert.That(GeodesicBiologyRuntime.ResolvePhotosyntheticLight(1f, layer), Is.EqualTo(expected).Within(1e-6f));
    }

    [Test]
    public void PhotosyntheticLightIsZeroInDarkness()
    {
        Assert.That(GeodesicBiologyRuntime.ResolvePhotosyntheticLight(0f, 0), Is.Zero);
    }

    [Test]
    public void FounderInitializationCopiesFiniteLifecycleAndThermalState()
    {
        var agent = new Replicator(Vector3.up, Quaternion.identity, 45f, Color.cyan, default, 1f, MetabolismType.Methanogenesis);
        GeodesicBiologyRuntime.InitializeFounderBiologicalState(agent, 12, 3, new Vector2(305.15f, 355.15f), 20f, 0.3f, 5f, 0.2f);
        Assert.That(agent.energy, Is.GreaterThan(0f));
        Assert.That(agent.maxLifespan, Is.GreaterThan(0f));
        Assert.That(agent.optimalTempMin, Is.LessThan(agent.optimalTempMax));
        Assert.That(agent.lethalTempMargin, Is.GreaterThan(0f));
    }

    [TestCase(333.15f, 333.15f, 393.15f, 20f, 1f)]
    [TestCase(350f, 333.15f, 393.15f, 20f, 1f)]
    [TestCase(323.15f, 333.15f, 393.15f, 20f, 0.5f)]
    public void TemperaturePerformancePreservesLegacyBandSemantics(float temperature, float min, float max, float margin, float expected)
    {
        Assert.That(GeodesicBiologyRuntime.CalculateTemperaturePerformance(temperature, min, max, margin), Is.EqualTo(expected).Within(1e-6f));
    }

    [Test]
    public void DefaultThermalTraitsCannotMasqueradeAsViable()
    {
        Assert.That(GeodesicBiologyRuntime.CalculateTemperaturePerformance(350f, 0f, 0f, 0f), Is.Zero);
    }

    [TestCase(1.0, 1.0, 0.02, 1.0, 0.001, 0.3, TestName="SulfurChemosynthesisAchievesExtentAndEnergy")]
    public void SulfurReactionAchievesPositiveExtent(double requested, double availableA, double needA, double availableB, double needB, double energyPerExtent)
    {
        double achieved = GeodesicBiologyRuntime.CalculateAchievedExtent(requested, availableA, needA, availableB, needB);
        Assert.That(achieved, Is.GreaterThan(0d));
        Assert.That(achieved * energyPerExtent, Is.GreaterThan(0d));
    }

    [TestCase(0f, 0f, 1d, 0.005d)]
    [TestCase(10f, 0f, 1d, 0.005d)]
    [TestCase(0f, 0f, 0.004d, 0.001d)]
    [TestCase(0f, 0.12f, 1d, 0d)]
    public void MethanogenesisCommitsMeasuredMethaneHydrogenCarbonAndEnergy(float store, float oxygen,
        double initialH2, double expectedMethane)
    {
        using (var f = new GeodesicSulfurRuntimeTests.Fixture())
        {
            f.Write(GeodesicOceanResource.O2, oxygen);
            f.Write(GeodesicOceanResource.H2, initialH2);
            f.AddAgent(store, MetabolismType.Methanogenesis);
            f.State.Energy[0] = 1f;
            double initialCarbon = f.TotalCarbon;

            f.runtime.Step(.5f, f.agents, f.State, 0f,
                .01f, .02f, 8f, .8f, false, .02f, .12f, .25f, .02f, .001f, .3f,
                .01f, .02f, .03f, 0f, 0f, 0f, 0f, 0f,
                f.MaxStore, 0f, true, .2f, .5f, 2f, .5f, 100, null);

            double methane = f.Inventory(GeodesicOceanResource.CH4);
            Assert.That(methane, Is.EqualTo(expectedMethane).Within(1e-8d));
            Assert.That(initialH2 - f.Inventory(GeodesicOceanResource.H2), Is.EqualTo(4d * methane).Within(1e-8d));
            Assert.That(f.TotalCarbon + methane, Is.EqualTo(initialCarbon).Within(1e-8d));
            double expectedStore = store == f.MaxStore ? store : store + methane * .15d / .85d;
            Assert.That(f.State.OrganicCStore[0], Is.EqualTo(expectedStore).Within(1e-8d));
            Assert.That((double)f.State.Energy[0] - 1d, Is.EqualTo(3d * methane).Within(2e-7d));
        }
    }

    [TestCase(0f, 1d, 1d, 2, true, 0.017d)]
    [TestCase(10f, 1d, 1d, 1, true, 0.0085d)]
    [TestCase(0f, 0.004d, 1d, 2, true, 0.0034d)]
    [TestCase(0f, 1d, 0.0037d, 2, true, 0.0017d)]
    [TestCase(0f, 1d, 0d, 1, true, 0d)]
    [TestCase(0f, 0d, 1d, 1, true, 0d)]
    [TestCase(0f, 1e20d, 1d, 1, true, 0d)]
    [TestCase(0f, 1d, 1d, 1, false, 0d)]
    public void MethanotrophyCommitsMeasuredCarbonOxygenAndEnergy(float store, double methane, double oxygen,
        int count, bool enabled, double expectedCO2)
    {
        using (var f = new GeodesicSulfurRuntimeTests.Fixture())
        {
            ConfigureMethanotrophy(f, enabled);
            f.Write(GeodesicOceanResource.CH4, methane);
            f.Write(GeodesicOceanResource.O2, oxygen);
            for (int i = 0; i < count; i++)
            {
                f.AddAgent(store, MetabolismType.Methanotrophy);
                f.State.Energy[i] = 1f;
            }
            double initialCO2 = f.Inventory(GeodesicOceanResource.CO2);

            StepMethanotrophy(f);

            double co2 = f.Inventory(GeodesicOceanResource.CO2) - initialCO2;
            double expectedStoreGain = store == f.MaxStore ? 0d : expectedCO2 * .15d / .85d;
            Assert.That(co2, Is.EqualTo(expectedCO2).Within(1e-8d));
            for (int i = 0; i < count; i++)
            {
                Assert.That((double)f.State.OrganicCStore[i] - store, Is.EqualTo(expectedStoreGain / count).Within(1e-8d));
                Assert.That((double)f.State.Energy[i] - 1d, Is.EqualTo(4d * co2 / count).Within(2e-7d));
            }
            Assert.That(methane - f.Inventory(GeodesicOceanResource.CH4), Is.EqualTo(co2 + expectedStoreGain).Within(1e-8d));
            Assert.That(oxygen - f.Inventory(GeodesicOceanResource.O2), Is.EqualTo(2d * co2 + expectedStoreGain).Within(1e-8d));
        }
    }

    [TestCase(true, MetabolismType.Hydrogenotrophy, 1f, 1d, 1d, true, true, true)]
    [TestCase(false, MetabolismType.Hydrogenotrophy, 1f, 1d, 1d, true, true, false)]
    [TestCase(true, MetabolismType.Fermentation, 1f, 1d, 1d, true, true, false)]
    [TestCase(true, MetabolismType.Hydrogenotrophy, 0f, 1d, 1d, true, true, false)]
    [TestCase(true, MetabolismType.Hydrogenotrophy, 1f, .0005d, 1d, true, true, false)]
    [TestCase(true, MetabolismType.Hydrogenotrophy, 1f, 1d, .005d, true, true, false)]
    [TestCase(true, MetabolismType.Hydrogenotrophy, 1f, 1d, 1d, false, true, false)]
    [TestCase(true, MetabolismType.Hydrogenotrophy, 1f, 1d, 1d, true, false, false)]
    public void MethanotrophyMutationRequiresAnEnabledHydrogenParentEdgeAndViableDaughterHabitat(
        bool enabled, MetabolismType parent, float chance, double methane, double oxygen,
        bool suitableTemperature, bool local, bool mutates)
    {
        using (var f = new GeodesicSulfurRuntimeTests.Fixture())
        {
            var range = suitableTemperature ? new Vector2(345f, 355f) : new Vector2(280f, 300f);
            ConfigureMethanotrophy(f, enabled, chance, range);
            f.Write(GeodesicOceanResource.CH4, methane, cell: local ? 0 : 1);
            f.Write(GeodesicOceanResource.O2, oxygen);
            f.AddAgent(1f, parent);
            f.State.Energy[0] = 5f;

            StepMethanotrophy(f, reproductionRate: 2f);

            Assert.That(f.State.Count, Is.EqualTo(2));
            Assert.That(f.State.Metabolism[0], Is.EqualTo(parent));
            Assert.That(f.State.Metabolism[1], Is.EqualTo(mutates ? MetabolismType.Methanotrophy : parent));
            Assert.That(f.State.BiomassTarget[1], Is.EqualTo(f.State.BiomassTarget[0]));
            Assert.That(f.State.Locomotion[1], Is.EqualTo(f.State.Locomotion[0]));
            if (mutates)
            {
                Assert.That(f.State.OptimalTempMin[1], Is.EqualTo(range.x));
                Assert.That(f.State.OptimalTempMax[1], Is.EqualTo(range.y));
            }
            if (!enabled)
                Assert.That(SimulationStartupEvolutionTests.Get(f.runtime, "methanotrophyMutationRandom"), Is.Null);
        }
    }

    [Test]
    public void MethanotrophDaughterUsesTheLinearRenderPalette()
    {
        using (var f = new GeodesicSulfurRuntimeTests.Fixture())
        {
            ConfigureMethanotrophy(f, true, 1f);
            f.Write(GeodesicOceanResource.CH4, 1d);
            f.Write(GeodesicOceanResource.O2, 1d);
            f.AddAgent(1f, MetabolismType.Hydrogenotrophy);
            f.State.Energy[0] = 5f;

            StepMethanotrophy(f, reproductionRate: 2f);

            Assert.That(f.State.Count, Is.EqualTo(2));
            Assert.That(f.State.Metabolism[1], Is.EqualTo(MetabolismType.Methanotrophy));
            Assert.That(f.agents[1].color, Is.EqualTo(ReplicatorManager.MethanotrophRenderColor));
        }
    }

    [Test]
    public void MethanotrophFounderRequestResumesWhenPopulationCapacityOpens()
    {
        using (var f = new GeodesicSulfurRuntimeTests.Fixture())
        {
            ConfigureMethanotrophy(f, true);
            SimulationStartupEvolutionTests.Set(f.runtime, "founderMinLife", 100f);
            SimulationStartupEvolutionTests.Set(f.runtime, "founderMaxLife", 100f);
            f.Write(GeodesicOceanResource.CH4, 1d);
            f.Write(GeodesicOceanResource.O2, 1d);
            f.runtime.ConfigureMethanotrophFounders(3);

            StepMethanotrophy(f, maxPopulation: 0);
            Assert.That(f.State.Count, Is.Zero);
            StepMethanotrophy(f, maxPopulation: 1);
            Assert.That(f.State.Count, Is.EqualTo(1));
            StepMethanotrophy(f, maxPopulation: 3);
            Assert.That(f.State.Count, Is.EqualTo(1), "Scan at most once per transport tick after a placement.");
            var resources = SimulationStartupEvolutionTests.Get(f.runtime, "resources");
            SimulationStartupEvolutionTests.Set(resources, "completedTransportTicks", 1L);
            StepMethanotrophy(f, maxPopulation: 3);
            Assert.That(f.State.Count, Is.EqualTo(3));
            Assert.That(f.State.Metabolism[2], Is.EqualTo(MetabolismType.Methanotrophy));
            Assert.That(f.State.Locomotion[2], Is.EqualTo(LocomotionType.PassiveDrift));
        }
    }

    private static void ConfigureMethanotrophy(GeodesicSulfurRuntimeTests.Fixture f, bool enabled,
        float chance = 0f, Vector2? range = null)
    {
        var availability = GeodesicBiologyAvailability.Default;
        if (enabled) availability.metabolismMask |= 1 << (int)MetabolismType.Methanotrophy;
        SimulationStartupEvolutionTests.Set(f.runtime, "availability", availability);
        f.runtime.SetMethanotrophyControls(.15f, chance, .001f, .01f, range ?? new Vector2(330f, 390f), 20f);
    }

    private static void StepMethanotrophy(GeodesicSulfurRuntimeTests.Fixture f, float reproductionRate = 0f,
        int maxPopulation = 100) =>
        f.runtime.Step(.5f, f.agents, f.State, 0f,
            .01f, .02f, 8f, .8f, false, .02f, .12f, .25f, .02f, .001f, .3f,
            0f, 0f, 0f, .01f, .02f, .04f, 0f, 0f,
            f.MaxStore, reproductionRate, true, .2f, .5f, 2f, .5f, maxPopulation, null,
            new GeodesicBiologyTemperatureSettings { ReplicationMinEfficiency = .15f, StressMaintenanceMultiplier = 1f });

    [Test]
    public void HydrogenotrophyUsesLegacyReactionBalance()
    {
        const double co2Need = 0.01d;
        const double h2Need = 0.02d;
        const double energyPerExtent = 8d;
        const double storePerExtent = co2Need * 0.8d;
        double achieved = GeodesicBiologyRuntime.CalculateAchievedExtent(1d, co2Need, co2Need, h2Need, h2Need);
        Assert.That(achieved, Is.EqualTo(1d));
        Assert.That(achieved * energyPerExtent, Is.EqualTo(8d));
        Assert.That(achieved * storePerExtent, Is.EqualTo(0.008d).Within(1e-12));
    }

    [Test]
    public void HydrogenotrophyCompetitionIsBoundedAndOrderIndependent()
    {
        const int organismCount = 10;
        const double needPerOrganism = 0.02d;
        const double available = 0.05d;
        double factorForward = GeodesicBiologyRuntime.CalculateAvailabilityFactor(available, organismCount * needPerOrganism);
        double factorReverse = GeodesicBiologyRuntime.CalculateAvailabilityFactor(available, needPerOrganism * organismCount);
        Assert.That(factorForward, Is.EqualTo(factorReverse).Within(1e-12));
        Assert.That(organismCount * needPerOrganism * factorForward, Is.EqualTo(available).Within(1e-12));
    }

    [Test]
    public void HydrogenotrophyTemperatureAndOxygenModifierMatchLegacySemantics()
    {
        Assert.That(GeodesicBiologyRuntime.CalculateTemperaturePerformance(320f, 293.15f, 343.15f, 20f), Is.EqualTo(1f));
        Assert.That(GeodesicBiologyRuntime.CalculateAnaerobeO2Efficiency(0.02f, 0.02f, 0.12f, 0.25f), Is.EqualTo(1f));
        Assert.That(GeodesicBiologyRuntime.CalculateAnaerobeO2Efficiency(0.12f, 0.02f, 0.12f, 0.25f), Is.EqualTo(0.25f));
    }

    [Test]
    public void NormalFounderMetabolismIsOnlyHydrogenotrophy()
    {
        Assert.That(GeodesicBiologyRuntime.NormalFounderMetabolism, Is.EqualTo(MetabolismType.Hydrogenotrophy));
        Assert.That(GeodesicBiologyRuntime.NormalFounderMetabolism, Is.Not.EqualTo(MetabolismType.SulfurChemosynthesis));
        Assert.That(GeodesicBiologyRuntime.NormalFounderMetabolism, Is.Not.EqualTo(MetabolismType.Methanogenesis));
    }

    [Test]
    public void NormalFounderLocomotionIsPassiveDrift()
    {
        Assert.That(GeodesicBiologyRuntime.NormalFounderLocomotion, Is.EqualTo(LocomotionType.PassiveDrift));
        Assert.That(GeodesicBiologyRuntime.NormalFounderLocomotion, Is.Not.EqualTo(LocomotionType.Anchored));
    }

    [TestCase(4, 5, 4)]
    [TestCase(4, 3, 2)]
    [TestCase(1, 5, 1)]
    [TestCase(2, 0, -1)]
    public void HorizontalDriftMapsDepthToAnActiveTargetLayer(int sourceLayer, int activeLayers, int expected)
    {
        Assert.That(GeodesicBiologyRuntime.ResolveHorizontalTargetLayer(sourceLayer, activeLayers), Is.EqualTo(expected));
    }

    [TestCase(2, -1, 5, 1)]
    [TestCase(2, 1, 5, 3)]
    [TestCase(0, -1, 5, 0)]
    [TestCase(4, 1, 5, 4)]
    public void VerticalDriftIsAdjacentAndCannotCrossColumnBounds(int layer, int direction, int activeLayers, int expected)
    {
        int target = GeodesicBiologyRuntime.ResolveAdjacentVerticalLayer(layer, direction, activeLayers);
        Assert.That(target, Is.EqualTo(expected));
        Assert.That(Mathf.Abs(target - layer), Is.LessThanOrEqualTo(1));
    }

    [Test]
    public void PassiveKinematicsMovesContinuouslyWithinCurrentCell()
    {
        Vector3 direction = Vector3.up;
        Vector3 tangent = Vector3.right;
        Vector3 before = direction;
        GeodesicBiologyRuntime.AdvancePassiveKinematics(ref direction, ref tangent, 0.05f, 0.5f);
        Assert.That(Vector3.Angle(before, direction), Is.GreaterThan(0f));
        Assert.That(Vector3.Angle(before, direction), Is.LessThan(1f));
        Assert.That(direction.magnitude, Is.EqualTo(1f).Within(1e-5f));
    }

    [Test]
    public void FixedPassiveTickPreservesDisplacementWithinDocumentedTolerance()
    {
        const int substeps = 20;
        float tick = GeodesicBiologyRuntime.PassiveKinematicsIntervalSeconds;
        float substep = tick / substeps;
        double speed = GeodesicBiologyRuntime.PassiveAngularSpeedRadiansPerSecond;
        const double degreesPerRadian = 180d / Math.PI;
        Vector3 radial = Vector3.up, forward = Vector3.right;
        Vector3 side = Vector3.Cross(radial, forward);

        // Hold curvature constant to isolate kinematics from the separate wander clock and random stream.
        foreach (float wanderRate in new[] { 0f, .35f, -.35f })
        {
            Vector3 fineDirection = radial, coarseDirection = radial;
            Vector3 fineTangent = forward, coarseTangent = forward;
            for (int i = 0; i < substeps; i++)
                GeodesicBiologyRuntime.AdvancePassiveKinematics(ref fineDirection, ref fineTangent, wanderRate, substep);
            GeodesicBiologyRuntime.AdvancePassiveKinematics(ref coarseDirection, ref coarseTangent, wanderRate, tick);

            double expectedTravel = speed * tick * degreesPerRadian;
            foreach (Vector3 direction in new[] { fineDirection, coarseDirection })
            {
                double travel = AngularDistanceDegrees(radial, direction);
                Assert.That(travel, Is.GreaterThan(0d));
                Assert.That(travel, Is.EqualTo(expectedTravel).Within(.0001d));
                Assert.That(direction.magnitude, Is.EqualTo(1f).Within(1e-6f));
                Assert.That(Vector3.Dot(direction, forward), Is.GreaterThan(0f));
            }

            double gap = AngularDistanceDegrees(fineDirection, coarseDirection);
            if (wanderRate == 0f)
            {
                Assert.That(gap, Is.LessThan(.0001d));
                Assert.That(Vector3.Dot(coarseDirection, side), Is.Zero.Within(1e-7f));
                Assert.That(Vector3.Dot(fineDirection, side), Is.Zero.Within(1e-7f));
                continue;
            }

            // The integrator turns before moving. The single step applies the final heading
            // throughout the tick. For the subdivided path, the mean heading is w*(tick+substep)/2.
            double expectedGap = speed * Math.Abs(wanderRate) * tick * (tick - substep) / 2d * degreesPerRadian;
            Assert.That(gap, Is.EqualTo(expectedGap).Within(.000002d));
            Assert.That(Math.Sign(Vector3.Dot(coarseDirection - fineDirection, side)), Is.EqualTo(Math.Sign(wanderRate)));
            Assert.That(Math.Sign(Vector3.Dot(fineDirection, side)), Is.EqualTo(Math.Sign(wanderRate)));
        }
    }

    [Test]
    public void FixedSimulatedTimeSchedulerRetainsRemainderAndCoalescesCatchUp()
    {
        float accumulator = 0f;
        Assert.That(GeodesicBiologyRuntime.ConsumeFixedInterval(ref accumulator, 0.033f, 0.1f), Is.Zero);
        Assert.That(GeodesicBiologyRuntime.ConsumeFixedInterval(ref accumulator, 0.033f, 0.1f), Is.Zero);
        Assert.That(GeodesicBiologyRuntime.ConsumeFixedInterval(ref accumulator, 0.034f, 0.1f), Is.EqualTo(0.1f).Within(1e-6f));
        Assert.That(accumulator, Is.Zero.Within(1e-6f));
        Assert.That(GeodesicBiologyRuntime.ConsumeFixedInterval(ref accumulator, 1.05f, 0.1f), Is.EqualTo(1f).Within(1e-5f));
        Assert.That(accumulator, Is.EqualTo(0.05f).Within(1e-5f));
    }

    private static double AngularDistanceDegrees(Vector3 from, Vector3 to)
    {
        double x = (double)from.y * to.z - (double)from.z * to.y;
        double y = (double)from.z * to.x - (double)from.x * to.z;
        double z = (double)from.x * to.y - (double)from.y * to.x;
        double dot = (double)from.x * to.x + (double)from.y * to.y + (double)from.z * to.z;
        return Math.Atan2(Math.Sqrt(x * x + y * y + z * z), dot) * (180d / Math.PI);
    }

    [Test]
    public void PassiveKinematicsIsDeterministicAndHasNoHabitatInputs()
    {
        Vector3 directionA = Vector3.up, directionB = Vector3.up;
        Vector3 tangentA = Vector3.forward, tangentB = Vector3.forward;
        GeodesicBiologyRuntime.AdvancePassiveKinematics(ref directionA, ref tangentA, 0.05f, 2f);
        GeodesicBiologyRuntime.AdvancePassiveKinematics(ref directionB, ref tangentB, 0.05f, 2f);
        Assert.That(directionA, Is.EqualTo(directionB));
        Assert.That(tangentA, Is.EqualTo(tangentB));
    }

    [Test]
    public void InitialPassiveTangentsAreIndependentAndIsotropicWithinOneHabitat()
    {
        Vector3 direction = new Vector3(0.31f, 0.87f, -0.38f).normalized;
        Vector3 sum = Vector3.zero;
        Vector3 first = GeodesicBiologyRuntime.CreateInitialPassiveTangent(direction, 1u);
        int different = 0;
        for (uint seed = 1; seed <= 256; seed++)
        {
            Vector3 tangent = GeodesicBiologyRuntime.CreateInitialPassiveTangent(direction, seed);
            sum += tangent;
            if (Vector3.Dot(first, tangent) < 0.95f) different++;
            Assert.That(Mathf.Abs(Vector3.Dot(direction, tangent)), Is.LessThan(1e-5f));
        }
        Assert.That(different, Is.GreaterThan(200));
        Assert.That((sum / 256f).magnitude, Is.LessThan(0.15f));
    }

    [Test]
    public void WanderIsShortTermCorrelatedSmoothAndLongTermDecorrelating()
    {
        Vector3 direction = Vector3.up;
        Vector3 tangent = GeodesicBiologyRuntime.CreateInitialPassiveTangent(direction, 741u);
        Vector3 initialTangent = tangent;
        float rate = 0f, target = 0f, next = 0f, time = 0f;
        uint sequence = 0;
        float minimumConsecutiveDot = 1f;
        for (int step = 0; step < 1200; step++)
        {
            time += 0.1f;
            if (!(next > 0f) || time >= next)
                GeodesicBiologyRuntime.RefreshPassiveWanderTarget(ref target, ref next, 741u, ref sequence, time);
            rate = GeodesicBiologyRuntime.EvolvePassiveWanderRate(rate, target, 0.1f);
            Vector3 previousTangent = tangent;
            GeodesicBiologyRuntime.AdvancePassiveKinematics(ref direction, ref tangent, rate, 0.1f);
            minimumConsecutiveDot = Mathf.Min(minimumConsecutiveDot, Vector3.Dot(previousTangent, tangent));
        }
        Assert.That(minimumConsecutiveDot, Is.GreaterThan(0.95f));
        Assert.That(Vector3.Dot(initialTangent, tangent), Is.LessThan(0.85f));
        Assert.That(direction.magnitude, Is.EqualTo(1f).Within(1e-4f));
        Assert.That(tangent.magnitude, Is.EqualTo(1f).Within(1e-4f));
        Assert.That(Mathf.Abs(Vector3.Dot(direction, tangent)), Is.LessThan(1e-4f));
    }

    [Test]
    public void BoundaryAuthorityChangesOnlyToARealCloserNeighbor()
    {
        Vector3[] centres = { Vector3.up, new Vector3(0.2f, 0.98f, 0f).normalized, Vector3.right };
        int[] neighbors = { 1, -1, -1, -1, -1, -1, 0, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1 };
        byte[] counts = { 1, 1, 0 };
        Assert.That(GeodesicBiologyRuntime.FindCloserRealNeighbor(0, centres[0], centres, neighbors, counts), Is.EqualTo(-1));
        Assert.That(GeodesicBiologyRuntime.FindCloserRealNeighbor(0, centres[1], centres, neighbors, counts), Is.EqualTo(1));
        Assert.That(GeodesicBiologyRuntime.FindCloserRealNeighbor(0, centres[2], centres, neighbors, counts), Is.EqualTo(1));
    }

    [Test]
    public void ContinuousVisualDirectionDoesNotSnapToDestinationCellCentre()
    {
        Vector3[] centres = { Vector3.up, new Vector3(0.2f, 0.98f, 0f).normalized };
        int[] neighbors = { 1, -1, -1, -1, -1, -1, 0, -1, -1, -1, -1, -1 };
        byte[] counts = { 1, 1 };
        Vector3 boundaryDirection = (centres[0] + centres[1] * 1.01f).normalized;
        Assert.That(GeodesicBiologyRuntime.FindCloserRealNeighbor(0, boundaryDirection, centres, neighbors, counts), Is.EqualTo(1));
        Assert.That(boundaryDirection, Is.Not.EqualTo(centres[1]));
    }

    [Test]
    public void LandBoundaryIsLocallyRejected()
    {
        Vector3 ocean = Vector3.up;
        Vector3 land = new Vector3(0.2f, 0.98f, 0f).normalized;
        Vector3 direction = land;
        Vector3 tangent = Vector3.right;
        GeodesicBiologyRuntime.ReflectFromLandBoundary(ref direction, ref tangent, ocean, land);
        Assert.That(Vector3.Dot(direction, ocean), Is.GreaterThanOrEqualTo(Vector3.Dot(direction, land)));
        Assert.That(Mathf.Abs(Vector3.Dot(direction, tangent)), Is.LessThan(1e-5f));
    }

    [Test]
    public void VerticalScheduleIsDeterministicAndFinite()
    {
        float first = GeodesicBiologyRuntime.SampleVerticalInterval(42u, 7u);
        Assert.That(first, Is.EqualTo(GeodesicBiologyRuntime.SampleVerticalInterval(42u, 7u)));
        Assert.That(first, Is.GreaterThan(0f));
        Assert.That(float.IsFinite(first), Is.True);
        double sum = 0d;
        for (uint sequence = 0; sequence < 4096; sequence++)
            sum += GeodesicBiologyRuntime.SampleVerticalInterval(42u, sequence);
        double meanInExpectedIntervals = sum / 4096d * GeodesicBiologyRuntime.PassiveVerticalOpportunitiesPerSecond;
        Assert.That(meanInExpectedIntervals, Is.InRange(.85d, 1.15d));
    }

    [Test]
    public void SwapBackPreservesPassiveMovementStreamState()
    {
        var agents = new List<Replicator>
        {
            new Replicator(Vector3.up, Quaternion.identity, 10f, Color.white, default, 0.1f, MetabolismType.Hydrogenotrophy),
            new Replicator(Vector3.down, Quaternion.identity, 10f, Color.white, default, 0.2f, MetabolismType.Hydrogenotrophy)
        };
        using var state = new ReplicatorPopulationState();
        state.AddAgentFromReplicatorData(agents[0]); state.AddAgentFromReplicatorData(agents[1]);
        state.PassiveMovementSequence[1] = 91u;
        state.PassiveDriftDirection[1] = Vector3.forward;
        state.PassiveDriftTangent[1] = Vector3.right;
        state.PassiveWanderRate[1] = 0.04f;
        state.PassiveTargetWanderRate[1] = -0.08f;
        state.NextPassiveWanderUpdateTime[1] = 4.5f;
        state.PassiveWanderSequence[1] = 17u;
        state.NextPassiveVerticalDriftTime[1] = 12.5f;
        state.PassiveVisualRadius[1] = 8f;
        GeodesicBiologyRuntime.RemoveAgentAtSwapBack(0, agents, state);
        Assert.That(state.Count, Is.EqualTo(1));
        Assert.That(state.PassiveMovementSequence[0], Is.EqualTo(91u));
        Assert.That(state.PassiveDriftDirection[0], Is.EqualTo(Vector3.forward));
        Assert.That(state.PassiveDriftTangent[0], Is.EqualTo(Vector3.right));
        Assert.That(state.PassiveWanderRate[0], Is.EqualTo(0.04f));
        Assert.That(state.PassiveTargetWanderRate[0], Is.EqualTo(-0.08f));
        Assert.That(state.NextPassiveWanderUpdateTime[0], Is.EqualTo(4.5f));
        Assert.That(state.PassiveWanderSequence[0], Is.EqualTo(17u));
        Assert.That(state.NextPassiveVerticalDriftTime[0], Is.EqualTo(12.5f));
        Assert.That(state.PassiveVisualRadius[0], Is.EqualTo(8f));
        Assert.That(state.Locomotion[0], Is.EqualTo(LocomotionType.PassiveDrift));
    }

    [Test]
    public void PackedSpawnAndCapacityGrowthPreserveGeodesicAuthority()
    {
        using var state = new ReplicatorPopulationState();
        for (int i = 0; i < 9; i++)
        {
            var agent = new Replicator(Vector3.up * (i + 1), Quaternion.identity, 20f + i, Color.white,
                default, i / 10f, MetabolismType.Hydrogenotrophy, LocomotionType.PassiveDrift);
            agent.geodesicCellIndex = 100 + i;
            agent.currentOceanLayerIndex = i % 3;
            agent.biomassTarget = 0.25f + i;
            state.AddAgentFromReplicatorData(agent);
        }

        Assert.That(state.Count, Is.EqualTo(9));
        Assert.That(state.Position.Length, Is.EqualTo(16));
        for (int i = 0; i < state.Count; i++)
        {
            Assert.That(state.GeodesicCellIndex[i], Is.EqualTo(100 + i));
            Assert.That(state.CurrentOceanLayerIndex[i], Is.EqualTo(i % 3));
            Assert.That(state.MaxLifespan[i], Is.EqualTo(20f + i));
            Assert.That(state.BiomassTarget[i], Is.EqualTo(0.25f + i));
            Assert.That(state.Locomotion[i], Is.EqualTo(LocomotionType.PassiveDrift));
        }
    }

    [Test]
    public void SwapBackCopiesPackedHabitatLifecycleAndMovementFieldsTogether()
    {
        using var state = new ReplicatorPopulationState();
        var agents = new List<Replicator>();
        for (int i = 0; i < 3; i++)
        {
            var agent = new Replicator(Vector3.one * i, Quaternion.identity, 30f + i, Color.white,
                default, 0.1f + i, MetabolismType.Hydrogenotrophy, LocomotionType.PassiveDrift);
            agent.geodesicCellIndex = 7 + i;
            agent.currentOceanLayerIndex = i;
            agent.biomassTarget = 2f + i;
            agents.Add(agent);
            state.AddAgentFromReplicatorData(agent);
        }
        state.Energy[2] = 91f;
        state.PassiveWanderSequence[2] = 123u;
        state.NextPassiveVerticalDriftTime[2] = 45f;

        GeodesicBiologyRuntime.RemoveAgentAtSwapBack(1, agents, state);

        Assert.That(state.Count, Is.EqualTo(2));
        Assert.That(state.GeodesicCellIndex[1], Is.EqualTo(9));
        Assert.That(state.CurrentOceanLayerIndex[1], Is.EqualTo(2));
        Assert.That(state.MaxLifespan[1], Is.EqualTo(32f));
        Assert.That(state.BiomassTarget[1], Is.EqualTo(4f));
        Assert.That(state.Energy[1], Is.EqualTo(91f));
        Assert.That(state.PassiveWanderSequence[1], Is.EqualTo(123u));
        Assert.That(state.NextPassiveVerticalDriftTime[1], Is.EqualTo(45f));
        Assert.That(agents[1].geodesicCellIndex, Is.EqualTo(9));
    }

    [Test]
    public void ResetRetainsCapacityAndVisualBridgeCannotChangeHabitatAuthority()
    {
        using var state = new ReplicatorPopulationState();
        var source = new Replicator(Vector3.up, Quaternion.identity, 10f, Color.white, default, 0.1f,
            MetabolismType.Hydrogenotrophy, LocomotionType.PassiveDrift);
        source.geodesicCellIndex = 42;
        source.currentOceanLayerIndex = 2;
        state.AddAgentFromReplicatorData(source);
        int capacity = state.Position.Length;
        var visual = new Replicator(Vector3.down, Quaternion.identity, 1f, Color.black, default, 0f,
            MetabolismType.Predation, LocomotionType.Flagellum);
        visual.geodesicCellIndex = 999;

        state.CopyToRenderState(0, visual);

        Assert.That(visual.position, Is.EqualTo(state.Position[0]));
        Assert.That(state.GeodesicCellIndex[0], Is.EqualTo(42));
        Assert.That(state.CurrentOceanLayerIndex[0], Is.EqualTo(2));
        Assert.That(visual.geodesicCellIndex, Is.EqualTo(999));
        state.Reset();
        Assert.That(state.Count, Is.Zero);
        Assert.That(state.Position.Length, Is.EqualTo(capacity));
    }

    [Test]
    public void NewChildPopulationEntryInitializesIndependentWanderState()
    {
        using var state = new ReplicatorPopulationState();
        var parent = new Replicator(Vector3.up, Quaternion.identity, 10f, Color.white, default, 0.1f,
            MetabolismType.Hydrogenotrophy, LocomotionType.PassiveDrift);
        var child = new Replicator(Vector3.up, Quaternion.identity, 10f, Color.white, default, 0.9f,
            MetabolismType.Hydrogenotrophy, LocomotionType.PassiveDrift);
        state.AddAgentFromReplicatorData(parent);
        state.PassiveWanderRate[0] = 0.1f;
        state.PassiveWanderSequence[0] = 12u;
        state.AddAgentFromReplicatorData(child);
        Assert.That(state.MovementSeed[1], Is.Not.EqualTo(state.MovementSeed[0]));
        Assert.That(state.PassiveWanderRate[1], Is.Zero);
        Assert.That(state.PassiveWanderSequence[1], Is.Zero);
        Assert.That(state.NextPassiveWanderUpdateTime[1], Is.Zero);
    }

    [Test]
    public void VisualFounderScatterIsDeterministicAndPreservesRadius()
    {
        Vector3 first = GeodesicBiologyRuntime.CalculateVisualFounderPosition(Vector3.up, 9f, 0.1f, 0.5f, 0.25f);
        Vector3 second = GeodesicBiologyRuntime.CalculateVisualFounderPosition(Vector3.up, 9f, 0.1f, 0.5f, 0.25f);
        Vector3 different = GeodesicBiologyRuntime.CalculateVisualFounderPosition(Vector3.up, 9f, 0.1f, 0.8f, 0.75f);
        Assert.That(first, Is.EqualTo(second));
        Assert.That(first, Is.Not.EqualTo(different));
        Assert.That(first.magnitude, Is.EqualTo(9f).Within(1e-5f));
        Assert.That(Vector3.Distance(first, Vector3.up * 9f), Is.GreaterThan(0f));
        var agent = new Replicator(first, Quaternion.identity, 10f, Color.white, default, 0f, MetabolismType.Hydrogenotrophy);
        GeodesicBiologyRuntime.InitializeFounderBiologicalState(agent, 6, 2, new Vector2(293.15f, 343.15f), 20f, 0.3f, 0f, 0.2f);
        agent.position = different;
        Assert.That(agent.geodesicCellIndex, Is.EqualTo(6));
        Assert.That(agent.currentOceanLayerIndex, Is.EqualTo(2));
    }

    [Test]
    public void VentBottomResolutionRejectsDryCellsAndDoesNotDefaultToZero()
    {
        int[] activeLayers = { 0, 2, 4 };

        Assert.That(GeodesicBiologyRuntime.GetValidVentBottomLayer(0, activeLayers), Is.EqualTo(-1));
        Assert.That(GeodesicBiologyRuntime.GetValidVentBottomLayer(2, activeLayers), Is.EqualTo(3));
        Assert.That(GeodesicBiologyRuntime.GetValidVentBottomLayer(-1, activeLayers), Is.EqualTo(-1));
        Assert.That(GeodesicBiologyRuntime.GetValidVentBottomLayer(1, new[] { 0, 5 }), Is.EqualTo(4));
        Assert.That(GeodesicBiologyRuntime.GetValidVentBottomLayer(1, new[] { 0, 4 }), Is.EqualTo(3));
    }

    [Test]
    public void ZeroScatterFounderUsesExactSourceDirectionAndBottomRadius()
    {
        Vector3 sourceDirection = new Vector3(1f, 2f, 3f).normalized;
        Vector3 local = GeodesicBiologyRuntime.CalculateVisualFounderPosition(sourceDirection, 7.78f, 0f, 0.9f, 0.4f);

        Assert.That(Vector3.Angle(local, sourceDirection), Is.LessThan(1e-5f));
        Assert.That(local.magnitude, Is.EqualTo(7.78f).Within(1e-5f));
    }

    [Test]
    public void PassiveRenderBridgeDoesNotSnapBottomPositionToOceanSurface()
    {
        Vector3 packedBottomWorld = new Vector3(12f, -4f, 3f) + Quaternion.Euler(20f, 40f, 10f) * (Vector3.up * 7.78f);
        Vector3 rendered = ReplicatorRenderSystem.ResolvePassiveRenderPosition(packedBottomWorld);

        Assert.That(rendered, Is.EqualTo(packedBottomWorld));
        Assert.That(rendered, Is.Not.EqualTo(packedBottomWorld.normalized * 8.09f));
    }

    [Test]
    public void PlanetTransformRoundTripPreservesFounderLocalDirectionAndRadius()
    {
        var go = new GameObject("founder-transform-test");
        try
        {
            go.transform.SetPositionAndRotation(new Vector3(12f, -4f, 3f), Quaternion.Euler(20f, 40f, 10f));
            Vector3 local = new Vector3(1f, 2f, 3f).normalized * 7.78f;
            Vector3 roundTrip = go.transform.InverseTransformPoint(go.transform.TransformPoint(local));
            Assert.That(Vector3.Angle(roundTrip, local), Is.LessThan(1e-4f));
            Assert.That(roundTrip.magnitude, Is.EqualTo(7.78f).Within(1e-4f));
        }
        finally { Object.DestroyImmediate(go); }
    }

    [Test]
    public void FounderVentWeightUsesExistingProductionShare()
    {
        var lower = new GeodesicVentSourceOutlet(GeodesicVentHabitat.Submarine, 7, 18, 0, 1f, 0.25f, 0.5f);
        var higher = new GeodesicVentSourceOutlet(GeodesicVentHabitat.Submarine, 9, 24, 1, 1f, 0.5f, 0.75f);

        Assert.That(GeodesicBiologyRuntime.GetFounderVentWeight(lower), Is.EqualTo(0.125d).Within(1e-9d));
        Assert.That(GeodesicBiologyRuntime.GetFounderVentWeight(higher), Is.EqualTo(0.375d).Within(1e-9d));
    }

    [Test]
    public void FounderLayerHistogramSupportsLocallyVariableBottomLayers()
    {
        Assert.That(GeodesicBiologyRuntime.FormatLayerHistogram(new[] { 0, 2, 0, 3, 1 }),
            Is.EqualTo("layer0=0/layer1=2/layer2=0/layer3=3/layer4=1"));
    }

    [Test]
    public void StarvationAndLifespanRemainDistinctAndRemovalStaysSynchronized()
    {
        Assert.That(GeodesicBiologyRuntime.ClassifyLifecycleDeath(0f, 2f, 10f), Is.EqualTo(DeathCause.EnergyDepletion));
        Assert.That(GeodesicBiologyRuntime.ClassifyLifecycleDeath(1f, 11f, 10f), Is.EqualTo(DeathCause.OldAge));
        var agents = new List<Replicator> { new Replicator(Vector3.up, Quaternion.identity, 10f, Color.white, default, 0f, MetabolismType.SulfurChemosynthesis) };
        using var state = new ReplicatorPopulationState(); state.AddAgentFromReplicatorData(agents[0]);
        GeodesicBiologyRuntime.RemoveAgentAtSwapBack(0, agents, state);
        Assert.That(agents, Is.Empty); Assert.That(state.Count, Is.Zero);
    }

    [Test]
    public void SharedHabitatTemperatureStillUsesIndividualThermalTraits()
    {
        const float sharedTemperature = 320f;
        float adapted = GeodesicBiologyRuntime.CalculateTemperaturePerformance(sharedTemperature, 300f, 330f, 20f);
        float stressed = GeodesicBiologyRuntime.CalculateTemperaturePerformance(sharedTemperature, 340f, 360f, 40f);
        Assert.That(adapted, Is.EqualTo(1f));
        Assert.That(stressed, Is.EqualTo(0.5f));
    }

    [Test]
    public void SharedCompetitionIsBoundedProportionalAndTraversalIndependent()
    {
        double[] requests = { 2d, 3d, 5d };
        double factorForward = GeodesicBiologyRuntime.CalculateAvailabilityFactor(4d, requests[0] + requests[1] + requests[2]);
        double factorReverse = GeodesicBiologyRuntime.CalculateAvailabilityFactor(4d, requests[2] + requests[1] + requests[0]);
        Assert.That(factorForward, Is.EqualTo(factorReverse).Within(1e-12));
        double withdrawal = 0d;
        for (int i = 0; i < requests.Length; i++) withdrawal += requests[i] * factorForward;
        Assert.That(withdrawal, Is.EqualTo(4d).Within(1e-12));
        Assert.That(withdrawal, Is.LessThanOrEqualTo(4d));
    }

    [Test]
    public void MultipleMetabolismResourcesKeepIndependentCompetitionFactors()
    {
        double co2 = GeodesicBiologyRuntime.CalculateAvailabilityFactor(5d, 10d);
        double h2s = GeodesicBiologyRuntime.CalculateAvailabilityFactor(9d, 9d);
        double h2 = GeodesicBiologyRuntime.CalculateAvailabilityFactor(2d, 8d);
        Assert.That(Mathf.Min((float)co2, (float)h2s), Is.EqualTo(0.5f));
        Assert.That(Mathf.Min((float)co2, (float)h2), Is.EqualTo(0.25f));
    }

    [Test]
    public void SparseHabitatStampCountsUniqueNodesRatherThanAgents()
    {
        int[] stamps = new int[32];
        int[] agentNodes = { 3, 3, 3, 7, 7, 12, 12, 12, 12 };
        int samples = 0;
        for (int i = 0; i < agentNodes.Length; i++)
            if (GeodesicBiologyRuntime.MarkTouchedNode(agentNodes[i], 4, stamps)) samples++;
        Assert.That(samples, Is.EqualTo(3));
    }

    [Test]
    public void ZeroPopulationPerformsNoHabitatOrAgentEvaluationWork()
    {
        var runtime = new GeodesicBiologyRuntime();
        using var state = new ReplicatorPopulationState();
        runtime.Step(0.1f, new List<Replicator>(), state, 0.01f,
            0.01f, 0.02f, 8f, 0.8f, true, 0.02f, 0.12f, 0.25f,
            0.02f, 0.001f, 0.3f, 0.01f, 0.02f, 0.03f, 0.01f, 0.01f, 0.04f,
            0.02f, 2f, 10f, 0.1f, true, 0.2f, 0.5f, 2f, 0.5f, 50000, null);
        Assert.That(runtime.BiologySteps, Is.EqualTo(1));
        Assert.That(runtime.AgentEvaluations, Is.Zero);
        Assert.That(runtime.HabitatSamples, Is.Zero);
        Assert.That(runtime.ResourceInventoryReads, Is.Zero);
    }
}
