using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;

internal sealed class GeodesicEcologyRunner
{
    private const int EcologyFounderDelay = 60;
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly FieldInfo DiagnosticId =
        typeof(Replicator).GetField("nextDiagnosticId", BindingFlags.Static | BindingFlags.NonPublic);
    private readonly Scene scene;
    private readonly SimulationStartupController startup;
    private readonly PlanetGenerator planet;
    private readonly ReplicatorManager manager;
    private readonly ReplicatorSimulationPipeline clock;
    private readonly Camera camera;
    private readonly GeodesicOceanResourceField resource;
    private readonly GeodesicSurfaceTemperatureField thermal;
    private readonly GeodesicOceanTemperatureField ocean;
    private readonly GeodesicAtmosphereField atmosphere;
    private readonly bool previousAutosave;
    private GeodesicBiologyRuntime biology;
    private ReplicatorPopulationState packed;
    private List<Replicator> agents;

    internal GeodesicEcologyRunner(Scene scene)
    {
        this.scene = scene;
        startup = Find<SimulationStartupController>();
        planet = Find<PlanetGenerator>();
        manager = Find<ReplicatorManager>();
        clock = manager.GetComponent<ReplicatorSimulationPipeline>();
        camera = Find<Camera>();
        resource = planet.GetComponent<GeodesicOceanResourceField>();
        thermal = planet.GetComponent<GeodesicSurfaceTemperatureField>();
        ocean = planet.GetComponent<GeodesicOceanTemperatureField>();
        atmosphere = planet.GetComponent<GeodesicAtmosphereField>();
        previousAutosave = Read<bool>(startup, "saveStartupConfigOnStart");
        foreach (var root in scene.GetRootGameObjects())
            foreach (var music in root.GetComponentsInChildren<RandomMusicPlayer>(true)) music.enabled = false;
    }

    private T Find<T>() where T : Component => scene.GetRootGameObjects()
        .Select(root => root.GetComponentInChildren<T>(true)).FirstOrDefault(component => component != null);

    private static void ThrowIfStopped(string directory)
    {
        if (directory != null && File.Exists(Path.Combine(directory, "stop.requested")))
            throw new OperationCanceledException("Experiment stop requested.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static T Read<T>(object instance, string name) =>
        (T)instance.GetType().GetField(name, Fields).GetValue(instance);
    private static void Set(object instance, string name, object value) =>
        instance.GetType().GetField(name, Fields).SetValue(instance, value);
    private static void Call(object instance, string name, params object[] arguments) =>
        instance.GetType().GetMethod(name, Fields).Invoke(instance, arguments);

    [Serializable]
    internal sealed class EcologyRequest
    {
        public int durationSeconds = 120, sampleSeconds = 15, subdivision = 6;
        public float locomotionMutation = .1f, locomotionUpgrade = .5f;
        public bool passiveOnly;
        public int planetSeed = 123456, chunkSteps = 8;
        public string pacing = "demand";
    }

    [Serializable]
    private sealed class EcologyRun
    {
        public string status, unityVersion, device, processor, scheduling, authorityHash, passiveExecution, thermalModel;
        public string resolvedSteering, baselineAuthorityHash;
        public int schemaVersion = 2, generationVersion, biologySeed, workerCount, chunkSteps;
        public float renderingSubdivision, colliderSubdivision, oceanRenderingSubdivision;
        public double fixedStepSeconds, photosynthesisUnlockSeconds, startupWallSeconds, prebioticWallSeconds, runtimeWallSeconds, schedulerWallSeconds;
        public double telemetryWallSeconds, simulatedSecondsPerWallSecond, simulatedSecondsPerSchedulerSecond, age;
        public long steps, schedulerThreadAllocatedBytes;
        public bool observerParityChecked, controlledGateProbePassed, startupFilesPreserved, burstEnabled;
        public EcologyRequest request;
        public string[] metabolisms, locomotions, deathCauses, photosynthesisGates, oceanResources, atmosphericGases;
        public int oceanLayers, oceanCells, gridCells, submarineOutletCells, peakSampledPopulation;
        public long discardedDemandSteps, limitedBatches, physicsStateSamples;
        public float photosynthesisMinimumLight, photosynthesisMinimumCO2;
        public string configurationSource = "Cloned PlanetScene startup defaults with E1 session overrides";
    }

    [Serializable]
    private sealed class EcologySample
    {
        public double age, runtimeWallSeconds, schedulerWallSeconds, telemetryWallSeconds, simulatedSecondsPerWallSecond;
        public long steps, births, deaths, resourceTicks, thermalTicks;
        public long passiveHorizontalArrivals, passiveVerticalArrivals;
        public int population, hydrogenAtVentBottom, hydrogenOutsideOcean;
        public bool photosynthesisUnlocked;
        public int[] byMetabolism, byLocomotion, byMetabolismLocomotionLayer, occupiedOceanCells;
        public int[] hydrogenPhotoHabitatByLocomotion, hydrogenVentBottomByLocomotion, deathCausesByMetabolism;
        public long[] finalTransitions, habitatBlockedTransitions, photosynthesisByGate, locomotionTransitions;
        public long sulfurGateSuccesses, fermentationGateSuccesses;
        public double[] oceanInventory, atmosphereInventory;
        public string chemistryTelemetry;
    }

    internal IEnumerator Run(EcologyRequest request, string directory, bool validation)
    {
        Require(Application.isBatchMode && SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null, "A Null graphics batch session is required.");
        Require(request.durationSeconds >= 1 && request.durationSeconds <= 86400
            && request.sampleSeconds >= 1 && request.sampleSeconds <= request.durationSeconds
            && request.subdivision >= 2 && request.subdivision <= 6, "Invalid horizon, interval or subdivision.");
        Require(request.locomotionMutation >= 0f && request.locomotionMutation <= 1f
            && request.locomotionUpgrade >= 0f && request.locomotionUpgrade <= 1f, "Invalid locomotion probability.");
        Require(request.chunkSteps >= 1 && request.chunkSteps <= 1024, "Batch must contain 1 to 1024 steps.");
        Require(request.pacing == "unrestricted" || request.pacing == "demand" || request.pacing == "budgeted", "Unknown pacing.");
        Directory.CreateDirectory(directory);
        string[] oldFiles = EcologyProfileHashes();
        var run = new EcologyRun { request = request, status = "running" };
        WriteEcologyJson(directory, "metadata.json", run);
        try
        {
            yield return StartEcologyWorld(request, run, directory);
            yield return AdvanceEcology(request, run, directory, observe: true);
            run.authorityHash = AuthorityHash();
            startup.ExitToMainMenu();
            if (validation)
            {
                var control = new EcologyRun { request = request, status = "complete" };
                yield return StartEcologyWorld(request, control, null);
                yield return AdvanceEcology(request, control, null, observe: false);
                run.baselineAuthorityHash = control.authorityHash = AuthorityHash();
                WriteEcologyJson(directory, "baseline-runtime.json", control);
                Require(run.authorityHash == run.baselineAuthorityHash, "Observer and regrouped FixedDemand authority differ.");
                run.observerParityChecked = true;
                ValidateEcologyGateObservation();
                run.controlledGateProbePassed = true;
                startup.ExitToMainMenu();
            }
            Require(EcologyProfileHashes().SequenceEqual(oldFiles), "Last-used or named startup files changed.");
            run.startupFilesPreserved = true;
            run.status = "complete";
            WriteEcologyJson(directory, "metadata.json", run);
        }
        finally
        {
            Set(startup, "saveStartupConfigOnStart", previousAutosave);
        }
    }

    private string AuthorityHash() => GeodesicAuthorityDigest.Compute(packed, agents, biology, resource,
        thermal, ocean, atmosphere, planet, includeRequests: true);

    private void ValidateEcologyGateObservation()
    {
        // Use the finished replay world's real light, resources and temperature. The two
        // probe daughters stay outside the population and the forced draw follows hashing.
        var grid = resource.SourceGrid;
        var direction = biology.EcologySun(manager.SimulationTimeSeconds);
        int cell = -1;
        Vector3 position = default;
        for (int candidate = 0; candidate < grid.CellCount; candidate++)
        {
            if (!grid.IsNodeActive(candidate, 2)) continue;
            int node = grid.GetNodeIndex(candidate, 0);
            Vector3 local = grid.SourceTopology.CellDirections[candidate] * grid.LayerCenterRadius[node];
            position = planet.transform.TransformPoint(local);
            if (!biology.IsEcologyPhotosynthesisHabitat(candidate, 0, position, direction)) continue;
            cell = candidate;
            break;
        }
        Require(cell >= (0), "Controlled probe needs a lit CO2- and temperature-eligible surface.");

        var observer = new GeodesicEcologyObserver();
        biology.EcologyObserver = observer;
        var mutate = typeof(GeodesicBiologyRuntime).GetMethod("TryMutatePhotosyntheticChild", Fields);
        for (int layer = 0; layer <= 2; layer += 2)
        {
            Set(biology, "photosynthesisMutationRandom", new System.Random(1));
            var child = new Replicator(position, Quaternion.identity, 120f, Color.white, default, .5f,
                MetabolismType.Hydrogenotrophy)
            {
                geodesicCellIndex = cell,
                currentOceanLayerIndex = layer,
                position = planet.transform.TransformPoint(grid.SourceTopology.CellDirections[cell]
                    * grid.LayerCenterRadius[grid.GetNodeIndex(cell, layer)])
            };
            bool applied = (bool)mutate.Invoke(biology, new object[] { child });
            Require(applied == (layer == 0), "Failed ecology check: applied");
            Require(child.metabolism == (layer == 0 ? MetabolismType.Photosynthesis : MetabolismType.Hydrogenotrophy), "Failed ecology check: child.metabolism");
        }
        Require(observer.PhotosynthesisSites.Count == (1), "Failed ecology check: observer.PhotosynthesisSites.Count");
        Require(observer.PhotosynthesisSites[grid.GetNodeIndex(cell, 0)] == (1), "Failed ecology check: observer.PhotosynthesisSites[grid.GetNodeIndex(cell, 0)]");
        Require(observer.PhotosynthesisByGate[(int)GeodesicBiologyRuntime.PhotosynthesisGate.Eligible] == (1), "Failed ecology check: observer.PhotosynthesisByGate[(int)GeodesicBiologyRuntime.PhotosynthesisGate.Eligible]");
        Require(observer.PhotosynthesisByGate[(int)GeodesicBiologyRuntime.PhotosynthesisGate.Light] == (1), "Failed ecology check: observer.PhotosynthesisByGate[(int)GeodesicBiologyRuntime.PhotosynthesisGate.Light]");

        Call(biology, "ObservePassiveArrival", cell, 2, cell, 1, true);
        Call(biology, "ObservePassiveArrival", cell, 1, cell, 0, true);
        Require(observer.PassiveVerticalArrivals == (1), "Count dark-to-lit entry and exclude lit-to-lit movement.");
        biology.EcologyObserver = null;
    }

    private IEnumerator StartEcologyWorld(EcologyRequest request, EcologyRun run, string directory)
    {
        int seed = request.planetSeed;
        UnityEngine.Random.InitState(seed);
        DiagnosticId.SetValue(null, 0L);
        manager.enabled = true;
        manager.SelectGeodesicScheduling(GeodesicSchedulingMode.FixedDemand);
        var config = startup.SceneStartupDefaults;
        config.gridType = PlanetGridType.GeodesicIcosphere;
        config.geodesicSubdivisionLevel = request.subdivision;
        config.useRandomSeed = false;
        config.planetSeed = seed;
        config.initialSpawnCount = 1000;
        config.geodesicBiologicalStepSeconds = .5f;
        config.geodesicBiologySpawnDelaySeconds = EcologyFounderDelay;
        config.geodesicFounderEmergenceMode = GeodesicFounderEmergenceMode.Batch;
        config.geodesicFounderOngoingEmergence = false;
        config.enablePerformanceRecording = false;
        config.chemistryTelemetryIntervalSimSeconds = 0f;
        config.populationTelemetryIntervalSimSeconds = 0f;
        var settings = config.biology;
        settings.maxPopulation = 30000;
        settings.hydrogenotrophyEnergyPerTick = 4f;
        settings.photosynthesisEnergyPerCo2 = .5f;
        settings.hydrogenToPhotosynthesisMutationChance = .5f;
        settings.hydrogenToFermentationMutationChance = .02f;
        settings.locomotionMutationChance = request.locomotionMutation;
        settings.locomotionUpgradeChance = request.locomotionUpgrade;
        settings.geodesicPhotosyntheticFounderCount = settings.geodesicSaprotrophFounderCount = 0;
        settings.geodesicMethanogenFounderCount = settings.geodesicMethanotrophFounderCount = 0;
        settings.geodesicPredation.founderCount = 0;
        settings.geodesicAvailability.metabolismMask |= 1 << (int)MetabolismType.Photosynthesis;
        settings.geodesicAvailability.locomotionMask = request.passiveOnly
            ? GeodesicBiologyAvailability.PassiveLocomotion : GeodesicBiologyAvailability.AllLocomotions;

        Set(startup, "saveStartupConfigOnStart", false);
        Set(manager, "logMetabolismReports", false);
        Set(manager, "logGeodesicBiologyReports", false);
        Call(startup, "ApplyLoadedStartupConfig", config);
        manager.enableRendering = false;
        manager.showSimulationHud = false;
        if (camera != null) camera.enabled = false;
        var timer = Stopwatch.StartNew();
        startup.StartSimulationPaused();
        while (!startup.StartupComplete)
        {
            Require(!startup.GenerationFailed, "Failed ecology check: startup.GenerationFailed");
            Require(timer.Elapsed.TotalSeconds < (180), "PlanetScene startup");
            yield return null;
        }
        run.startupWallSeconds = timer.Elapsed.TotalSeconds;

        // Preserve the production initialization, clock, and fixed publication owner.
        foreach (var root in scene.GetRootGameObjects())
            foreach (var component in root.GetComponentsInChildren<Behaviour>(true))
                if (component is Camera or GeodesicOceanFe2Visual or GeodesicOceanSedimentVisual or VentVisualizer or
                    UnderwaterVolumeController or SimulationSpeedController or PlanetCellInspectorController or GeodesicCellPicker)
                    component.enabled = false;
        manager.enabled = false;
        clock.FixedStepBudgetOverrideMilliseconds = request.pacing == "budgeted" && directory != null ? null : 0d;
        biology = Read<GeodesicBiologyRuntime>(manager, "geodesicBiology");
        packed = Read<ReplicatorPopulationState>(manager, "populationState");
        agents = Read<List<Replicator>>(manager, "agents");
        Require(manager.IsInitializedForSimulation && clock.OwnsGeodesicEnvironment && resource.UsesStepPublication &&
            thermal.UsesStepPublication && !clock.UseBenchmarkFixedStep && !manager.enableRendering, "Failed ecology check: manager.IsInitializedForSimulation && clock.OwnsGeodesicEnvironment && resource.UsesStepPublication && thermal.UsesStepPublication && !clock.UseBenchmarkFixedStep && !manager.enableRendering");
        Require(manager.SimulationStepCount == 0, "Failed ecology check: manager.SimulationStepCount");
        Require(clock.FixedBiologicalStepSeconds == (.5d), "Failed ecology check: clock.FixedBiologicalStepSeconds");
        Require(packed.Count == 0, "Initial world before prebiotic transport");
        if (directory != null)
            WriteEcologyJson(directory, "resolved-startup.json", startup.CurrentConfig);

        // Startup contains zero H2. Allow the normal vents and transport to establish a viable
        // habitat before the one scheduled batch. No resource or placement bypass is needed.
        timer.Restart();
        while (manager.SimulationTimeSeconds < EcologyFounderDelay)
        {
            int steps = Math.Min(8, (int)((EcologyFounderDelay - manager.SimulationTimeSeconds) * 2));
            long before = manager.SimulationStepCount;
            ThrowIfStopped(directory);
            clock.RunExperimentDemand(steps);
            Require(manager.SimulationStepCount > before, "Prebiotic FixedDemand did not advance.");
            yield return null;
        }
        run.prebioticWallSeconds = timer.Elapsed.TotalSeconds;
        Require(packed.Count == (1000), "Production batch founder count at release");
        Require(agents.All(agent => agent.metabolism == MetabolismType.Hydrogenotrophy
            && agent.locomotion == LocomotionType.PassiveDrift), "Production founder phenotypes");
        Require(manager.hydrogenToPhotosynthesisMutationChance == (.5f), "Failed ecology check: manager.hydrogenToPhotosynthesisMutationChance");
        Require(manager.hydrogenToFermentationMutationChance == (.02f), "Failed ecology check: manager.hydrogenToFermentationMutationChance");

        run.unityVersion = Application.unityVersion;
        run.device = SystemInfo.graphicsDeviceType.ToString();
        run.processor = SystemInfo.processorType;
        run.workerCount = Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount;
        run.burstEnabled = Unity.Burst.BurstCompiler.IsEnabled;
        run.scheduling = manager.GeodesicScheduling.ToString();
        run.fixedStepSeconds = clock.FixedBiologicalStepSeconds;
        run.generationVersion = PlanetGenerator.GenerationVersion;
        run.biologySeed = biology.BiologySeed;
        run.photosynthesisUnlockSeconds = planet.photosynthesisUnlockSeconds;
        run.photosynthesisMinimumLight = Read<float>(biology, "photosynthesisMinLight");
        run.photosynthesisMinimumCO2 = Read<float>(biology, "photosynthesisMinCO2");
        run.thermalModel = thermal.ActiveThermalModel.ToString();
        run.renderingSubdivision = planet.geodesicRenderSubdivisionLevel;
        run.colliderSubdivision = planet.geodesicColliderSubdivisionLevel;
        run.oceanRenderingSubdivision = planet.geodesicOceanRenderSubdivisionLevel;
        run.passiveExecution = biology.PassiveMovement.Mode.ToString();
        run.resolvedSteering = biology.DescribeResolvedLocomotionControls();
    }

    private IEnumerator AdvanceEcology(EcologyRequest request, EcologyRun run, string directory, bool observe)
    {
        bool unrestricted = observe && request.pacing == "unrestricted";
        run.chunkSteps = observe ? request.chunkSteps : 3;
        double abandonedAtStart = clock.AbandonedWallDemandSeconds;
        var grid = resource.SourceGrid;
        var observer = observe ? new GeodesicEcologyObserver() : null;
        biology.EcologyObserver = observer;
        var telemetry = observe ? new EcologySampler(this, run, observer) : null;
        using var rows = observe ? new StreamWriter(Path.Combine(directory, "samples.jsonl")) : null;
        using var sites = observe ? new StreamWriter(Path.Combine(directory, "photosynthesis-sites.csv")) : null;
        sites?.WriteLine("sample_age,cell,layer,latitude_degrees,longitude_degrees,successful_gate_events_since_previous_sample");
        long siteEventsWritten = 0;
        long releaseStep = manager.SimulationStepCount;
        int total = request.durationSeconds * 2, interval = request.sampleSeconds * 2;
        long schedulerTicks = 0, telemetryTicks = 0, allocated = 0;
        long started = Stopwatch.GetTimestamp();
        int nextSample = 0;
        while (true)
        {
            int completed = (int)(manager.SimulationStepCount - releaseStep);
            if (completed == nextSample)
            {
                if (observe)
                {
                    long beforeTelemetry = Stopwatch.GetTimestamp();
                    telemetry.Write(rows, Seconds(beforeTelemetry - started), Seconds(schedulerTicks), Seconds(telemetryTicks));
                    foreach (var item in observer.PhotosynthesisSites)
                    {
                        int cell = item.Key / grid.MaximumLayerCount;
                        Vector3 direction = grid.SourceTopology.CellDirections[cell];
                        sites.WriteLine(FormattableString.Invariant(
                            $"{manager.SimulationTimeSeconds:R},{cell},{item.Key % grid.MaximumLayerCount},{Mathf.Asin(direction.y) * Mathf.Rad2Deg:R},{Mathf.Atan2(direction.z, direction.x) * Mathf.Rad2Deg:R},{item.Value}"));
                        siteEventsWritten += item.Value;
                    }
                    observer.PhotosynthesisSites.Clear();
                    sites.Flush();
                    telemetryTicks += Stopwatch.GetTimestamp() - beforeTelemetry;
                }
                nextSample = Math.Min(nextSample + interval, total);
            }
            if (completed == total) break;

            int count = Math.Min(run.chunkSteps, nextSample - completed);
            ThrowIfStopped(directory);
            long previousAllocation = GC.GetAllocatedBytesForCurrentThread();
            long before = Stopwatch.GetTimestamp();
            if (unrestricted) clock.RunExperimentFixedBatch(count);
            else clock.RunExperimentDemand(count);
            schedulerTicks += Stopwatch.GetTimestamp() - before;
            allocated += GC.GetAllocatedBytesForCurrentThread() - previousAllocation;
            long advanced = manager.SimulationStepCount - releaseStep - completed;
            Require(advanced > 0 && advanced <= count, $"FixedDemand advanced {advanced} of {count} steps.");
            if (advanced < count)
            {
                Require(!unrestricted && (request.pacing == "budgeted" || count > 100), "Unexpected scheduler truncation.");
                run.limitedBatches++;
            }
            yield return null;
        }
        run.discardedDemandSteps = (long)Math.Round((clock.AbandonedWallDemandSeconds - abandonedAtStart) / clock.FixedBiologicalStepSeconds);
        run.age = manager.SimulationTimeSeconds;
        run.steps = manager.SimulationStepCount - releaseStep;
        run.runtimeWallSeconds = Seconds(Stopwatch.GetTimestamp() - started);
        run.schedulerWallSeconds = Seconds(schedulerTicks);
        run.telemetryWallSeconds = Seconds(telemetryTicks);
        run.schedulerThreadAllocatedBytes = allocated;
        run.simulatedSecondsPerWallSecond = (run.age - EcologyFounderDelay) / run.runtimeWallSeconds;
        run.simulatedSecondsPerSchedulerSecond = (run.age - EcologyFounderDelay) / run.schedulerWallSeconds;
        Require(run.age == (EcologyFounderDelay + request.durationSeconds), "Failed ecology check: run.age");
        Require(resource.CompletedTransportTicks > 0, "Failed ecology check: resource.CompletedTransportTicks");
        Require(thermal.SurfaceTemperatureTickSequence > 0, "Failed ecology check: thermal.SurfaceTemperatureTickSequence");
        if (observe) Require(siteEventsWritten == (observer.PhotosynthesisByGate[0]), "Failed ecology check: siteEventsWritten");
    }

    private sealed class EcologySampler
    {
        private readonly GeodesicEcologyRunner world;
        private readonly GeodesicEcologyObserver observer;
        private readonly EcologyRun run;
        private readonly GeodesicOceanLayerGrid grid;
        private readonly GeodesicChemistryTelemetry chemistryTelemetry;
        private readonly GeodesicAtmosphericGas[] gases = (GeodesicAtmosphericGas[])Enum.GetValues(typeof(GeodesicAtmosphericGas));
        private readonly bool[] ventBottomNodes;
        private readonly bool[] occupied;
        private readonly EcologySample sample;
        private readonly int metabolismCount = GeodesicEcologyObserver.MetabolismCount;
        private readonly int locomotionCount, layerBuckets, deathCount;

        public EcologySampler(GeodesicEcologyRunner world, EcologyRun run, GeodesicEcologyObserver observer)
        {
            this.world = world;
            this.run = run;
            this.observer = observer;
            grid = world.resource.SourceGrid;
            chemistryTelemetry = world.planet.GetComponent<GeodesicChemistryTelemetry>();
            run.metabolisms = Enum.GetNames(typeof(MetabolismType));
            run.locomotions = Enum.GetNames(typeof(LocomotionType));
            run.deathCauses = Enum.GetNames(typeof(DeathCause));
            run.photosynthesisGates = Enum.GetNames(typeof(GeodesicBiologyRuntime.PhotosynthesisGate));
            run.oceanResources = Enum.GetNames(typeof(GeodesicOceanResource));
            run.atmosphericGases = Enum.GetNames(typeof(GeodesicAtmosphericGas));
            run.oceanLayers = grid.MaximumLayerCount;
            run.oceanCells = grid.OceanCellCount;
            run.gridCells = grid.CellCount;
            locomotionCount = run.locomotions.Length;
            layerBuckets = run.oceanLayers + 1;
            deathCount = run.deathCauses.Length;
            occupied = new bool[metabolismCount * grid.CellCount];
            ventBottomNodes = new bool[grid.NodeCapacity];
            for (int i = 0; i < world.resource.CompactOutletCount; i++)
            {
                if (!world.resource.TryGetVentInjectionHabitat(i, out var outlet, out int cell, out int layer)
                    || outlet.Habitat != GeodesicVentHabitat.Submarine) continue;
                int node = grid.GetNodeIndex(cell, layer);
                if (!ventBottomNodes[node]) run.submarineOutletCells++;
                ventBottomNodes[node] = true;
            }

            sample = new EcologySample
            {
                byMetabolism = new int[metabolismCount],
                byLocomotion = new int[locomotionCount],
                byMetabolismLocomotionLayer = new int[metabolismCount * locomotionCount * layerBuckets],
                occupiedOceanCells = new int[metabolismCount],
                hydrogenPhotoHabitatByLocomotion = new int[locomotionCount],
                hydrogenVentBottomByLocomotion = new int[locomotionCount],
                deathCausesByMetabolism = new int[metabolismCount * deathCount],
                finalTransitions = observer.FinalTransitions,
                habitatBlockedTransitions = new long[metabolismCount * metabolismCount],
                photosynthesisByGate = observer.PhotosynthesisByGate,
                locomotionTransitions = Read<long[]>(world.biology, "locomotionTransitions"),
                oceanInventory = new double[run.oceanResources.Length],
                atmosphereInventory = new double[gases.Length]
            };
        }

        public void Write(StreamWriter rows, double elapsed, double schedulerElapsed, double telemetryElapsed)
        {
            var biology = world.biology;
            var manager = world.manager;
            var packed = world.packed;
            sample.age = manager.SimulationTimeSeconds;
            sample.steps = manager.SimulationStepCount;
            sample.population = packed.Count;
            run.peakSampledPopulation = Math.Max(run.peakSampledPopulation, packed.Count);
            run.physicsStateSamples++;
            sample.runtimeWallSeconds = elapsed;
            sample.schedulerWallSeconds = schedulerElapsed;
            sample.telemetryWallSeconds = telemetryElapsed;
            sample.simulatedSecondsPerWallSecond = elapsed > 0d ? (sample.age - EcologyFounderDelay) / elapsed : 0d;
            sample.births = Read<long>(biology, "births");
            sample.deaths = Read<long>(biology, "deaths");
            sample.sulfurGateSuccesses = Read<long>(biology, "sulfurMutationsAllowed");
            sample.fermentationGateSuccesses = Read<long>(biology, "fermentationAllowed");
            sample.resourceTicks = world.resource.CompletedTransportTicks;
            sample.thermalTicks = world.thermal.SurfaceTemperatureTickSequence;
            sample.passiveHorizontalArrivals = observer.PassiveHorizontalArrivals;
            sample.passiveVerticalArrivals = observer.PassiveVerticalArrivals;
            sample.photosynthesisUnlocked = world.planet.PhotosynthesisUnlocked;
            sample.hydrogenAtVentBottom = sample.hydrogenOutsideOcean = 0;
            Array.Clear(occupied, 0, occupied.Length);
            Array.Clear(sample.byMetabolism, 0, sample.byMetabolism.Length);
            Array.Clear(sample.byLocomotion, 0, sample.byLocomotion.Length);
            Array.Clear(sample.byMetabolismLocomotionLayer, 0, sample.byMetabolismLocomotionLayer.Length);
            Array.Clear(sample.occupiedOceanCells, 0, sample.occupiedOceanCells.Length);
            Array.Clear(sample.hydrogenPhotoHabitatByLocomotion, 0, locomotionCount);
            Array.Clear(sample.hydrogenVentBottomByLocomotion, 0, locomotionCount);

            var sunDirection = biology.EcologySun(sample.age);
            for (int i = 0; i < packed.Count; i++)
            {
                int metabolism = (int)packed.Metabolism[i], locomotion = (int)packed.Locomotion[i];
                int cell = packed.GeodesicCellIndex[i], layer = packed.CurrentOceanLayerIndex[i];
                bool inOcean = grid.IsNodeActive(cell, layer);
                sample.byMetabolism[metabolism]++;
                sample.byLocomotion[locomotion]++;
                sample.byMetabolismLocomotionLayer[(metabolism * locomotionCount + locomotion) * layerBuckets
                    + (inOcean ? layer : run.oceanLayers)]++;
                if (inOcean)
                {
                    int occupiedIndex = metabolism * grid.CellCount + cell;
                    if (!occupied[occupiedIndex]) sample.occupiedOceanCells[metabolism]++;
                    occupied[occupiedIndex] = true;
                }
                if (packed.Metabolism[i] != MetabolismType.Hydrogenotrophy) continue;
                if (!inOcean)
                {
                    sample.hydrogenOutsideOcean++;
                    continue;
                }
                if (ventBottomNodes[grid.GetNodeIndex(cell, layer)])
                {
                    sample.hydrogenAtVentBottom++;
                    sample.hydrogenVentBottomByLocomotion[locomotion]++;
                }
                if (biology.IsEcologyPhotosynthesisHabitat(cell, layer, packed.Position[i], sunDirection))
                    sample.hydrogenPhotoHabitatByLocomotion[locomotion]++;
            }

            biology.CopyEcologyBlocks(sample.habitatBlockedTransitions);
            var deaths = manager.BuildTelemetrySnapshot();
            CopyDeaths(MetabolismType.SulfurChemosynthesis, deaths.ChemoDeathCauseCounts);
            CopyDeaths(MetabolismType.Hydrogenotrophy, deaths.HydrogenDeathCauseCounts);
            CopyDeaths(MetabolismType.Photosynthesis, deaths.PhotoDeathCauseCounts);
            CopyDeaths(MetabolismType.Saprotrophy, deaths.SaproDeathCauseCounts);
            CopyDeaths(MetabolismType.Predation, deaths.PredatorDeathCauseCounts);
            CopyDeaths(MetabolismType.Fermentation, deaths.FermentDeathCauseCounts);
            CopyDeaths(MetabolismType.Methanogenesis, deaths.MethanogenDeathCauseCounts);
            CopyDeaths(MetabolismType.Methanotrophy, deaths.MethanotrophDeathCauseCounts);

            sample.chemistryTelemetry = chemistryTelemetry.BuildCurrentRecord(sample.age, sample.oceanInventory);
            for (int i = 0; i < gases.Length; i++) sample.atmosphereInventory[i] = world.atmosphere.GetInventory(gases[i]);

            Require(manager.TotalPopulation == (packed.Count), "Failed ecology check: manager.TotalPopulation");
            var totals = manager.MetabolismCounts;
            Require(sample.byMetabolism[(int)MetabolismType.Hydrogenotrophy] == (totals.Hydrogenotrophy), "Failed ecology check: sample.byMetabolism[(int)MetabolismType.Hydrogenotrophy]");
            Require(sample.byMetabolism[(int)MetabolismType.Photosynthesis] == (totals.Photosynthesis), "Failed ecology check: sample.byMetabolism[(int)MetabolismType.Photosynthesis]");
            Require(sample.byMetabolism.Sum() == (packed.Count), "Failed ecology check: sample.byMetabolism.Sum()");
            Require(sample.byLocomotion.Sum() == (packed.Count), "Failed ecology check: sample.byLocomotion.Sum()");
            Require(sample.byMetabolismLocomotionLayer.Sum() == (packed.Count), "Failed ecology check: sample.byMetabolismLocomotionLayer.Sum()");
            Require(sample.deathCausesByMetabolism.Sum(value => (long)value) == (sample.deaths), "Failed ecology check: sample.deathCausesByMetabolism.Sum(value => (long)value)");
            Require(1000 + sample.births - sample.deaths == (packed.Count), "Failed ecology check: 1000 + sample.births - sample.deaths");
            Require(sample.population <= (30000), "Failed ecology check: sample.population");
            if (run.request.passiveOnly) Require(sample.byLocomotion[(int)LocomotionType.PassiveDrift] == (packed.Count), "Failed ecology check: sample.byLocomotion[(int)LocomotionType.PassiveDrift]");
            Require(sample.hydrogenPhotoHabitatByLocomotion.Sum() <= (sample.byMetabolism[(int)MetabolismType.Hydrogenotrophy]), "Failed ecology check: sample.hydrogenPhotoHabitatByLocomotion.Sum()");
            Require(sample.occupiedOceanCells.All(count => count <= grid.OceanCellCount), "Failed ecology check: sample.occupiedOceanCells.All(count => count <= grid.OceanCellCount)");
            Require(sample.oceanInventory.All(value => double.IsFinite(value) && value >= 0d), "Failed ecology check: sample.oceanInventory.All(value => double.IsFinite(value) && value >= 0d)");
            Require(sample.atmosphereInventory.All(value => double.IsFinite(value) && value >= 0d), "Failed ecology check: sample.atmosphereInventory.All(value => double.IsFinite(value) && value >= 0d)");
            rows.WriteLine(JsonUtility.ToJson(sample));
            rows.Flush();
        }

        private void CopyDeaths(MetabolismType metabolism, int[] counts) =>
            Array.Copy(counts, 0, sample.deathCausesByMetabolism, (int)metabolism * deathCount, deathCount);
    }

    private string[] EcologyProfileHashes()
    {
        string profiles = Path.Combine(EcologyPlayerStorage.DataPath, "StartupProfiles");
        IEnumerable<string> files = Directory.Exists(profiles)
            ? Directory.EnumerateFiles(profiles, "*", SearchOption.AllDirectories) : Array.Empty<string>();
        string last = startup.BenchmarkStartupSavePath;
        if (File.Exists(last)) files = files.Append(last);
        using var sha = SHA256.Create();
        return files.OrderBy(path => path, StringComparer.Ordinal).Select(path =>
            path + ":" + Convert.ToBase64String(sha.ComputeHash(File.ReadAllBytes(path)))).ToArray();
    }

    private static double Seconds(long ticks) => ticks / (double)Stopwatch.Frequency;
    private static void WriteEcologyJson(string directory, string name, object value) =>
        File.WriteAllText(Path.Combine(directory, name), JsonUtility.ToJson(value, true));
}

