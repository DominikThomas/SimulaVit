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
    internal int ReactionDemandParallelMinimumCount { get; set; } = 1024;
    private NativeArray<ReactionDemandInput> reactionDemandInputs;
    private NativeArray<ReactionDemandResult> reactionDemandResults;
    private NativeArray<ReactionDemandHabitat> reactionDemandHabitats;

    private struct ReactionDemandHabitat
    {
        internal int Generation;
        internal bool HasVentCandidates, HasPhotosyntheticRecipe;
        internal bool HasHydrogenOxygenEfficiency, HasFermentationOxygenEfficiency;
        internal float BackgroundTemperature;
        internal float Oxygen, OrganicCarbon;
        internal float HydrogenOxygenEfficiency, FermentationOxygenEfficiency;
        internal double PhotosyntheticCo2Need;
    }

    private struct ReactionDemandInput
    {
        internal bool Active, UseBackgroundTemperature;
        internal int Node, Cell, Layer;
        internal MetabolismType Metabolism;
        internal float Temperature, Min, Max, Margin, OxygenEfficiency, Store;
    }

    private struct ReactionDemandResult
    {
        internal bool Prepared;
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
        [ReadOnly] internal NativeArray<ReactionDemandInput> Inputs;
        [ReadOnly] internal NativeArray<ReactionDemandHabitat> Habitats;
        [ReadOnly] internal NativeArray<float>.ReadOnly Energy;
        [WriteOnly] internal NativeArray<ReactionDemandResult> Results;
        internal ReactionDemandSettings Settings;

        public void Execute(int index)
        {
            var input = Inputs[index];
            if (!input.Active)
            {
                Results[index] = default;
                return;
            }

            var habitat = Habitats[input.Node];
            float temperature = input.UseBackgroundTemperature ? habitat.BackgroundTemperature : input.Temperature;
            input.OxygenEfficiency = input.Metabolism switch
            {
                MetabolismType.Hydrogenotrophy => habitat.HydrogenOxygenEfficiency,
                MetabolismType.Fermentation => habitat.FermentationOxygenEfficiency,
                _ => input.OxygenEfficiency
            };
            Results[index] = new ReactionDemandResult
            {
                Prepared = true,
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
        bool anySupported = false;
        using (RequestBuildInputStaging.Auto())
        {
            if (reactionDemandInputs.Length < count)
            {
                DisposeNative(ref reactionDemandInputs);
                DisposeNative(ref reactionDemandResults);
                int capacity = Mathf.NextPowerOfTwo(count);
                reactionDemandInputs = new NativeArray<ReactionDemandInput>(capacity, Allocator.Persistent,
                    NativeArrayOptions.UninitializedMemory);
                reactionDemandResults = new NativeArray<ReactionDemandResult>(capacity, Allocator.Persistent,
                    NativeArrayOptions.UninitializedMemory);
            }

            if (reactionDemandHabitats.Length != grid.NodeCapacity)
            {
                DisposeNative(ref reactionDemandHabitats);
                reactionDemandHabitats = new NativeArray<ReactionDemandHabitat>(grid.NodeCapacity, Allocator.Persistent);
            }

            for (int i = 0; i < count; i++)
            {
                int cell = state.GeodesicCellIndex[i], layer = state.CurrentOceanLayerIndex[i];
                var metabolism = state.Metabolism[i];
                if (!CanBuildDissolvedRequest(metabolism) || !grid.IsNodeActive(cell, layer))
                {
                    reactionDemandInputs[i] = default;
                    continue;
                }

                anySupported = true;
                int node = grid.GetNodeIndex(cell, layer);
                var habitat = reactionDemandHabitats[node];
                bool writeHabitat = habitat.Generation != generation;
                if (writeHabitat)
                {
                    // The preceding occupied-habitat pass has already populated the background.
                    habitat = new ReactionDemandHabitat
                    {
                        Generation = generation,
                        BackgroundTemperature = temperatureByNode[node],
                        Oxygen = oxygenByNode[node],
                        OrganicCarbon = organicCarbonByNode[node],
                        HasVentCandidates = experiencedTemperature != null
                            && experiencedTemperature.HasLocalInfluenceCandidates(cell, layer)
                    };
                }
                // Oxygen and inhibition settings are fixed for the pass. Use the same
                // managed calculation as the scalar path before sending the float to Burst.
                float oxygenEfficiency = 1f;
                switch (metabolism)
                {
                    case MetabolismType.Photosynthesis when !habitat.HasPhotosyntheticRecipe:
                        habitat.PhotosyntheticCo2Need = CalculatePhotosyntheticCo2Need(photoCo2, photoEnergy,
                            GetCachedPhotosyntheticLight(node, cell, layer));
                        habitat.HasPhotosyntheticRecipe = true;
                        writeHabitat = true;
                        break;
                    case MetabolismType.Hydrogenotrophy when !habitat.HasHydrogenOxygenEfficiency:
                        habitat.HydrogenOxygenEfficiency = GetRequestOxygenEfficiency(metabolism, habitat.Oxygen,
                            oxygenInhibition, oxygenComfort, oxygenStress, oxygenFloor);
                        habitat.HasHydrogenOxygenEfficiency = true;
                        writeHabitat = true;
                        break;
                    case MetabolismType.Fermentation when !habitat.HasFermentationOxygenEfficiency:
                        habitat.FermentationOxygenEfficiency = GetRequestOxygenEfficiency(metabolism, habitat.Oxygen,
                            oxygenInhibition, oxygenComfort, oxygenStress, oxygenFloor);
                        habitat.HasFermentationOxygenEfficiency = true;
                        writeHabitat = true;
                        break;
                    case MetabolismType.SulfurChemosynthesis:
                    case MetabolismType.Methanogenesis:
                        oxygenEfficiency = GetRequestOxygenEfficiency(metabolism, habitat.Oxygen,
                            oxygenInhibition, oxygenComfort, oxygenStress, oxygenFloor);
                        break;
                }
                if (writeHabitat) reactionDemandHabitats[node] = habitat;

                reactionDemandInputs[i] = new ReactionDemandInput
                {
                    Active = true,
                    Node = node,
                    Cell = cell,
                    Layer = layer,
                    Metabolism = metabolism,
                    UseBackgroundTemperature = !habitat.HasVentCandidates && GeodesicBiologyDiagnostics.FinitePosition(state.Position[i]),
                    Temperature = habitat.HasVentCandidates ? GetBiologicalTemperature(i, state) : float.NaN,
                    Min = state.OptimalTempMin[i],
                    Max = state.OptimalTempMax[i],
                    Margin = state.LethalTempMargin[i],
                    OxygenEfficiency = oxygenEfficiency,
                    Store = metabolism == MetabolismType.Fermentation ? 0f : state.OrganicCStore[i]
                };
            }
        }

        if (!anySupported) return false;
        JobHandle handle;
        using (RequestBuildJobSchedule.Auto())
            handle = new ReactionDemandJob
            {
                Inputs = reactionDemandInputs,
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
        DisposeNative(ref reactionDemandInputs);
        DisposeNative(ref reactionDemandResults);
        DisposeNative(ref reactionDemandHabitats);
    }

    private bool CanBuildDissolvedRequest(MetabolismType metabolism)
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
