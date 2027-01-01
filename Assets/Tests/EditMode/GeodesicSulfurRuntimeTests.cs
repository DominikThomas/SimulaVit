using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class GeodesicSulfurRuntimeTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [Test]
    public void ParallelHydrogenDemandPreservesMixedCompetition()
    {
        if (!GeodesicBiologyRuntime.ReactionDemandBurstAvailable)
            Assert.Ignore("Burst is required for the parallel request comparison.");

        using var serial = new Fixture(co2: .006d);
        using var parallel = new Fixture(co2: .006d);
        serial.runtime.ReactionDemandParallelMinimumCount = int.MaxValue;
        parallel.runtime.ReactionDemandParallelMinimumCount = 1;
        foreach (var fixture in new[] { serial, parallel })
        {
            fixture.MaxStore = .01f;
            fixture.Write(GeodesicOceanResource.O2, .07d);
            fixture.Controls();
            fixture.AddAgent(metabolism: MetabolismType.Hydrogenotrophy);
            fixture.AddAgent();
            fixture.AddAgent(.0095f, MetabolismType.Hydrogenotrophy);
            fixture.State.OptimalTempMax[2] = 345f;
            fixture.Step(hydrogenOxygenInhibition: true);
        }

        Assert.That(UsedParallelDemand(parallel, 0), Is.True);
        Assert.That(UsedParallelDemand(parallel, 1), Is.True);
        Assert.That(UsedParallelDemand(parallel, 2), Is.True);
        Assert.That(parallel.State.Count, Is.EqualTo(3));
        AssertRequestParity(serial, parallel);
        for (int i = 0; i < parallel.State.Count; i++)
        {
            double desired = ReadRequestDouble(serial, i, "Desired");
            double competed = ReadRequestDouble(serial, i, "CompetedActual");
            Assert.That(competed, Is.Positive.And.LessThan(desired), $"slot {i} must compete for CO2");
        }

        foreach (var resource in new[] { GeodesicOceanResource.CO2, GeodesicOceanResource.H2, GeodesicOceanResource.H2S })
            Assert.That(parallel.Inventory(resource), Is.EqualTo(serial.Inventory(resource)));
    }

    [Test]
    public void ParallelRequestBuildPreservesAllDissolvedMetabolismsInMixedCompetition()
    {
        if (!GeodesicBiologyRuntime.ReactionDemandBurstAvailable)
            Assert.Ignore("Burst is required for the parallel request comparison.");

        using var serial = new Fixture(co2: .006d);
        using var parallel = new Fixture(co2: .006d);
        serial.runtime.ReactionDemandParallelMinimumCount = int.MaxValue;
        parallel.runtime.ReactionDemandParallelMinimumCount = 1;
        var metabolisms = new[]
        {
            MetabolismType.Hydrogenotrophy, MetabolismType.Fermentation, MetabolismType.Photosynthesis,
            MetabolismType.Saprotrophy, MetabolismType.SulfurChemosynthesis, MetabolismType.Methanogenesis,
            MetabolismType.Methanotrophy, MetabolismType.Predation
        };
        foreach (var fixture in new[] { serial, parallel })
        {
            Set(fixture.runtime, "availability", new GeodesicBiologyAvailability
            {
                metabolismMask = GeodesicBiologyAvailability.AllMetabolisms,
                locomotionMask = GeodesicBiologyAvailability.AllLocomotions
            });
            fixture.SetPhotosyntheticLight(true);
            fixture.SetPublishedTemperature(350f);
            fixture.Controls(oxygen: true);
            var thermalRange = new Vector2(330f, 390f);
            fixture.runtime.SetFermentationControls(.02f, .5f, .25f, true, .5f, 0f, 0f, thermalRange, 20f);
            fixture.runtime.SetSaprotrophyControls(.02f, .25f, 1f, 2f, 0f, 0f, 0f, 0f, thermalRange, 20f);
            fixture.runtime.SetMethanogenesisControls(.25f, true, .5f, 0f, 0f, 0f, 1f, thermalRange, 20f);
            fixture.runtime.SetMethanotrophyControls(.25f, 0f, 0f, 0f, thermalRange, 20f);
            fixture.Write(GeodesicOceanResource.O2, .07d);
            fixture.Write(GeodesicOceanResource.OrganicC, .004d);
            fixture.Write(GeodesicOceanResource.CH4, .005d);
            foreach (var metabolism in metabolisms)
            {
                fixture.AddAgent(metabolism: metabolism);
                fixture.State.Energy[fixture.State.Count - 1] = 1f;
            }
            fixture.Step(hydrogenOxygenInhibition: true, photoCo2: .02f, photoEnergy: 8f, methaneRecipes: true);
        }

        Assert.That(parallel.State.Count, Is.EqualTo(metabolisms.Length));
        AssertRequestParity(serial, parallel);
        for (int i = 0; i < metabolisms.Length; i++)
        {
            bool dissolved = metabolisms[i] != MetabolismType.Predation;
            Assert.That(UsedParallelDemand(parallel, i), Is.EqualTo(dissolved), metabolisms[i].ToString());
            if (dissolved)
            {
                Assert.That(Get(DemandResult(parallel, i), "SampledInBurst"), Is.True);
                Assert.That(ReadRequestDouble(parallel, i, "Actual"), Is.Positive, metabolisms[i].ToString());
            }
        }
        // H and Photo compete for CO2. Fermentation and saprotrophy compete for organic carbon.
        foreach (int i in new[] { 0, 1, 2, 3 })
            Assert.That(ReadRequestDouble(parallel, i, "CompetedActual"),
                Is.Positive.And.LessThan(ReadRequestDouble(parallel, i, "Desired")), metabolisms[i].ToString());

        foreach (GeodesicOceanResource resource in Enum.GetValues(typeof(GeodesicOceanResource)))
            Assert.That(parallel.Inventory(resource), Is.EqualTo(serial.Inventory(resource)), resource.ToString());
    }

    [TestCase(true, .019f)]
    [TestCase(true, .02f)]
    [TestCase(false, .019f)]
    public void ParallelAnaerobeOxygenEfficiencyMatchesScalarAcrossLayersAndPasses(bool inhibition, float lowOxygen)
    {
        if (!GeodesicBiologyRuntime.ReactionDemandBurstAvailable)
            Assert.Ignore("Burst is required for the parallel request comparison.");

        const float highOxygen = .021f, comfort = .02f, stress = .12f;
        const float fermentationFloor = .5f, hydrogenFloor = .25f;
        const float dt = GeodesicBiologyRuntime.ReactionIntervalSeconds;
        using var serial = new Fixture(layerCount: 2);
        using var parallel = new Fixture(layerCount: 2);
        serial.runtime.ReactionDemandParallelMinimumCount = int.MaxValue;
        parallel.runtime.ReactionDemandParallelMinimumCount = 1;
        var fixtures = new[] { serial, parallel };
        foreach (var fixture in fixtures)
        {
            fixture.runtime.SetFermentationControls(.02f, .5f, .25f, inhibition, fermentationFloor,
                0f, 0f, new Vector2(330f, 390f), 20f);
            for (int i = 0; i < 8; i++)
            {
                var metabolism = i % 4 is 0 or 3 ? MetabolismType.Fermentation : MetabolismType.Hydrogenotrophy;
                fixture.AddAgent(.004f * i, metabolism);
                fixture.State.Energy[i] = 1f + i;
                fixture.State.CurrentOceanLayerIndex[i] = fixture.State.PreferredOceanLayerIndex[i] = i % 2;
            }
        }

        // Swap oxygen between the same two nodes to exercise invalidation on the next pass.
        foreach (var concentrations in new[] { new[] { lowOxygen, highOxygen }, new[] { highOxygen, lowOxygen } })
        {
            foreach (var fixture in fixtures)
            {
                for (int layer = 0; layer < concentrations.Length; layer++)
                {
                    int node = fixture.grid.GetNodeIndex(0, layer);
                    fixture.Write(GeodesicOceanResource.O2,
                        concentrations[layer] * fixture.grid.PhysicalLayerVolumeKm3[node], layer: layer);
                    fixture.Write(GeodesicOceanResource.OrganicC, 1d, layer: layer);
                    fixture.Write(GeodesicOceanResource.CO2, 1d, layer: layer);
                    fixture.Write(GeodesicOceanResource.H2, 1d, layer: layer);
                }
                fixture.Step(dt: dt, hydrogenOxygenInhibition: inhibition);
            }

            Assert.That(parallel.State.Count, Is.EqualTo(8));
            AssertRequestParity(serial, parallel);
            for (int i = 0; i < parallel.State.Count; i++)
            {
                bool fermentation = parallel.State.Metabolism[i] == MetabolismType.Fermentation;
                float oxygen = concentrations[i % 2];
                float efficiency = inhibition ? GeodesicBiologyRuntime.CalculateAnaerobeO2Efficiency(
                    oxygen, comfort, stress, fermentation ? fermentationFloor : hydrogenFloor) : 1f;
                double expected = (dt / GeodesicBiologyRuntime.ReferenceTickSeconds) * efficiency;
                if (!fermentation) expected *= .8f;
                Assert.That(UsedParallelDemand(parallel, i), Is.True, $"slot {i}");
                Assert.That(ReadRequestDouble(parallel, i, "Desired"), Is.EqualTo(expected), $"slot {i}");
            }
            foreach (var resource in new[] { GeodesicOceanResource.CO2, GeodesicOceanResource.H2,
                GeodesicOceanResource.O2, GeodesicOceanResource.OrganicC })
                for (int layer = 0; layer < concentrations.Length; layer++)
                    Assert.That(parallel.Inventory(resource, layer), Is.EqualTo(serial.Inventory(resource, layer)));
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ParallelPhotosyntheticDemandMatchesScalarInDaylightAndAtNight(bool illuminated)
    {
        if (!GeodesicBiologyRuntime.ReactionDemandBurstAvailable)
            Assert.Ignore("Burst is required for the parallel request comparison.");

        const double initialCo2 = .003d;
        using var serial = new Fixture(co2: initialCo2, layerCount: 2);
        using var parallel = new Fixture(co2: initialCo2, layerCount: 2);
        serial.runtime.ReactionDemandParallelMinimumCount = int.MaxValue;
        parallel.runtime.ReactionDemandParallelMinimumCount = 1;
        foreach (var fixture in new[] { serial, parallel })
        {
            fixture.MaxStore = .01f;
            fixture.SetPhotosyntheticLight(illuminated);
            fixture.AddAgent(.0095f, MetabolismType.Photosynthesis);
            fixture.State.Energy[0] = 1f;
            fixture.State.OptimalTempMax[0] = 345f;
            if (illuminated)
            {
                fixture.AddAgent(metabolism: MetabolismType.Hydrogenotrophy);
                fixture.AddAgent(metabolism: MetabolismType.Photosynthesis);
                fixture.State.Energy[2] = 1f;
                fixture.State.CurrentOceanLayerIndex[2] = fixture.State.PreferredOceanLayerIndex[2] = 1;
                int deepNode = fixture.grid.GetNodeIndex(0, 1);
                ((float[])Get(fixture.runtime, "temperatureByNode"))[deepNode] = 340f;
                fixture.Write(GeodesicOceanResource.CO2, initialCo2, layer: 1);
            }
            fixture.Step(photoCo2: .02f, photoEnergy: 8f);
        }

        Assert.That(UsedParallelDemand(parallel, 0), Is.True, "photosynthetic slot must be evaluated by the job");
        Assert.That(parallel.State.Count, Is.EqualTo(illuminated ? 3 : 1));
        AssertRequestParity(serial, parallel);
        foreach (var resource in new[] { GeodesicOceanResource.CO2, GeodesicOceanResource.H2, GeodesicOceanResource.O2 })
            for (int layer = 0; layer < 2; layer++)
                Assert.That(parallel.Inventory(resource, layer), Is.EqualTo(serial.Inventory(resource, layer)));

        if (illuminated)
        {
            Assert.That(UsedParallelDemand(parallel, 1), Is.True);
            Assert.That(UsedParallelDemand(parallel, 2), Is.True);
            Assert.That(ReadRequestDouble(parallel, 0, "NeedA"), Is.Positive.And.LessThan(.02d));
            Assert.That(ReadRequestDouble(parallel, 2, "NeedA"),
                Is.Positive.And.LessThan(ReadRequestDouble(parallel, 0, "NeedA")));
            for (int i = 0; i < 2; i++)
            {
                Assert.That(ReadRequestDouble(parallel, i, "CompetedActual"),
                    Is.Positive.And.LessThan(ReadRequestDouble(parallel, i, "Desired")));
                Assert.That(ReadRequestDouble(parallel, i, "Actual"), Is.Positive);
            }
            Assert.That(parallel.Inventory(GeodesicOceanResource.O2), Is.Positive);
        }
        else
        {
            foreach (string field in new[] { "NeedA", "Desired", "CompetedActual", "Actual" })
                Assert.That(ReadRequestDouble(parallel, 0, field), Is.Zero, field);
            Assert.That(parallel.Inventory(GeodesicOceanResource.CO2), Is.EqualTo(initialCo2));
            Assert.That(parallel.Inventory(GeodesicOceanResource.O2), Is.Zero);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void PhotosynthesisCreditsOnlyMeasuredTransfersBeforeMaintenance(bool detailed)
    {
        const int count = 129;
        const double carbon = .00006d;
        const float dt = .25f, maintenance = .125f, yieldPerCarbon = 100000f;
        using var f = new Fixture(co2: carbon);
        using var reference = new Fixture(co2: carbon);
        f.SetPhotosyntheticLight(true);
        f.SetPublishedTemperature(350f);
        f.runtime.ReactionDemandParallelMinimumCount = 1;
        f.runtime.LifecycleParallelMinimumCount = 1;
        f.runtime.DetailedPerformanceEnabled = detailed;
        var energy = new float[count];
        var store = new float[count];
        for (int i = 0; i < count; i++)
        {
            f.AddAgent(metabolism: MetabolismType.Photosynthesis);
            // The first allocation fits an empty store but is smaller than one ULP at 8.
            f.State.OrganicCStore[i] = store[i] = i % 2 == 0 ? 0f : 8f;
            f.State.Energy[i] = energy[i] = 1f + i / 256f;
        }

        for (int pass = 0; pass < 2; pass++)
        {
            f.Step(dt: dt, maintenance: maintenance, photoCo2: .02f, photoEnergy: yieldPerCarbon);
            Assert.That(f.State.Count, Is.EqualTo(count));
            for (int i = 0; i < count; i++)
            {
                double competed = ReadRequestDouble(f, i, "CompetedActual");
                double need = ReadRequestDouble(f, i, "NeedA");
                Assert.That(competed, Is.Positive.And.LessThan(ReadRequestDouble(f, i, "Desired")));
                // Replay the ocean transactions in slot order against independent inventories.
                bool committed = reference.resources.TryCommitPhotosynthesis(0, need * competed, f.MaxStore,
                    yieldPerCarbon, store[i], energy[i], out float afterStore, out float afterEnergy,
                    out double withdrawn, out _);
                Assert.That(committed, Is.EqualTo(i % 2 == 0), $"pass {pass}, slot {i}");
                Assert.That(ReadRequestDouble(f, i, "Actual"), Is.EqualTo(withdrawn / need));
                store[i] = afterStore;
                energy[i] = afterEnergy - maintenance * dt;
                Assert.That(f.State.OrganicCStore[i], Is.EqualTo(store[i]));
                Assert.That(f.State.Energy[i], Is.EqualTo(energy[i]));
            }
            foreach (var resource in new[] { GeodesicOceanResource.CO2, GeodesicOceanResource.O2 })
                Assert.That(f.Inventory(resource), Is.EqualTo(reference.Inventory(resource)));
        }
    }

    [Test]
    public void PhotosynthesisFillsStoreBeforeNextDemandAndPaysMaintenanceEverySlice()
    {
        using var f = new Fixture { MaxStore = .03125f };
        f.SetPhotosyntheticLight(true);
        f.AddAgent(metabolism: MetabolismType.Photosynthesis);
        f.State.Energy[0] = .015625f;
        // The first credit keeps the agent alive. The full store then blocks another credit.
        f.Step(dt: .25f, maintenance: .125f, photoCo2: .25f, photoEnergy: 8f);
        Assert.That(f.State.Count, Is.EqualTo(1));
        Assert.That(f.State.OrganicCStore[0], Is.EqualTo(f.MaxStore));
        Assert.That(f.State.Energy[0], Is.EqualTo(.234375f));
        f.Step(dt: .25f, maintenance: .125f, photoCo2: .25f, photoEnergy: 8f);
        Assert.That(ReadRequestDouble(f, 0, "Desired"), Is.Zero);
        Assert.That(f.State.Energy[0], Is.EqualTo(.203125f));
        Assert.That(f.Inventory(GeodesicOceanResource.O2), Is.EqualTo((double)f.MaxStore));
    }

    [Test]
    public void ParallelPhotosyntheticDemandReadsNegativeEnergyFromPopulation()
    {
        if (!GeodesicBiologyRuntime.ReactionDemandBurstAvailable)
            Assert.Ignore("Burst is required for the native energy comparison.");

        using var fixture = new Fixture(co2: .003d);
        fixture.runtime.ReactionDemandParallelMinimumCount = 1;
        fixture.SetPhotosyntheticLight(true);
        fixture.AddAgent(metabolism: MetabolismType.Photosynthesis);
        fixture.AddAgent(metabolism: MetabolismType.Photosynthesis);
        fixture.State.Energy[0] = -1f;
        fixture.State.Energy[1] = 1f;
        fixture.Step(photoCo2: .02f, photoEnergy: 8f);

        Assert.That(UsedParallelDemand(fixture, 0), Is.True);
        Assert.That(UsedParallelDemand(fixture, 1), Is.True);
        Assert.That(ReadRequestDouble(fixture, 0, "Desired"), Is.Zero);
        Assert.That(ReadRequestDouble(fixture, 1, "Actual"), Is.Positive);
        Assert.That(fixture.State.Count, Is.EqualTo(1));
        Assert.That(fixture.State.Energy[0], Is.GreaterThan(1f), "Swap-back keeps the committed survivor energy");
    }

    private static bool UsedParallelDemand(Fixture fixture, int index) =>
        (bool)Get(DemandResult(fixture, index), "Prepared");

    private static object DemandResult(Fixture fixture, int index)
    {
        object results = Get(fixture.runtime, "reactionDemandResults");
        return results.GetType().GetProperty("Item").GetValue(results, new object[] { index });
    }

    private static double ReadRequestDouble(Fixture fixture, int index, string field)
    {
        object request = ((Array)Get(fixture.runtime, "requests")).GetValue(index);
        return (double)request.GetType().GetField(field).GetValue(request);
    }

    private static void AssertRequestParity(Fixture serial, Fixture parallel)
    {
        var serialRequests = (Array)Get(serial.runtime, "requests");
        var parallelRequests = (Array)Get(parallel.runtime, "requests");
        for (int i = 0; i < parallel.State.Count; i++)
        {
            object reference = serialRequests.GetValue(i);
            object actual = parallelRequests.GetValue(i);
            var type = reference.GetType();
            foreach (string field in new[] { "Metabolism", "Node", "A", "B", "Product", "Supported", "NeedA", "NeedB",
                "ProductCoefficient", "EnergyPerExtent", "StorePerExtent", "Desired", "Temperature",
                "TemperaturePerformance", "CompetedActual", "Actual" })
                Assert.That(type.GetField(field).GetValue(actual), Is.EqualTo(type.GetField(field).GetValue(reference)),
                    $"slot {i} {field}");
            Assert.That(parallel.State.Energy[i], Is.EqualTo(serial.State.Energy[i]));
            Assert.That(parallel.State.OrganicCStore[i], Is.EqualTo(serial.State.OrganicCStore[i]));
        }

    }

    [Test]
    public void PublicStepFeedsSulfurAndProducesMeasuredSuspendedS0() {
        using (var f = new Fixture()) {
            f.Controls(); f.AddAgent(); double initial = f.TotalCarbon;
            f.Step();
            Assert.That(f.State.Energy[0], Is.EqualTo(.3f).Within(1e-6));
            Assert.That(f.State.OrganicCStore[0], Is.EqualTo(.02f).Within(1e-8));
            Assert.That(f.Mineral, Is.EqualTo(1d-f.Inventory(GeodesicOceanResource.H2S)).Within(1e-12));
            Assert.That(f.TotalCarbon, Is.EqualTo(initial).Within(1e-8));
        }
    }

    [TestCase(0d,1d)][TestCase(1d,0d)]
    public void MissingEitherLocalInputStopsProduction(double co2, double h2s) {
        using (var f = new Fixture(co2,h2s)) { f.Controls(); f.AddAgent(); f.React();
            Assert.That(f.State.Energy[0], Is.Zero); Assert.That(f.State.OrganicCStore[0], Is.Zero); Assert.That(f.Mineral, Is.Zero); f.AssertCleanAccounting(); }
    }

    [TestCase(0f,.001f)][TestCase(.02f,0f)][TestCase(0f,0f)][TestCase(float.NaN,.001f)]
    public void DisabledOrInvalidRequirementsCannotGenerateFreeEnergy(float co2, float h2s) {
        using (var f = new Fixture()) { f.Controls(); f.Co2Need=co2; f.H2SNeed=h2s; f.AddAgent(); f.Step();
            Assert.That(f.State.Energy[0], Is.Zero); Assert.That(f.Mineral, Is.Zero); Assert.That(f.TotalCarbon, Is.EqualTo(1d)); }
    }

    [TestCase(16,false)][TestCase(16,true)]
    public void BatchCompetitionConservesSharedCarbonAndSulfur(int count, bool mixed) {
        using (var f = new Fixture(.01d,.0003d)) { f.Controls();
            for(int i=0;i<count;i++) f.AddAgent(0f,mixed && i%2==0 ? MetabolismType.Hydrogenotrophy : MetabolismType.SulfurChemosynthesis);
            double initial=f.TotalCarbon; f.React();
            Assert.That(f.Inventory(GeodesicOceanResource.CO2), Is.GreaterThanOrEqualTo(0d));
            Assert.That(f.Inventory(GeodesicOceanResource.H2S), Is.GreaterThanOrEqualTo(0d));
            Assert.That(f.Mineral, Is.EqualTo(.0003d-f.Inventory(GeodesicOceanResource.H2S)).Within(1e-12));
            Assert.That(f.TotalCarbon, Is.EqualTo(initial).Within(1e-8)); f.AssertCleanAccounting();
        }
    }

    [TestCase(0f)][TestCase(.4f)][TestCase(1f)]
    public void StoreFractionScalesWholeReactionWithoutDiscardedCarbon(float activity) {
        using(var f=new Fixture()) { f.Controls(activity); f.AddAgent(); double initial=f.TotalCarbon; f.React();
            Assert.That(f.State.Energy[0], Is.EqualTo(.3f*activity).Within(1e-6));
            Assert.That(f.State.OrganicCStore[0], Is.EqualTo(.02f*activity).Within(1e-8));
            Assert.That(f.TotalCarbon, Is.EqualTo(initial).Within(1e-8)); f.AssertCleanAccounting(); }
    }

    [TestCase(10f)][TestCase(9.999f)]
    public void StoreCapacityLimitsDemandAndMeasuredWithdrawal(float store) {
        using(var f=new Fixture()) { f.Controls(); f.AddAgent(store); double initial=f.TotalCarbon; f.React();
            Assert.That(f.State.OrganicCStore[0], Is.EqualTo(10f));
            Assert.That(f.TotalCarbon, Is.EqualTo(initial).Within(1e-8));
            if(store==10f) { Assert.That(f.State.Energy[0], Is.Zero); Assert.That(f.Mineral, Is.Zero); }
            f.AssertCleanAccounting(); }
    }

    [TestCase(.3f)][TestCase(.5f)][TestCase(.7f)]
    public void FeedingDivisionAndDeathRecycleExactlyOnce(float split) {
        using(var f=new Fixture()) { f.Controls(); f.AddAgent(); double initial=f.TotalCarbon; f.React();
            f.Lifecycle(1f,split); Assert.That(f.State.Count, Is.EqualTo(2));
            Assert.That(f.TotalCarbon, Is.EqualTo(initial).Within(1e-8));
            for(int i=0;i<f.State.Count;i++) f.State.Age[i]=1000f;
            f.Lifecycle(0f,split); f.Lifecycle(0f,split);
            Assert.That(f.State.Count, Is.Zero); Assert.That(f.TotalCarbon, Is.EqualTo(initial).Within(1e-8)); }
    }

    [TestCase(.02f,1f)][TestCase(.07f,.8f)][TestCase(.12f,.6f)]
    public void AuthoritativeLocalOxygenReducesAllThroughput(float o2,float efficiency) {
        using(var f=new Fixture()) { f.Controls(1f,true); f.Write(GeodesicOceanResource.O2,o2); f.AddAgent(); f.React();
            Assert.That(f.State.Energy[0], Is.EqualTo(.3f*efficiency).Within(1e-6));
            Assert.That(f.State.OrganicCStore[0], Is.EqualTo(.02f*efficiency).Within(1e-8));
            Assert.That(f.Mineral, Is.EqualTo(.001f*efficiency).Within(1e-9)); f.AssertCleanAccounting(); }
    }

    [TestCase(LocomotionType.PassiveDrift)][TestCase(LocomotionType.Amoeboid)][TestCase(LocomotionType.Flagellum)]
    public void PublicDivisionMutatesOnlyChildAndPacksRebasedTraitsAndYellowColor(LocomotionType locomotion) {
        using(var f=new Fixture()) { f.Controls(1f,false,1f,1f); f.AddAgent(1f,MetabolismType.Hydrogenotrophy,locomotion); f.State.Energy[0]=5f;
            f.Step(.5f,2f); Assert.That(f.State.Count, Is.EqualTo(2));
            Assert.That(f.State.Metabolism[0], Is.EqualTo(MetabolismType.Hydrogenotrophy));
            Assert.That(f.State.Metabolism[1], Is.EqualTo(MetabolismType.SulfurChemosynthesis));
            Assert.That(f.State.Locomotion[1], Is.EqualTo(locomotion));
            Assert.That(f.State.OptimalTempMin[1], Is.EqualTo(333.15f)); Assert.That(f.State.OptimalTempMax[1], Is.EqualTo(393.15f));
            Assert.That(f.State.Color[1], Is.EqualTo(Color.yellow)); Assert.That(f.agents[1].metabolism, Is.EqualTo(f.State.Metabolism[1]));
            Assert.That(f.State.GeodesicCellIndex[1], Is.EqualTo(f.State.GeodesicCellIndex[0])); Assert.That(f.State.CurrentOceanLayerIndex[1], Is.EqualTo(0));
            f.State.CopyHotStateToAgent(1,f.agents[1]);
            Assert.That(f.agents[1].optimalTempMin, Is.EqualTo(333.15f));
            Assert.That((long)Get(f.runtime,"sulfurMutationsAllowed"), Is.EqualTo(1)); }
    }

    [TestCase(false)][TestCase(true)]
    public void MutationGateReadsChildHabitatDespiteH2SElsewhere(bool missingCO2) {
        using(var f=new Fixture()) { f.Controls(1f,false,1f,1f); f.AddAgent(1f,MetabolismType.Hydrogenotrophy); f.State.Energy[0]=5f;
            f.Write(missingCO2?GeodesicOceanResource.CO2:GeodesicOceanResource.H2S,0d);
            f.Write(GeodesicOceanResource.H2S,10d,1); f.Step(.5f,2f);
            Assert.That(f.State.Count, Is.EqualTo(2)); Assert.That(f.State.Metabolism[1], Is.EqualTo(MetabolismType.Hydrogenotrophy));
            Assert.That((long)Get(f.runtime,"sulfurMutationsBlocked"), Is.EqualTo(1)); }
    }

    [TestCase(0f,1f)][TestCase(1f,0f)]
    public void EitherNestedMutationRollCanDisableTheEdge(float outer,float inner) {
        using(var f=new Fixture()) { f.Controls(1f,false,outer,inner); f.AddAgent(1f,MetabolismType.Hydrogenotrophy); f.State.Energy[0]=5f; f.Step(.5f,2f);
            Assert.That(f.State.Metabolism[1], Is.EqualTo(MetabolismType.Hydrogenotrophy)); }
    }

    [Test]
    public void ZeroH2SControlIsBitExactWithSulfurMutationsDisabled() {
        using(var a=new Fixture(100d,0d)) using(var b=new Fixture(100d,0d)) {
            a.Controls(1f,false,1f,1f); b.Controls();
            a.AddAgent(1f,MetabolismType.Hydrogenotrophy,LocomotionType.Amoeboid); b.AddAgent(1f,MetabolismType.Hydrogenotrophy,LocomotionType.Amoeboid);
            a.State.Energy[0]=b.State.Energy[0]=5f;
            for(int tick=0;tick<20;tick++) { a.Step(.1f,10f); b.Step(.1f,10f); }
            Assert.That(a.State.Count, Is.EqualTo(b.State.Count));
            for(int i=0;i<a.State.Count;i++) { Assert.That(a.State.Energy[i], Is.EqualTo(b.State.Energy[i])); Assert.That(a.State.OrganicCStore[i], Is.EqualTo(b.State.OrganicCStore[i]));
                Assert.That(a.State.Position[i], Is.EqualTo(b.State.Position[i])); Assert.That(a.State.OptimalTempMin[i], Is.EqualTo(b.State.OptimalTempMin[i])); }
        }
    }

    [Test]
    public void SulfurMutationDrawsAreRepeatableAndRetainTheNestedRolls() {
        using(var a=new Fixture(100d,100d)) using(var b=new Fixture(100d,100d)) {
            a.Controls(1f,false,.2f,.4f); b.Controls(1f,false,.2f,.4f);
            for(int i=0;i<64;i++) { a.AddAgent(1f,MetabolismType.Hydrogenotrophy); b.AddAgent(1f,MetabolismType.Hydrogenotrophy); a.State.Energy[i]=b.State.Energy[i]=5f; }
            a.Step(.5f,2f); b.Step(.5f,2f);
            var expected=new System.Random(0x53554C46); int allowed=0;
            for(int i=0;i<64;i++) {
                bool mutated=expected.NextDouble()<.2f && expected.NextDouble()<.4f;
                if(mutated) allowed++;
                Assert.That(a.State.Metabolism[64+i], Is.EqualTo(mutated?MetabolismType.SulfurChemosynthesis:MetabolismType.Hydrogenotrophy));
                Assert.That(a.State.Metabolism[64+i], Is.EqualTo(b.State.Metabolism[64+i]));
                Assert.That(a.State.OrganicCStore[64+i], Is.EqualTo(b.State.OrganicCStore[64+i]));
            }
            Assert.That((long)Get(a.runtime,"sulfurMutationsAllowed"), Is.EqualTo(allowed));
        }
    }

    [Test]
    public void MutatedSulfurRoundTripsThroughProductionPopulationSnapshots() {
        using(var f=new Fixture()) {
            f.Controls(1f,false,1f,1f); f.AddAgent(1f,MetabolismType.Hydrogenotrophy,LocomotionType.Flagellum); f.State.Energy[0]=5f; f.Step(.5f,2f);
            var root=new GameObject("isolated sulfur snapshot manager"); root.SetActive(false);
            try {
                var manager=root.AddComponent<ReplicatorManager>();
                Set(manager,"agents",f.agents); Set(manager,"populationState",f.State);
                var snapshot=JsonUtility.FromJson<ReplicatorPopulationSnapshot>(JsonUtility.ToJson(manager.CapturePopulationSnapshot()));
                float carbon=f.State.OrganicCStore[1],energy=f.State.Energy[1]; Vector3 position=f.State.Position[1];
                Assert.That(manager.ApplyPopulationSnapshot(snapshot), Is.True);
                Assert.That(f.State.Metabolism[1], Is.EqualTo(MetabolismType.SulfurChemosynthesis));
                Assert.That(f.State.Locomotion[1], Is.EqualTo(LocomotionType.Flagellum));
                Assert.That(f.State.OrganicCStore[1], Is.EqualTo(carbon)); Assert.That(f.State.Energy[1], Is.EqualTo(energy));
                Assert.That(f.State.Position[1], Is.EqualTo(position)); Assert.That(f.State.Color[1], Is.EqualTo(Color.yellow));
                Assert.That(f.State.OptimalTempMin[1], Is.EqualTo(333.15f)); Assert.That(f.State.CurrentOceanLayerIndex[1], Is.EqualTo(0));
                f.Step(); Assert.That(f.State.Metabolism[1], Is.EqualTo(MetabolismType.SulfurChemosynthesis));
            } finally { UnityEngine.Object.DestroyImmediate(root); }
        }
    }

    [Test]
    public void SulfurReactionReadsAndWritesTheOccupiedLayerOnly() {
        using(var f=new Fixture(1d,0d,1d,2)) {
            f.Controls(); f.AddAgent(); f.AddAgent();
            f.State.CurrentOceanLayerIndex[1]=1; f.State.PreferredOceanLayerIndex[1]=1;
            f.Write(GeodesicOceanResource.CO2,1d,0,1); f.Write(GeodesicOceanResource.H2S,1d,0,1); f.React();
            Assert.That(f.State.Energy[0], Is.Zero); Assert.That(f.State.Energy[1], Is.GreaterThan(0f));
            Assert.That(f.Mineral, Is.Zero);
            Assert.That(((GeodesicOceanSuspendedField)Get(f.runtime,"suspended")).GetInventory(0,1,GeodesicSuspendedMineral.S0), Is.GreaterThan(0d));
            f.AssertCleanAccounting();
        }
    }

    [Test]
    public void TurningOffConfiguredSulfurInhibitionRetainsFullThroughputAtHighOxygen() {
        using(var f=new Fixture()) { f.Controls(1f,false); f.Write(GeodesicOceanResource.O2,1d); f.AddAgent(); f.React();
            Assert.That(f.State.Energy[0], Is.EqualTo(.3f).Within(1e-6)); f.AssertCleanAccounting(); }
    }

    [Test]
    public void PhysicalHighVolumeSulfurCommitsMeasuredInputsBeforeCredit() {
        using(var f=new Fixture(1d,1d,1e8d)) { f.Controls(); f.AddAgent(); double initial=f.TotalCarbon; f.React();
            Assert.That(f.State.Energy[0], Is.GreaterThan(0f)); Assert.That(f.TotalCarbon, Is.EqualTo(initial).Within(1e-7));
            Assert.That(f.Mineral, Is.GreaterThan(0d)); f.AssertCleanAccounting(); }
    }

    internal sealed class Fixture : IDisposable
    {
        private readonly GameObject root;
        internal readonly GeodesicOceanResourceField resources;
        internal readonly GeodesicBiologyRuntime runtime = new GeodesicBiologyRuntime();
        private readonly GeodesicBiologyDiagnostics diagnostics = new GeodesicBiologyDiagnostics();
        internal readonly List<Replicator> agents = new List<Replicator>();
        internal readonly GeodesicOceanLayerGrid grid;
        public readonly ReplicatorPopulationState State = new ReplicatorPopulationState();

        public Fixture(double co2 = 1d, double h2s = 1d, double volume = 1d, int layerCount = 1)
        {
            root = new GameObject("isolated sulfur production runtime fixture");
            root.SetActive(false); // No scene startup, generation, vents or environmental updates.
            var planet = root.AddComponent<PlanetGenerator>();
            resources = root.AddComponent<GeodesicOceanResourceField>();
            var minerals = root.AddComponent<GeodesicOceanSuspendedField>();
            var topology = GeodesicGridTopology.Build(0);
            var graph = new GeodesicTransportGraph(topology);
            var mask = new bool[topology.CellCount]; var floor = new float[topology.CellCount];
            for (int i = 0; i < mask.Length; i++) { mask[i] = true; floor[i] = 7.5f; }
            grid = new GeodesicOceanLayerGrid(topology, graph, mask, floor, 8f, layerCount, layerCount == 1 ? new[] { 0f, 1f } : new[] {0f,.5f,1f});
            minerals.Initialize(grid); Set(runtime, "suspended", minerals);
            grid.PhysicalLayerVolumeKm3[0] = volume; // Explicit physical-volume unit fixture.
            var concentrations = new double[7 * grid.NodeCapacity];
            concentrations[0] = co2; concentrations[(int)GeodesicOceanResource.H2 * grid.NodeCapacity] = 1d;
            concentrations[(int)GeodesicOceanResource.H2S * grid.NodeCapacity] = h2s;
            Set(resources, "sourceGrid", grid); Set(resources, "nodeCapacity", grid.NodeCapacity);
            Set(resources, "concentrationsByResourceThenNode", concentrations);
            Set(resources, "resourceMayHaveSpatialVariation", new bool[7]); Set(resources, "initialized", true);
            Set(runtime, "planet", planet); Set(runtime, "resources", resources); Set(runtime, "grid", grid);
            foreach (string name in new[] { "demand", "availabilityFactor", "delta" }) Set(runtime, name, new double[7 * grid.NodeCapacity]);
            foreach (string name in new[] { "stamps", "lightStamps", "touched" }) Set(runtime, name, new int[grid.NodeCapacity]);
            var temperatures = new float[grid.NodeCapacity]; var temperatureStamps = new int[grid.NodeCapacity];
            for (int i = 0; i < temperatures.Length; i++) { temperatures[i] = 350f; temperatureStamps[i] = 1; }
            Set(runtime, "temperatureByNode", temperatures); Set(runtime, "temperatureStamps", temperatureStamps);
            Set(runtime, "oxygenByNode", new float[grid.NodeCapacity]); Set(runtime, "lightByNode", new float[grid.NodeCapacity]);
            Set(runtime, "reproductionRandom", new System.Random(123456));
            Set(runtime, "temperatureMutationRandom", new System.Random(123456));
            Set(runtime, "temperatureSettings", new GeodesicBiologyTemperatureSettings { ReplicationMinEfficiency = .15f, StressMaintenanceMultiplier = 1f });
            var locomotion = GeodesicLocomotionSettings.Default; locomotion.activeSpeedMultiplier = .4f; locomotion.logDiagnostics = false;
            var steering = GeodesicLocomotionEcologyExperiments.Steering();
            runtime.SetLocomotionSettings(locomotion, steering, 4f,1.2f,2f,2f,1.5f,0f,.05f,.001f,true,.01f);
            runtime.SetVisualGrowthSettings(new ReplicatorVisualGrowthSettings { daughterSeparationDistance = 0f });
            runtime.SetAccountingDiagnostics(diagnostics);
        }

        public void AddAgent(float carbon = 0f, MetabolismType metabolism = MetabolismType.SulfurChemosynthesis, LocomotionType locomotion = LocomotionType.Anchored)
        {
            var agent = new Replicator(grid.SourceTopology.CellDirections[0] * 7.9f, Quaternion.identity, 100f,
                Color.white, default, .5f, metabolism, locomotion);
            GeodesicBiologyRuntime.InitializeFounderBiologicalState(agent, 0, 0, new Vector2(330f, 390f), 20f, 0f, 0f, .002f);
            agent.organicCStore = carbon;
            agents.Add(agent); State.AddAgentFromReplicatorData(agent);
        }

        public double Inventory(GeodesicOceanResource resource, int layer = 0) => resources.GetNodeInventory(0, layer, resource);
        public double TotalCarbon
        {
            get
            {
                double total = Inventory(GeodesicOceanResource.CO2) + Inventory(GeodesicOceanResource.OrganicC);
                for (int i = 0; i < State.Count; i++) total += State.OrganicCStore[i];
                return total;
            }
        }

        public float Co2Need = .02f, H2SNeed = .001f, Energy = .3f, MaxStore = 10f;
        public double Mineral => ((GeodesicOceanSuspendedField)Get(runtime, "suspended")).GetInventory(0, 0, GeodesicSuspendedMineral.S0);
        public void Write(GeodesicOceanResource resource, double inventory, int cell = 0, int layer = 0) {
            int node = grid.GetNodeIndex(cell, layer);
            ((double[])Get(resources, "concentrationsByResourceThenNode"))[(int)resource * grid.NodeCapacity + node] = inventory / grid.PhysicalLayerVolumeKm3[node];
        }
        public void Controls(float activity = 1f, bool oxygen = false, float outer = 0f, float inner = 0f) =>
            runtime.SetSulfurControls(activity, oxygen, .6f, outer, inner, .0005f, .001f, new Vector2(333.15f,393.15f), 20f);
        public void SetPublishedTemperature(float kelvin)
        {
            var surface = root.GetComponent<GeodesicSurfaceTemperatureField>();
            var ocean = root.AddComponent<GeodesicOceanTemperatureField>();
            var temperatures = new float[grid.CellCount];
            Array.Fill(temperatures, kelvin);
            Set(surface, "initialized", true);
            Set(surface, "runtimeCellCount", grid.CellCount);
            Set(surface, "surfaceTemperatureKelvinByCell", temperatures);
            Set(ocean, "surfaceField", surface);
            Set(ocean, "sourceGrid", grid);
            Set(ocean, "initialized", true);
            Set(ocean, "subsurfaceTemperatureKelvinByNode", new float[grid.NodeCapacity]);
            Set(runtime, "oceanTemperature", ocean);
            runtime.SetLifecycleThermalSamplingMode(LifecycleThermalSamplingMode.Optimized);
        }

        public void SetPhotosyntheticLight(bool illuminated)
        {
            var surface = root.AddComponent<GeodesicSurfaceTemperatureField>();
            var sun = root.AddComponent<SunSkyRotator>();
            Vector3 normal = grid.SourceTopology.CellDirections[0].normalized;
            Vector3 tangent = Vector3.Cross(normal, Vector3.up).normalized;
            Set(sun, "publishedPlanetToSunDirectionWorld", illuminated ? .6f * normal + .8f * tangent : -normal);
            Set(sun, "isPublishedDirectionValid", true);
            Set(surface, "topology", grid.SourceTopology);
            Set(surface, "sunDirectionProvider", sun);
            Set(runtime, "surfaceTemperature", surface);
        }

        public void Step(float dt = .5f, float rate = 0f, float maintenance = 0f, bool hydrogenOxygenInhibition = false,
            float photoCo2 = 0f, float photoEnergy = 0f, bool methaneRecipes = false) =>
            runtime.Step(dt, agents, State, maintenance,
            .01f, .02f, 8f, .8f, hydrogenOxygenInhibition, .02f, .12f, .25f, Co2Need, H2SNeed, Energy,
            methaneRecipes ? .01f : 0f, methaneRecipes ? .04f : 0f, methaneRecipes ? 3f : 0f,
            methaneRecipes ? .01f : 0f, methaneRecipes ? .02f : 0f, methaneRecipes ? 3f : 0f,
            photoCo2,photoEnergy,MaxStore,rate,true,.2f,.5f,2f,.5f,30000,null,
            new GeodesicBiologyTemperatureSettings { ReplicationMinEfficiency = .15f, StressMaintenanceMultiplier = 1f });
        public void React(bool observe = true) =>
            GeodesicReactionTestPipeline.React(runtime, State, MaxStore, observe, Co2Need, H2SNeed, Energy, .02f, .12f);

        public void Lifecycle(float rate, float split) => Invoke(runtime, "RunLifecycle", 1f, agents, State,
            0f, rate, true, .2f, .5f, 2f, split, 10, null, false, false, null);

        public void AssertCleanAccounting()
        {
            var reactions = (GeodesicBiologyDiagnostics.ReactionAccounting[])Get(diagnostics, "reactions");
            var r = reactions[(int)MetabolismType.SulfurChemosynthesis];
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
            State.Dispose();
            runtime.Clear();
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static void Set(object target, string name, object value) => target.GetType().GetField(name, Private).SetValue(target, value);
    private static object Get(object target, string name) => target.GetType().GetField(name, Private).GetValue(target);
    private static void Invoke(object target, string name, params object[] values) => target.GetType().GetMethod(name, Private).Invoke(target, values);
}
