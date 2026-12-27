using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class ReplicatorHudPreparationTests
{
    [Test]
    public void SameFrameEventsMatchReferenceForEveryMetabolismAndLocomotion()
    {
        var agents = new List<Replicator>();
        var metabolisms = (MetabolismType[])Enum.GetValues(typeof(MetabolismType));
        var locomotions = (LocomotionType[])Enum.GetValues(typeof(LocomotionType));
        foreach (var metabolism in metabolisms)
        foreach (var locomotion in locomotions)
            for (int copy = 0; copy <= (int)metabolism + (int)locomotion; copy++)
                agents.Add(Agent(metabolism, locomotion));

        var reference = new ReplicatorHudPresenter { ReuseFrameStatistics = false };
        var candidate = new ReplicatorHudPresenter();
        var rng = UnityEngine.Random.state;
        foreach (var guiEvent in new[] { EventType.Layout, EventType.MouseDown, EventType.Repaint })
        {
            Assert.That(reference.PreparePopulationStatistics(agents, 10), Is.True);
            Assert.That(candidate.PreparePopulationStatistics(agents, 10), Is.EqualTo(guiEvent == EventType.Layout));
            foreach (var locomotion in locomotions)
            {
                int expectedTotal = 0;
                foreach (var metabolism in metabolisms)
                {
                    int expected = 1 + (int)metabolism + (int)locomotion;
                    Assert.That(reference.PopulationStatistic(locomotion, metabolism), Is.EqualTo(expected));
                    Assert.That(candidate.PopulationStatistic(locomotion, metabolism), Is.EqualTo(expected));
                    expectedTotal += expected;
                }
                Assert.That(candidate.PopulationStatistic(locomotion), Is.EqualTo(expectedTotal));
            }
        }
        Assert.That(UnityEngine.Random.state, Is.EqualTo(rng));
        Assert.That(agents.Count, Is.EqualTo(192));
    }

    [Test]
    public void RefreshesAfterPopulationChangesAndWorldReplacement()
    {
        var candidate = new ReplicatorHudPresenter { ReuseFrameStatistics = true };
        var founder = Agent(MetabolismType.Hydrogenotrophy, LocomotionType.PassiveDrift);
        var agents = new List<Replicator> { founder };
        Assert.That(candidate.PreparePopulationStatistics(agents, 3), Is.True);
        Assert.That(candidate.PreparePopulationStatistics(agents, 3), Is.False);
        // Birth followed by death in the same frame leaves Count unchanged.
        var daughter = Agent(MetabolismType.Fermentation, LocomotionType.Flagellum);
        agents.Add(daughter);
        agents.RemoveAt(0);
        candidate.InvalidatePopulationStatistics();
        Assert.That(candidate.PreparePopulationStatistics(agents, 3), Is.True);
        Assert.That(candidate.PopulationStatistic(LocomotionType.PassiveDrift), Is.Zero);
        Assert.That(candidate.PopulationStatistic(LocomotionType.Flagellum, MetabolismType.Fermentation), Is.EqualTo(1));
        Assert.That(agents[0], Is.SameAs(daughter));
        Assert.That(candidate.PreparePopulationStatistics(new List<Replicator> { founder }, 3), Is.True);
        agents.Clear();
        Assert.That(candidate.PreparePopulationStatistics(agents, 3), Is.True);
        Assert.That(candidate.PopulationStatistic(LocomotionType.Flagellum), Is.Zero);
    }

    [Test]
    public void FirstHudEventRefreshesAfterZeroStepPausedHiddenOrAcceleratedFrames()
    {
        var candidate = new ReplicatorHudPresenter { ReuseFrameStatistics = true };
        var founder = Agent(MetabolismType.Hydrogenotrophy, LocomotionType.PassiveDrift);
        var agents = new List<Replicator> { founder };
        Assert.That(candidate.PreparePopulationStatistics(agents, 20), Is.True);
        Assert.That(candidate.PreparePopulationStatistics(agents, 21), Is.True);
        Assert.That(candidate.PreparePopulationStatistics(agents, 21), Is.False);
        // The HUD was hidden during frames 22–26. Several ordered steps may run between events.
        founder.locomotion = LocomotionType.Amoeboid;
        founder.metabolism = MetabolismType.Methanogenesis;
        candidate.InvalidatePopulationStatistics();
        founder.locomotion = LocomotionType.Anchored;
        candidate.InvalidatePopulationStatistics();
        Assert.That(candidate.PreparePopulationStatistics(agents, 27), Is.True);
        Assert.That(candidate.PopulationStatistic(LocomotionType.Anchored, MetabolismType.Methanogenesis), Is.EqualTo(1));
        Assert.That(candidate.PopulationStatistic(LocomotionType.Amoeboid), Is.Zero);
        Assert.That(candidate.PreparePopulationStatistics(agents, 27), Is.False);
    }

    [Test]
    public void ProductionLoadInvalidatesSameFrameSnapshotWhenPopulationSizeIsUnchanged()
    {
        var root = new GameObject("HUD population restore fixture");
        root.SetActive(false);
        try
        {
            var manager = root.AddComponent<ReplicatorManager>();
            manager.enableRendering = false;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var agents = (List<Replicator>)typeof(ReplicatorManager).GetField("agents", flags).GetValue(manager);
            var presenter = (ReplicatorHudPresenter)typeof(ReplicatorManager).GetField("hudPresenter", flags).GetValue(manager);
            var saved = new ReplicatorPopulationSnapshot { count = 1 };
            saved.replicators.Add(new ReplicatorSnapshot
            {
                metabolism = nameof(MetabolismType.Hydrogenotrophy),
                locomotion = nameof(LocomotionType.PassiveDrift),
                size = 1f,
                maxLifespan = 10f
            });
            Assert.That(manager.ApplyPopulationSnapshot(saved), Is.True);
            Assert.That(presenter.PreparePopulationStatistics(agents, 10), Is.True);
            Assert.That(presenter.PreparePopulationStatistics(agents, 10), Is.False);
            saved.replicators[0].locomotion = nameof(LocomotionType.Flagellum);
            saved.replicators[0].metabolism = nameof(MetabolismType.Fermentation);
            Assert.That(manager.ApplyPopulationSnapshot(saved), Is.True);
            Assert.That(agents.Count, Is.EqualTo(1));
            Assert.That(presenter.PreparePopulationStatistics(agents, 10), Is.True);
            Assert.That(presenter.PopulationStatistic(LocomotionType.PassiveDrift), Is.Zero);
            Assert.That(presenter.PopulationStatistic(LocomotionType.Flagellum, MetabolismType.Fermentation), Is.EqualTo(1));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void WorldInitializationAndMenuResetRestoreProductionHudMode()
    {
        var root = new GameObject("HUD mode lifecycle fixture");
        root.SetActive(false);
        try
        {
            var manager = root.AddComponent<ReplicatorManager>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var presenter = (ReplicatorHudPresenter)typeof(ReplicatorManager).GetField("hudPresenter", flags).GetValue(manager);
            var agents = new List<Replicator>();
            var measurement = new ReplicatorHudMeasurement(10, 4, 2, 1, 1);

            Assert.That(presenter.ReuseFrameStatistics, Is.True);
            Assert.That(presenter.Measurement, Is.Null);
            Assert.That(presenter.PreparePopulationStatistics(agents, 10), Is.True);
            Assert.That(presenter.PreparePopulationStatistics(agents, 10), Is.False);

            manager.ConfigureHudMeasurement(measurement, reuseStatistics: false);
            Assert.That(presenter.Measurement, Is.SameAs(measurement));
            Assert.That(presenter.PreparePopulationStatistics(agents, 10), Is.True);
            Assert.That(presenter.PreparePopulationStatistics(agents, 10), Is.True);

            manager.ConfigureHudMeasurement(measurement, reuseStatistics: true);
            Assert.That(presenter.Measurement, Is.SameAs(measurement));
            Assert.That(presenter.PreparePopulationStatistics(agents, 10), Is.True);
            Assert.That(presenter.PreparePopulationStatistics(agents, 10), Is.False);

            manager.ResetHudMeasurement();
            Assert.That(presenter.Measurement, Is.Null);
            Assert.That(presenter.ReuseFrameStatistics, Is.True);
            Assert.That(presenter.PreparePopulationStatistics(agents, 10), Is.True);

            manager.ConfigureHudMeasurement(measurement, reuseStatistics: false);
            manager.DeinitializeForStartupMenu();
            Assert.That(presenter.Measurement, Is.Null);
            Assert.That(presenter.ReuseFrameStatistics, Is.True);
            Assert.That(presenter.PreparePopulationStatistics(agents, 10), Is.True);

            manager.ConfigureHudMeasurement(measurement, reuseStatistics: false);
            // HUD reset takes place at entry, even if the new world's dependencies are missing.
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("ReplicatorManager is missing required references"));
            Assert.That(manager.InitializeForSimulation(false), Is.False);
            Assert.That(presenter.Measurement, Is.Null);
            Assert.That(presenter.ReuseFrameStatistics, Is.True);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static Replicator Agent(MetabolismType metabolism, LocomotionType locomotion) =>
        new Replicator(Vector3.zero, Quaternion.identity, 10f, Color.white, default, 0f, metabolism, locomotion);
}
