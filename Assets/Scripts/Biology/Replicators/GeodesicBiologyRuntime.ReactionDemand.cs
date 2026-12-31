using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Profiling;
using UnityEngine;

public sealed partial class GeodesicBiologyRuntime
{
    private static readonly ProfilerMarker RequestBuildInputStaging =
        new ProfilerMarker("GeodesicBiology.ReactionEvaluation.RequestBuild.InputStaging");
    private static readonly ProfilerMarker RequestBuildJobSchedule =
        new ProfilerMarker("GeodesicBiology.ReactionEvaluation.RequestBuild.JobSchedule");
    private static readonly ProfilerMarker RequestBuildJobComplete =
        new ProfilerMarker("GeodesicBiology.ReactionEvaluation.RequestBuild.JobComplete");

    internal static bool ReactionDemandBurstAvailable => BurstCompiler.IsEnabled;
    // Windows Mono can round the scalar sampler's float local before multiplying
    // by strength (unoptimized Player) or retain a wide intermediate (optimized
    // Editor). At x = 7/64 and strength = 3/4 the two results differ by one ULP.
    // Probe once on the managed side. Lifecycle keeps its existing wide semantics.
    private static readonly bool RoundDemandVentSmooth =
        GeodesicVentThermalModel.EvaluateBoundedInfluence(7f, 0f, 64f, .75f)
        != BiologicalTemperatures.Influence(7f, 0f, 64f, .75f, false);

    internal int ReactionDemandParallelMinimumCount { get; set; } = 1024;
    private NativeArray<ReactionDemandResult> reactionDemandResults;
    private NativeArray<ReactionDemandHabitat> reactionDemandHabitats;

    private struct ReactionDemandHabitat
    {
        internal int Generation, PreparedMetabolisms;
        internal float Oxygen, OrganicCarbon;
        internal float HydrogenOxygenEfficiency, FermentationOxygenEfficiency;
        internal float SulfurOxygenEfficiency, MethaneOxygenEfficiency;
        internal double PhotosyntheticCo2Need;
    }

    private struct ReactionDemandInput
    {
        internal int Node, Cell, Layer;
        internal MetabolismType Metabolism;
        internal float Min, Max, Margin, OxygenEfficiency, Store;
    }

    private struct ReactionDemandResult
    {
        internal bool Prepared, SampledInBurst;
        internal float OxygenEfficiency;
        internal Request Request;
    }

    private struct ReactionDemandSettings
    {
        internal float Scale, MaximumStore, DormancyFloor;
        internal float HydrogenCo2, HydrogenH2, HydrogenEnergy, HydrogenActivity;
        internal float SulfurCo2, SulfurH2S, SulfurEnergy, SulfurActivity;
        internal float FermentationNeed, FermentationStore;
        internal bool HasSaprotrophyRecipe;
        internal double SaprotrophyOxidized, SaprotrophyAssimilation, SaprotrophyOxygenYield;
        internal double Methane, MethaneAssimilation, MethanotrophyOxidized, MethanotrophyAssimilation;
    }

    private ReactionDemandSettings GetReactionDemandSettings(float dt, float hCo2, float hH2,
        float hEnergy, float hActivity, float sCo2, float sH2s, float sEnergy, float maximumStore) => new ReactionDemandSettings
    {
        Scale = dt / ReferenceTickSeconds,
        MaximumStore = maximumStore,
        DormancyFloor = temperatureSettings.DormancyFloor,
        HydrogenCo2 = hCo2, HydrogenH2 = hH2, HydrogenEnergy = hEnergy, HydrogenActivity = Mathf.Clamp01(hActivity),
        SulfurCo2 = sCo2, SulfurH2S = sH2s, SulfurEnergy = sEnergy, SulfurActivity = sulfurActivity,
        FermentationNeed = fermentationNeed, FermentationStore = fermentationNeed * fermentationAssimilation,
        HasSaprotrophyRecipe = HasSaprotrophyRecipe,
        SaprotrophyOxidized = saprotrophyOxidizedPerTick, SaprotrophyAssimilation = saprotrophyAssimilatedPerTick,
        SaprotrophyOxygenYield = saprotrophyOxygenYield,
        Methane = methanePerTick, MethaneAssimilation = methaneAssimilatedPerTick,
        MethanotrophyOxidized = methanotrophyOxidizedPerTick, MethanotrophyAssimilation = methanotrophyAssimilatedPerTick
    };

    [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Strict, FloatPrecision = FloatPrecision.High)]
    private struct ReactionDemandJob : IJobParallelFor
    {
        [ReadOnly] internal NativeArray<ThermalInput> Inputs;
        [ReadOnly] internal NativeArray<int> Cells, Layers;
        [ReadOnly] internal NativeArray<Vector3> Positions;
        [ReadOnly] internal NativeArray<byte> LayerCounts;
        [ReadOnly] internal NativeArray<MetabolismType> Metabolism;
        [ReadOnly] internal NativeArray<float> Min, Max, Margin, Store;
        internal BiologicalTemperatures Temperatures;
        internal bool NativeSampling;
        internal GeodesicBiologyAvailability Availability;
        [ReadOnly] internal NativeArray<ReactionDemandHabitat> Habitats;
        [ReadOnly] internal NativeArray<float>.ReadOnly Energy;
        [WriteOnly] internal NativeArray<ReactionDemandResult> Results;
        internal ReactionDemandSettings Settings;

        public void Execute(int index)
        {
            int cell = Cells[index], layer = Layers[index];
            var metabolism = Metabolism[index];
            if (!CanBuildDissolvedRequest(metabolism, Availability)
                || (uint)cell >= (uint)LayerCounts.Length || (uint)layer >= LayerCounts[cell])
            {
                Results[index] = default;
                return;
            }

            int node = cell * Temperatures.Stride + layer;
            var habitat = Habitats[node];
            float temperature = NativeSampling
                ? Temperatures.Sample(cell, layer, Positions[index], LayerCounts, index, Inputs)
                : Inputs[index].Temperature;
            var input = new ReactionDemandInput
            {
                Cell = cell, Layer = layer, Node = node, Metabolism = metabolism,
                Min = Min[index], Max = Max[index], Margin = Margin[index],
                Store = metabolism == MetabolismType.Fermentation ? 0f : Store[index]
            };
            input.OxygenEfficiency = metabolism switch
            {
                MetabolismType.Hydrogenotrophy => habitat.HydrogenOxygenEfficiency,
                MetabolismType.Fermentation => habitat.FermentationOxygenEfficiency,
                MetabolismType.SulfurChemosynthesis => habitat.SulfurOxygenEfficiency,
                MetabolismType.Methanogenesis => habitat.MethaneOxygenEfficiency,
                _ => 1f
            };
            bool sampledInBurst = NativeSampling;
            MarkManaged(ref sampledInBurst);
            Results[index] = new ReactionDemandResult
            {
                Prepared = true,
                SampledInBurst = sampledInBurst,
                OxygenEfficiency = input.OxygenEfficiency,
                Request = BuildDissolvedRequest(input, temperature, habitat, Settings,
                    RequestUsesEnergy(input.Metabolism) ? Energy[index] : 0f)
            };
        }
    }

    private bool PrepareReactionDemand(ReplicatorPopulationState state, in ReactionDemandSettings settings,
        bool oxygenInhibition, float oxygenComfort, float oxygenStress, float oxygenFloor, float photoCo2, float photoEnergy)
    {
        int count = state.Count;
        if (count < ReactionDemandParallelMinimumCount || !ReactionDemandBurstAvailable) return false;
        bool anySupported = false, nativeSampling;
        using (RequestBuildInputStaging.Auto())
        {
            if (reactionDemandResults.Length < count)
                ResizeLifecycleBuffer(ref reactionDemandResults, Mathf.NextPowerOfTwo(count));

            if (reactionDemandHabitats.Length != grid.NodeCapacity)
            {
                DisposeNative(ref reactionDemandHabitats);
                reactionDemandHabitats = new NativeArray<ReactionDemandHabitat>(grid.NodeCapacity, Allocator.Persistent);
            }

            var vents = PreparedOceanVents;
            nativeSampling = PrepareBiologicalTemperatures(vents, out var inverse);
            bool transformCandidates = biologicalTemperatures.UseStagedLocal;
            EnsureThermalInputs(!nativeSampling || transformCandidates ? count : 0);

            var cells = state.GeodesicCellIndex;
            var layers = state.CurrentOceanLayerIndex;
            var metabolisms = state.Metabolism;
            var habitats = reactionDemandHabitats.AsSpan();
            for (int i = 0; i < count; i++)
            {
                int cell = cells[i], layer = layers[i];
                var metabolism = metabolisms[i];
                if (!CanBuildDissolvedRequest(metabolism, availability) || !grid.IsNodeActive(cell, layer)) continue;

                anySupported = true;
                if (!nativeSampling)
                    lifecycleInputs[i] = new ThermalInput { Temperature = GetBiologicalTemperature(i, state) };
                else if (transformCandidates && vents.TryGetCandidateRange(cell, out _, out _))
                    lifecycleInputs[i] = new ThermalInput { Local = inverse.InverseTransformPoint(state.Position[i]) };

                // Light and oxygen recipes still depend on managed fields. Evaluate each
                // occupied node/metabolism once, in first encounter order.
                int node = grid.GetNodeIndex(cell, layer);
                ref var habitat = ref habitats[node];
                if (habitat.Generation != generation)
                {
                    habitat = new ReactionDemandHabitat
                    {
                        Generation = generation,
                        Oxygen = oxygenByNode[node],
                        OrganicCarbon = organicCarbonByNode[node]
                    };
                }
                int bit = 1 << (int)metabolism;
                if ((habitat.PreparedMetabolisms & bit) != 0) continue;
                habitat.PreparedMetabolisms |= bit;
                float efficiency = GetRequestOxygenEfficiency(metabolism, habitat.Oxygen,
                    oxygenInhibition, oxygenComfort, oxygenStress, oxygenFloor);
                switch (metabolism)
                {
                    case MetabolismType.Photosynthesis:
                        habitat.PhotosyntheticCo2Need = CalculatePhotosyntheticCo2Need(photoCo2, photoEnergy,
                            GetCachedPhotosyntheticLight(node, cell, layer));
                        break;
                    case MetabolismType.Hydrogenotrophy:
                        habitat.HydrogenOxygenEfficiency = efficiency;
                        break;
                    case MetabolismType.Fermentation:
                        habitat.FermentationOxygenEfficiency = efficiency;
                        break;
                    case MetabolismType.SulfurChemosynthesis:
                        habitat.SulfurOxygenEfficiency = efficiency;
                        break;
                    case MetabolismType.Methanogenesis:
                        habitat.MethaneOxygenEfficiency = efficiency;
                        break;
                }
            }
        }

        if (!anySupported) return false;
        var temperatures = biologicalTemperatures;
        temperatures.RoundVentSmooth = RoundDemandVentSmooth;
        JobHandle handle;
        using (RequestBuildJobSchedule.Auto())
            handle = new ReactionDemandJob
            {
                Inputs = lifecycleInputs, Temperatures = temperatures, NativeSampling = nativeSampling,
                Cells = state.NativeGeodesicCellIndex, Layers = state.NativeCurrentOceanLayerIndex,
                Positions = state.NativePosition, LayerCounts = passiveLayerCounts,
                Metabolism = state.NativeMetabolism, Availability = availability,
                Min = state.NativeOptimalTempMin, Max = state.NativeOptimalTempMax,
                Margin = state.NativeLethalTempMargin, Store = state.NativeOrganicCStore,
                Habitats = reactionDemandHabitats,
                Energy = state.ReadOnlyEnergy,
                Results = reactionDemandResults,
                Settings = settings
            }.Schedule(count, 64);
        using (RequestBuildJobComplete.Auto())
            handle.Complete();
        return true;
    }

    private void ReleaseReactionDemandStorage()
    {
        DisposeNative(ref reactionDemandResults);
        DisposeNative(ref reactionDemandHabitats);
    }

    private static bool CanBuildDissolvedRequest(MetabolismType metabolism, GeodesicBiologyAvailability availability)
    {
        switch (metabolism)
        {
            case MetabolismType.Hydrogenotrophy:
            case MetabolismType.SulfurChemosynthesis:
            case MetabolismType.Fermentation:
            case MetabolismType.Photosynthesis:
            case MetabolismType.Saprotrophy:
            case MetabolismType.Methanogenesis:
                return true;
            case MetabolismType.Methanotrophy:
                return availability.Allows(metabolism);
            default:
                return false;
        }
    }

    private static bool RequestUsesEnergy(MetabolismType metabolism) =>
        metabolism is MetabolismType.Photosynthesis or MetabolismType.Saprotrophy
            or MetabolismType.Methanogenesis or MetabolismType.Methanotrophy;

    private float GetRequestOxygenEfficiency(MetabolismType metabolism, float oxygen,
        bool hydrogenInhibition, float comfort, float stress, float hydrogenFloor)
    {
        switch (metabolism)
        {
            case MetabolismType.Hydrogenotrophy when hydrogenInhibition:
                return CalculateAnaerobeO2Efficiency(oxygen, comfort, stress, hydrogenFloor);
            case MetabolismType.SulfurChemosynthesis when sulfurO2Inhibition:
                return CalculateAnaerobeO2Efficiency(oxygen, comfort, stress, sulfurO2Floor);
            case MetabolismType.Fermentation when fermentationO2Inhibition:
                return CalculateAnaerobeO2Efficiency(oxygen, comfort, stress, fermentationO2Floor);
            case MetabolismType.Methanogenesis:
                return MethanogenesisOxygenEfficiency(oxygen);
            default:
                return 1f;
        }
    }

    private static Request BuildDissolvedRequest(in ReactionDemandInput input, float temperature,
        in ReactionDemandHabitat habitat, in ReactionDemandSettings settings, float energy)
    {
        float performance = CalculateTemperaturePerformance(temperature, input.Min, input.Max,
            input.Margin, settings.DormancyFloor);
        // Methanogenesis scales the already-promoted double extent in its recipe.
        float baseOxygen = input.Metabolism == MetabolismType.Methanogenesis ? 1f : input.OxygenEfficiency;
        var r = new Request
        {
            Cell = input.Cell, Layer = input.Layer, Node = input.Node, Metabolism = input.Metabolism,
            Supported = true, Temperature = temperature, TemperaturePerformance = performance,
            Desired = Math.Max(0, settings.Scale * performance * baseOxygen)
        };
        switch (r.Metabolism)
        {
            case MetabolismType.Hydrogenotrophy:
                r.A = GeodesicOceanResource.CO2;
                r.B = GeodesicOceanResource.H2;
                r.NeedA = r.StorePerExtent = settings.HydrogenCo2;
                r.NeedB = settings.HydrogenH2;
                r.EnergyPerExtent = settings.HydrogenEnergy;
                r.Desired = GeodesicHydrogenotrophyBalance.LimitExtent(r.Desired * settings.HydrogenActivity,
                    r.NeedA, r.NeedB, input.Store, settings.MaximumStore);
                break;
            case MetabolismType.SulfurChemosynthesis:
                r.A = GeodesicOceanResource.CO2;
                r.B = GeodesicOceanResource.H2S;
                r.NeedA = r.StorePerExtent = settings.SulfurCo2;
                r.NeedB = settings.SulfurH2S;
                r.EnergyPerExtent = settings.SulfurEnergy;
                r.SulfurProduct = true;
                r.Desired = GeodesicHydrogenotrophyBalance.LimitExtent(r.Desired * settings.SulfurActivity,
                    r.NeedA, r.NeedB, input.Store, settings.MaximumStore);
                break;
            case MetabolismType.Fermentation:
                r.A = r.B = GeodesicOceanResource.OrganicC;
                r.Product = GeodesicOceanResource.CO2;
                r.NeedA = settings.FermentationNeed;
                r.StorePerExtent = settings.FermentationStore;
                r.Desired = GeodesicFermentationBalance.LimitExtent(r.Desired, r.NeedA);
                break;
            case MetabolismType.Photosynthesis:
                r.A = r.B = GeodesicOceanResource.CO2;
                r.Product = GeodesicOceanResource.O2;
                r.NeedA = habitat.PhotosyntheticCo2Need;
                r.Desired = LimitPhotosyntheticExtent(r.Desired, r.NeedA, input.Store, settings.MaximumStore, energy);
                break;
            case MetabolismType.Saprotrophy:
                r.A = GeodesicOceanResource.OrganicC;
                r.B = GeodesicOceanResource.O2;
                r.Product = GeodesicOceanResource.CO2;
                BuildSaprotrophyDemand(ref r, input.Store, settings.MaximumStore, energy, habitat.Oxygen,
                    habitat.OrganicCarbon, settings.HasSaprotrophyRecipe, settings.SaprotrophyOxidized,
                    settings.SaprotrophyAssimilation, settings.SaprotrophyOxygenYield);
                break;
            case MetabolismType.Methanogenesis:
                r.A = GeodesicOceanResource.CO2;
                r.B = GeodesicOceanResource.H2;
                r.Product = GeodesicOceanResource.CH4;
                BuildMethanogenesisDemand(ref r, input.Store, settings.MaximumStore, energy,
                    input.OxygenEfficiency, settings.Methane, settings.MethaneAssimilation);
                break;
            case MetabolismType.Methanotrophy:
                r.A = GeodesicOceanResource.CH4;
                r.B = GeodesicOceanResource.O2;
                r.Product = GeodesicOceanResource.CO2;
                BuildMethanotrophyDemand(ref r, input.Store, settings.MaximumStore, energy,
                    settings.MethanotrophyOxidized, settings.MethanotrophyAssimilation);
                break;
        }
        return r;
    }
}
