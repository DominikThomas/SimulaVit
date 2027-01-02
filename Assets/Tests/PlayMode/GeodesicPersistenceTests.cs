using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed partial class GeodesicStepSchedulingTests
{
    private SimulationSaveLoadService IsolatedSnapshots()
    {
        var service = Find<SimulationSaveLoadService>();
        service.SaveDirectoryOverride = Path.Combine(Application.temporaryCachePath, "SimulaVit-save-tests", Guid.NewGuid().ToString("N"));
        return service;
    }

    [Test]
    public void PersistenceRandomAndFounderStreams()
    {
        var random = new System.Random(283);
        for (int i = 0; i < 32017; i++) random.Next();
        var founders = new GeodesicFounderEmergenceSchedule();
        founders.Configure(283, 0, 0, 100, .3f, true, 300);
        while (founders.TryConsume(17.5, out _)) { }
        using var buffer = new MemoryStream();
        var writer = new GeodesicArchive(buffer, false);
        writer.RandomStream(ref random);
        founders.Transfer(writer);

        buffer.Position = 0;
        var reader = new GeodesicArchive(buffer, true);
        System.Random loaded = null;
        reader.RandomStream(ref loaded);
        var resumed = new GeodesicFounderEmergenceSchedule();
        resumed.Transfer(reader);
        Assert.That(reader.Remaining, Is.Zero);
        for (int i = 0; i < 256; i++)
        {
            Assert.That(loaded.NextDouble(), Is.EqualTo(random.NextDouble()));
            Assert.That(resumed.NextEventTime, Is.EqualTo(founders.NextEventTime));
            Assert.That(founders.TryConsume(founders.NextEventTime, out _), Is.True);
            Assert.That(resumed.TryConsume(resumed.NextEventTime, out _), Is.True);
        }
    }

    [UnityTest, Timeout(120000)]
    public IEnumerator PersistenceContinuationAndCorruption()
    {
        yield return LoadScene();
        yield return StartWorld(GeodesicThermalModel.ApproximateEcologicalProfiles, null, true, 2, biologicalStep: .5f);
        var service = IsolatedSnapshots();
        manager.SetSimulationTiming(1);
        while (manager.SimulationStepCount < 7) yield return null;
        manager.SetSimulationTiming(0);
        string before = AuthorityHash(false);
        string path = service.SaveLatestManualSnapshot();
        Assert.That(path, Is.Not.Null, service.LastError);
        Assert.That(service.ListSaveFiles()[0].GridDescription, Does.Contain("Geodesic"));
        byte[] valid = File.ReadAllBytes(path);
        string corrupt = path + GeodesicArchive.Extension;
        File.WriteAllBytes(corrupt, valid.AsSpan(0, valid.Length / 2).ToArray());
        Assert.That(service.LoadSnapshot(corrupt), Is.False);
        Assert.That(service.LastError, Is.Not.Empty);
        Assert.That(AuthorityHash(false), Is.EqualTo(before));
        Assert.That(Read<GeodesicBiologyRuntime>(manager, "geodesicBiology"), Is.SameAs(biology));
        // A valid envelope with an incompatible terrain fingerprint fails later,
        // after generation. The original world must still be able to advance.
        using (var body = GeodesicArchive.Read(path, out int level))
        {
            var metadata = new GeodesicArchive(body, true).Metadata<GeodesicWorldSnapshot>(null);
            int index = body.GetBuffer().AsSpan(0, (int)body.Position)
                .IndexOf(System.Text.Encoding.UTF8.GetBytes(metadata.terrainDigest));
            Assert.That(index, Is.Positive);
            body.GetBuffer()[index] = metadata.terrainDigest[0] == '0' ? (byte)'1' : (byte)'0';
            string mismatch = path + ".terrain" + GeodesicArchive.Extension;
            GeodesicArchive.Write(mismatch, body, level);
            Assert.That(service.LoadSnapshot(mismatch), Is.False);
            Assert.That(service.LastError, Does.Contain("geometry"));
            biology = Read<GeodesicBiologyRuntime>(manager, "geodesicBiology");
            Assert.That(AuthorityHash(false), Is.EqualTo(before));
            Assert.That(manager.SimulationStepCount, Is.EqualTo(7));
        }
        var directory = service.SaveDirectoryOverride;
        service.SaveDirectoryOverride = path;
        Assert.That(service.SaveSnapshot(), Is.Null);
        Assert.That(File.ReadAllBytes(path), Is.EqualTo(valid));
        service.SaveDirectoryOverride = directory;
        manager.SetSimulationTiming(1);
        while (manager.SimulationStepCount < 23) yield return null;
        manager.SetSimulationTiming(0);
        string expected = AuthorityHash(false);
        long expectedWindow = biology.BiologySteps;
        Assert.That(service.LoadSnapshot(path), Is.True, service.LastError);
        biology = Read<GeodesicBiologyRuntime>(manager, "geodesicBiology");
        Assert.That(AuthorityHash(false), Is.EqualTo(before));
        Assert.That(manager.SimulationStepCount, Is.EqualTo(7));
        Assert.That(manager.hydrogenToFermentationMutationChance, Is.EqualTo(.02f));
        while (manager.SimulationStepCount < 23) yield return null;
        manager.SetSimulationTiming(0);
        Assert.That(chemistry.ChemistryTicks, Is.EqualTo(2));
        Assert.That(AuthorityHash(false), Is.EqualTo(expected));
        Assert.That(biology.BiologySteps, Is.EqualTo(expectedWindow));
    }

    [UnityTest, Timeout(120000)]
    public IEnumerator PersistenceHistoricalFile()
    {
        string path = Environment.GetEnvironmentVariable("SIMULAVIT_LEGACY_FIXTURE");
        if (string.IsNullOrEmpty(path)) Assert.Ignore("Supply a historical .simv.json.gz fixture.");
        yield return LoadScene();
        var service = IsolatedSnapshots();
        using var file = File.OpenRead(path);
        using var zip = new System.IO.Compression.GZipStream(file, System.IO.Compression.CompressionMode.Decompress);
        using var reader = new StreamReader(zip);
        var saved = JsonUtility.FromJson<SimulationSaveFile>(reader.ReadToEnd());
        startup.LoadSaveFromStartScreen(path);
        Assert.That(startup.StartupComplete && manager.IsInitializedForSimulation, Is.True, service.LastError);
        Assert.That(planet.CurrentGridType, Is.EqualTo(PlanetGridType.LegacyCubeSphere));
        Assert.That(manager.SimulationTimeSeconds, Is.EqualTo(saved.clock.simulationTimeSeconds));
        Assert.That(manager.TotalPopulation, Is.EqualTo(saved.population.count));
        TestContext.WriteLine($"Legacy schema={saved.schemaVersion} time={manager.SimulationTimeSeconds:R} count={manager.TotalPopulation}");
        manager.SetSimulationTiming(0);
    }

    [UnityTest, Timeout(120000)]
    public IEnumerator PersistenceLegacyGridAndClock()
    {
        yield return LoadScene();
        yield return StartWorld(GeodesicThermalModel.ApproximateEcologicalProfiles, null, false, 2, PlanetGridType.LegacyCubeSphere);
        var service = IsolatedSnapshots();
        var legacy = ReadSaveSnapshot(service);
        legacy.schemaVersion = 3;
        legacy.grid = null;
        legacy.clock.simulationTimeSeconds = 12.5;
        Directory.CreateDirectory(service.SavesDirectory);
        string path = Path.Combine(service.SavesDirectory, "pre-grid.simv.json.gz");
        using (var file = File.Create(path))
        using (var zip = new System.IO.Compression.GZipStream(file, System.IO.Compression.CompressionMode.Compress))
        using (var json = new StreamWriter(zip)) json.Write(JsonUtility.ToJson(legacy));
        ReturnToMenu();
        yield return null;
        startup.QuickLoadFromStartScreen();
        Assert.That(startup.StartupComplete && manager.IsInitializedForSimulation, Is.True, service.LastError);
        Assert.That(manager.SimulationTimeSeconds, Is.EqualTo(12.5));
        Assert.That(planet.CurrentGridType, Is.EqualTo(PlanetGridType.LegacyCubeSphere));
        Assert.That(clock.OwnsGeodesicEnvironment, Is.False);
        manager.SetSimulationTiming(0);
    }
}
