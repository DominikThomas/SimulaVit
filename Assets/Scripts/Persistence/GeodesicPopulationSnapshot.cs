using System;
using System.Collections.Generic;
using UnityEngine;
using static GeodesicArchive;

public partial class ReplicatorPopulationState
{
    // Do not sync from companions. Their mirrors can be many ticks out of date.
    internal void TransferSlots(GeodesicArchive a, List<Replicator> agents, ReadOnlySpan<byte> layers)
    {
        int count = a.Value(Count);
        long highWater = a.Value(Replicator.LastDiagnosticId);
        Require(count >= 0 && count <= 1000000 && highWater >= count && highWater < long.MaxValue &&
            (a.Reading ? count <= a.Remaining / 400 : count == agents.Count),
            "Invalid geodesic population size or clock.");
        PreciseDeadlines = a.Value(PreciseDeadlines);
        if (a.Reading)
        {
            agents?.Clear();
            EnsureCapacity(count);
            Count = count;
            AdvanceStructuralVersion();
        }
        var ids = new HashSet<long>();
        for (int i = 0; i < count; i++)
        {
            var agent = a.Reading ? null : agents[i];
            long id = a.Value(agent?.DiagnosticId ?? 0L);
            var traits = a.Value(agent?.traits ?? default);
            float skill = a.Value(agent?.locomotionSkill ?? 0f);
            var cause = a.Value(agent?.lastDeathCauseCandidate ?? default);
            // Division reads the companion's original colour, independent of the HUD tint.
            var color = a.Value(agent?.color ?? default);
            Require(id > 0 && id <= highWater && ids.Add(id) && float.IsFinite(skill)
                && float.IsFinite(traits.surfaceMoveSpeedMultiplier), "Invalid or duplicate organism identity or trait.");
            if (a.Applying) agents.Add(new Replicator(id)
                { traits = traits, locomotionSkill = skill, lastDeathCauseCandidate = cause, color = color });
        }
        if (count > 0) TransferColumns(a);
        for (int i = 0; i < count; i++)
        {
            int cell = GeodesicCellIndex[i];
            Require((uint)cell < layers.Length && (uint)CurrentOceanLayerIndex[i] < layers[cell]
                && Alive[i] && (uint)Metabolism[i] <= (uint)MetabolismType.Methanotrophy
                && (uint)Locomotion[i] <= (uint)LocomotionType.Anchored
                && float.IsFinite(Position[i].sqrMagnitude) && float.IsFinite(Energy[i])
                && float.IsFinite(OrganicCStore[i]) && float.IsFinite(Age[i]) && float.IsFinite(MaxLifespan[i])
                && float.IsFinite(MovementSeed[i]) && float.IsFinite(PassiveDriftDirection[i].sqrMagnitude)
                && float.IsFinite(PassiveDriftTangent[i].sqrMagnitude) && float.IsFinite(PassiveVisualRadius[i])
                && float.IsFinite(ColdTemperatureExposureSeconds[i]) && float.IsFinite(HeatTemperatureExposureSeconds[i])
                && float.IsFinite(ActiveMovement[i].pendingSeconds) && float.IsFinite(ActiveMovement[i].senseCountdown)
                && float.IsFinite(OptimalTempMin[i]) && float.IsFinite(OptimalTempMax[i])
                && float.IsFinite(LethalTempMargin[i]) && float.IsFinite(BiomassTarget[i])
                && double.IsFinite(PrecisePassiveWanderDeadline[i]) && double.IsFinite(PrecisePassiveVerticalDeadline[i]),
                "Invalid living organism or ocean layer.");
            if (!a.Applying) continue;
            var agent = agents[i];
            Color original = agent.color;
            CopyHotStateToAgent(i, agent);
            agent.color = original;
            agent.movementSeed = MovementSeed[i];
            agent.metabolism = Metabolism[i];
            agent.locomotion = Locomotion[i];
            agent.optimalTempMin = OptimalTempMin[i];
            agent.optimalTempMax = OptimalTempMax[i];
            agent.lethalTempMargin = LethalTempMargin[i];
        }
        if (a.Applying) Replicator.LastDiagnosticId = highWater;
    }

    private void TransferColumns(GeodesicArchive a)
    {
        a.Block(Position, Count);
        a.Block(Rotation, Count);
        a.Block(CurrentDirection, Count);
        a.Block(MoveDirection, Count);
        a.Block(DesiredMoveDirection, Count);
        a.Block(Velocity.AsSpan(), Count);
        a.Block(Energy, Count);
        a.Block(Age, Count);
        a.Block(OrganicCStore, Count);
        a.Block(SpeedFactor.AsSpan(), Count);
        a.Block(AttackCooldown.AsSpan(), Count);
        a.Block(FearCooldown.AsSpan(), Count);
        a.Block(Alive.AsSpan(), Count);
        a.Block(GeodesicCellIndex, Count);
        a.Block(MaxLifespan, Count);
        a.Block(BiomassTarget, Count);
        a.Block(Metabolism, Count);
        a.Block(Locomotion, Count);
        a.Block(OptimalTempMin, Count);
        a.Block(OptimalTempMax, Count);
        a.Block(LethalTempMargin, Count);
        a.Block(ColdTemperatureExposureSeconds, Count);
        a.Block(HeatTemperatureExposureSeconds, Count);
        a.Block(CanReplicate, Count);
        a.Block(StarveCo2Seconds.AsSpan(), Count);
        a.Block(StarveH2sSeconds.AsSpan(), Count);
        a.Block(StarveH2Seconds.AsSpan(), Count);
        a.Block(StarveLightSeconds.AsSpan(), Count);
        a.Block(StarveOrganicCFoodSeconds.AsSpan(), Count);
        a.Block(StarveO2Seconds.AsSpan(), Count);
        a.Block(StarveCh4Seconds.AsSpan(), Count);
        a.Block(StarveStoredCSeconds.AsSpan(), Count);
        a.Block(O2ToxicSeconds.AsSpan(), Count);
        a.Block(O2ComfortMax.AsSpan(), Count);
        a.Block(O2StressMax.AsSpan(), Count);
        a.Block(LastHabitatValue.AsSpan(), Count);
        a.Block(TumbleProbability.AsSpan(), Count);
        a.Block(NextSenseTime.AsSpan(), Count);
        a.Block(MovementSeed, Count);
        a.Block(PassiveMovementSequence, Count);
        a.Block(PassiveDriftDirection, Count);
        a.Block(PassiveDriftTangent, Count);
        a.Block(PassiveWanderRate, Count);
        a.Block(PassiveTargetWanderRate, Count);
        a.Block(NextPassiveWanderUpdateTime, Count);
        a.Block(PrecisePassiveWanderDeadline, Count);
        a.Block(PrecisePassiveVerticalDeadline, Count);
        a.Block(PassiveWanderSequence, Count);
        a.Block(NextPassiveVerticalDriftTime, Count);
        a.Block(PassiveVisualRadius, Count);
        a.Block(ActiveMovement, Count);
        a.Block(Size.AsSpan(), Count);
        a.Block(VisualGrowth, Count);
        a.Block(Color, Count);
        a.Block(CurrentOceanLayerIndex, Count);
        a.Block(PreferredOceanLayerIndex, Count);
    }
}

public partial class ReplicatorManager
{
    // Scene controls used by geodesic reactions and steering but absent from
    // SimulationStartupBiologyConfig. Do not copy component or UI references.
    internal void TransferWorldControls(GeodesicArchive a)
    {
        a.Control(ref activeMovementMetabolismSuitabilityEnabled);
        a.Control(ref amoeboidMoveSpeedMultiplier);
        a.Control(ref amoeboidRunNoiseStrength);
        a.Control(ref amoeboidSenseInterval);
        a.Control(ref amoeboidSenseIntervalJitter);
        a.Control(ref amoeboidTurnAngleMax);
        a.Control(ref amoeboidTurnRate);
        a.Control(ref anaerobeO2ComfortMax);
        a.Control(ref anaerobeO2InhibitionAffectsFermentation);
        a.Control(ref anaerobeO2InhibitionAffectsHydrogenotrophy);
        a.Control(ref anaerobeO2InhibitionAffectsMethanogenesis);
        a.Control(ref anaerobeO2InhibitionAffectsSulfurChemosynthesis);
        a.Control(ref anaerobeO2InhibitionEnabled);
        a.Control(ref anaerobeO2MinEfficiencyFermentation);
        a.Control(ref anaerobeO2MinEfficiencyHydrogenotrophy);
        a.Control(ref anaerobeO2MinEfficiencyMethanogenesis);
        a.Control(ref anaerobeO2MinEfficiencySulfurChemosynthesis);
        a.Control(ref anaerobeO2StressMax);
        a.Control(ref baseTumbleProbability);
        a.Control(ref colorByEnergy);
        a.Control(ref dissolvedOrganicLeakSteerWeight);
        a.Control(ref enablePredators);
        a.Control(ref energyVisualMultiplier);
        a.Control(ref flagellumMoveSpeedMultiplier);
        a.Control(ref flagellumSenseInterval);
        a.Control(ref flagellumSenseIntervalJitter);
        a.Control(ref flagellumTurnAngleMax);
        a.Control(ref flagellumTurnRate);
        a.Control(ref geodesicLocomotion);
        a.Control(ref maxLifespan);
        a.Control(ref maxTumbleProbability);
        a.Control(ref minLifespan);
        a.Control(ref minTumbleProbability);
        a.Control(ref moveSpeed);
        a.Control(ref movementSuitabilityImprovementThreshold);
        a.Control(ref movementSuitabilityMemoryBlend);
        a.Control(ref movementSuitabilityWorseningThreshold);
        a.Control(ref movementTumbleChanceNeutral);
        a.Control(ref movementTumbleChanceWhenBetter);
        a.Control(ref movementTumbleChanceWhenWorse);
        a.Control(ref mutationGateMaxO2ForAnaerobes);
        a.Control(ref mutationGateMinCO2);
        a.Control(ref mutationGateMinH2);
        a.Control(ref mutationGateMinH2S);
        a.Control(ref mutationGateMinLight);
        a.Control(ref mutationGateMinOrganicC);
        a.Control(ref scentScoreSaturation);
        a.Control(ref steerFoodWeight);
        a.Control(ref steerGoodCO2);
        a.Control(ref steerGoodH2);
        a.Control(ref steerGoodH2S);
        a.Control(ref steerGoodO2);
        a.Control(ref steerGoodOrganicC);
        a.Control(ref steerTempWeight);
        a.Control(ref toxicProteolyticWasteSteerWeight);
        a.Control(ref tumbleDecreaseOnImproving);
        a.Control(ref tumbleIncreaseOnWorsening);
        a.Control(ref visualGrowthSettings);
        if (a.Applying) ApplyGeodesicRuntimeControls();
    }

    internal static void TransferPopulation(GeodesicArchive a, ReplicatorManager manager, ReadOnlySpan<byte> layers)
    {
        manager.TransferWorldControls(a);
        if (a.Checking)
        {
            using var staged = new ReplicatorPopulationState();
            staged.TransferSlots(a, null, layers);
            var schedule = new GeodesicFounderSpawnSchedule();
            a.Field(ref schedule);
            new GeodesicBiologyRuntime().TransferBiology(a, layers.Length);
            return;
        }

        Require(manager.isInitialized && manager.geodesicBiology != null,
            "Start a fixed-step geodesic simulation before saving.");
        manager.populationState.TransferSlots(a, manager.agents, layers);
        a.Field(ref manager.geodesicFounderSpawnSchedule);
        manager.geodesicBiology.TransferBiology(a, layers.Length);
        Require(manager.populationState.PreciseDeadlines == manager.UsesFixedGeodesicClock, "Inconsistent movement clock.");
        if (a.Applying) manager.UpdateMetabolismCounts();
    }
}

public sealed partial class GeodesicFounderEmergenceSchedule
{
    internal void Transfer(GeodesicArchive a)
    {
        NextEventTime = a.Value(NextEventTime);
        InitialEventsRemaining = a.Value(InitialEventsRemaining);
        a.Field(ref initialInterval);
        a.Field(ref ongoingInterval);
        a.Field(ref ongoing);
        a.RandomStream(ref random);
        Require(NextEventTime >= 0 && InitialEventsRemaining >= 0 && initialInterval > 0
            && ongoingInterval > 0 && random != null, "Invalid gradual founder schedule.");
    }
}

public sealed partial class GeodesicBiologyRuntime
{
    internal void TransferBiology(GeodesicArchive a, int cells)
    {
        a.Field(ref passiveMovementTime);
        a.Field(ref precisePassiveMovementTime);
        a.Field(ref passiveKinematicsAccumulator);
        a.Field(ref reactionAccumulator);
        Require(double.IsFinite(precisePassiveMovementTime) && float.IsFinite(passiveMovementTime)
            && float.IsFinite(passiveKinematicsAccumulator) && float.IsFinite(reactionAccumulator),
            "Invalid biological clock.");
        a.Field(ref births);
        a.Field(ref deaths);
        a.Field(ref fermentationAllowed);
        // The ten-second reporting window also seeds predation candidate selection.
        a.Field(ref biologySteps);
        a.Field(ref diagnosticElapsed);
        Require(diagnosticElapsed >= 0 && diagnosticElapsed < 10d && biologySteps >= 0, "Invalid biology sampling window.");
        a.Field(ref founderMinLife);
        a.Field(ref founderMaxLife);
        a.Field(ref founderBiomassTarget);
        a.Field(ref founderHydrogenTemperatureRange);
        a.Field(ref founderLethalMargin);
        a.Field(ref founderColor);
        a.Field(ref founderCO2Need);
        a.Field(ref founderH2Need);
        a.Field(ref pendingSaprotrophFounders);
        if (a.Value(saprotrophFounderSite.HasValue))
            saprotrophFounderSite = a.Value(saprotrophFounderSite.GetValueOrDefault());
        else saprotrophFounderSite = null;
        a.Field(ref pendingMethanogenFounders);
        a.Field(ref lastMethanogenFounderTransportTick);
        a.Field(ref requestedMethanotrophFounders);
        a.Field(ref pendingMethanotrophFounders);
        a.Field(ref methanotrophFounderSearchNode);
        a.Field(ref lastMethanotrophFounderTransportTick);
        a.Field(ref predatorFoundersRequested);
        a.Field(ref predatorFoundersPlaced);
        a.Field(ref predatorFounderCursor);
        a.RandomStream(ref reproductionRandom);
        a.RandomStream(ref temperatureMutationRandom);
        a.RandomStream(ref locomotionMutationRandom);
        a.RandomStream(ref metabolismMutationRandom);
        a.RandomStream(ref fermentationMutationRandom);
        a.RandomStream(ref methanogenesisMutationRandom);
        a.RandomStream(ref methanotrophyMutationRandom);
        a.RandomStream(ref methanotrophFounderRandom);
        a.RandomStream(ref photosynthesisMutationRandom);
        a.RandomStream(ref saprotrophyMutationRandom);
        a.RandomStream(ref predationCaptureRandom);
        a.RandomStream(ref predationMutationRandom);
        a.RandomStream(ref predationFounderRandom);
        a.RandomStream(ref founderPositionRandom);
        a.RandomStream(ref emergenceSelectionRandom);
        a.RandomStream(ref emergenceTraitsRandom);
        a.RandomStream(ref emergenceVisualRandom);
        Require(reproductionRandom != null && temperatureMutationRandom != null && locomotionMutationRandom != null,
            "Missing biological random stream.");

        if (a.Value(emergenceSchedule != null))
        {
            if (a.Reading) emergenceSchedule = new GeodesicFounderEmergenceSchedule();
            emergenceSchedule.Transfer(a);
            Require(emergenceSelectionRandom != null && emergenceTraitsRandom != null && emergenceVisualRandom != null,
                "Missing founder random stream.");
        }
        else if (a.Reading) emergenceSchedule = null;
        a.Field(ref nextCandidateRefresh);
        a.Field(ref emergencePlacementTime);
        a.Field(ref emergenceScheduledTime);
        a.Field(ref emergenceAttempts);
        a.Field(ref emergenceSuccesses);
        a.Field(ref emergenceRejectedCap);
        a.Field(ref emergenceRejectedHabitat);
        a.Field(ref emergenceFounderDeaths);
        a.Field(ref emergenceFounderBirths);
        a.Field(ref emergenceDescendantBirths);
        a.Field(ref emergenceCandidateRefreshes);
        a.Field(ref firstEmergenceTime);
        a.Field(ref firstEmergenceScheduledTime);
        a.Field(ref firstEmergenceNode);
        // Eligibility is sampled on a slower cadence than emergence. Recomputing
        // these weights at load changes the next outlet selected.
        int vents = a.Value(emergenceVents.Length);
        Require(vents >= 0 && vents <= cells && (a.Checking || vents == emergenceVents.Length),
            "Founder vent catalog changed.");
        for (int i = 0; i < vents; i++)
        {
            var candidate = a.Checking ? default : emergenceVents[i];
            int node = a.Value(candidate.outlet.SourceNode);
            Require(a.Checking || node == candidate.outlet.SourceNode, "Founder vent order changed.");
            a.Field(ref candidate.weight);
            a.Field(ref candidate.initialRetryTime);
            a.Field(ref candidate.initialPlacementFailures);
            Require(double.IsFinite(candidate.weight) && double.IsFinite(candidate.initialRetryTime)
                && candidate.initialPlacementFailures >= 0 && candidate.initialPlacementFailures <= 6,
                "Invalid founder eligibility cache.");
            if (a.Applying) emergenceVents[i] = candidate;
        }
        TransferPlacements(a, founderPlacementsBySystem, cells);
        TransferPlacements(a, founderPlacementsByOutlet, cells);
        TransferSet(a, livingDirectFounders);
        TransferSet(a, directFounderNodes);
    }

    private static void TransferPlacements(GeodesicArchive a, Dictionary<int, long> placements, int cells)
    {
        int count = a.Value(placements.Count);
        Require(count >= 0 && count <= cells && (a.Checking || count == placements.Count), "Invalid vent placement count.");
        if (!a.Reading)
        {
            foreach (var pair in placements) { a.Value(pair.Key); a.Value(pair.Value); }
            return;
        }
        for (int i = 0; i < count; i++)
        {
            int key = a.Value(0);
            long value = a.Value(0L);
            Require(value >= 0 && (a.Checking || placements.ContainsKey(key)), "Unknown founder outlet.");
            if (a.Applying) placements[key] = value;
        }
    }

    private static void TransferSet<T>(GeodesicArchive a, HashSet<T> set) where T : unmanaged
    {
        int count = a.Value(set.Count);
        Require(count >= 0 && count <= 1000000, "Invalid founder set.");
        if (!a.Reading) { foreach (T value in set) a.Value(value); return; }
        set.Clear();
        for (int i = 0; i < count; i++) Require(set.Add(a.Value(default(T))), "Duplicate founder entry.");
    }
}
