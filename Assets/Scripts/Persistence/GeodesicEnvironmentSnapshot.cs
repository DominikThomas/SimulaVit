using System;
using static GeodesicArchive;

// In preflight f is null. The exact same schema checks shapes and values
// without writing to any component of the current world.
internal static class GeodesicEnvironmentSnapshot
{
    internal static void Transfer(GeodesicArchive a, PlanetGenerator planet, int cells, int nodes, double time)
    {
        GeodesicOceanResourceField.TransferSnapshot(a, planet?.GetComponent<GeodesicOceanResourceField>(), nodes, time);
        GeodesicAtmosphereField.TransferSnapshot(a, planet?.GetComponent<GeodesicAtmosphereField>());
        GeodesicAirSeaGasExchange.TransferSnapshot(a, planet?.GetComponent<GeodesicAirSeaGasExchange>());
        GeodesicOceanSuspendedField.TransferSnapshot(a, planet?.GetComponent<GeodesicOceanSuspendedField>(), nodes);
        GeodesicOceanSedimentField.TransferSnapshot(a, planet?.GetComponent<GeodesicOceanSedimentField>(), cells);
        GeodesicAbioticChemistry.TransferSnapshot(a, planet?.GetComponent<GeodesicAbioticChemistry>(), cells);
        GeodesicSurfaceTemperatureField.TransferSnapshot(a, planet?.GetComponent<GeodesicSurfaceTemperatureField>(), cells, time);
        GeodesicOceanTemperatureField.TransferSnapshot(a, planet?.GetComponent<GeodesicOceanTemperatureField>(), nodes);
    }
}

public sealed partial class GeodesicOceanResourceField
{
    internal static void TransferSnapshot(GeodesicArchive a, GeodesicOceanResourceField f, int nodes, double time)
    {
        a.Inventory(f?.concentrationsByResourceThenNode, ResourceCount * nodes);
        a.Block((f?.resourceMayHaveSpatialVariation).AsSpan(), ResourceCount);
        int limit = a.Value(f?.maximumTransportTicksPerFrame ?? 0);
        Require(limit >= 1 && limit <= 256, "Invalid transport catch-up limit.");
        var transportIntegrationCursorTime = a.Value(f?.transportIntegrationCursorTime ?? default);
        var completedTransportTicks = a.Value(f?.completedTransportTicks ?? default);
        var lastObservedSimulationTime = a.Value(f?.lastObservedSimulationTime ?? default);
        var unconsumedTransportRemainderSeconds = a.Value(f?.unconsumedTransportRemainderSeconds ?? default);

        Require(transportIntegrationCursorTime >= 0 && transportIntegrationCursorTime <= time + 1e-8
            && completedTransportTicks >= 0, "Invalid transport cursor.");
        if (!a.Applying) return;
        f.maximumTransportTicksPerFrame = limit;
        f.transportIntegrationCursorTime = transportIntegrationCursorTime;
        f.completedTransportTicks = completedTransportTicks;
        f.lastObservedSimulationTime = lastObservedSimulationTime;
        f.unconsumedTransportRemainderSeconds = unconsumedTransportRemainderSeconds;
        f.RecomputeDiagnostics();
        f.RefreshO2LayerMeans();
    }
}

public sealed partial class GeodesicAtmosphereField
{
    internal static void TransferSnapshot(GeodesicArchive a, GeodesicAtmosphereField f)
    {
        a.Inventory(f?.inventory, GasCount);
        a.Inventory(f?.cumulativeNetTransferToOcean, GasCount, signed: true);
        var completedExchangeTicks = a.Value(f?.completedExchangeTicks ?? default);
        if (!a.Applying) return;
        f.completedExchangeTicks = completedExchangeTicks;
    }
}

public sealed partial class GeodesicAirSeaGasExchange
{
    internal static void TransferSnapshot(GeodesicArchive a, GeodesicAirSeaGasExchange f)
    {
        a.Inventory(f?.equilibriumConcentrationPerBar, ExchangeGasCount);
        a.Inventory(f?.exchangeHalfLifeSeconds, ExchangeGasCount);
    }
}

public sealed partial class GeodesicOceanSuspendedField
{
    internal static void TransferSnapshot(GeodesicArchive a, GeodesicOceanSuspendedField f, int nodes)
    {
        a.Inventory(f?.inventories, SpeciesCount * nodes);
        a.Inventory(f?.produced, SpeciesCount);
        a.Inventory(f?.deposited, SpeciesCount);
        a.Inventory(f?.downward, SpeciesCount * LayerCount);
    }
}

public sealed partial class GeodesicOceanSedimentField
{
    internal static void TransferSnapshot(GeodesicArchive a, GeodesicOceanSedimentField f, int cells)
    {
        a.Inventory(f?.elementalSulfurS0ByCell, cells);
        a.Inventory(f?.oxidizedIronFe3ByCell, cells);
        a.Inventory(f?.ironSulphideFeSByCell, cells);
        if (!a.Applying) return;
        f.VisualRevision++;
    }
}

public sealed partial class GeodesicAbioticChemistry
{
    internal static void TransferSnapshot(GeodesicArchive a, GeodesicAbioticChemistry f, int cells)
    {
        bool hasSignal = a.Value(f?.recentOxidizedIronByCell != null);
        if (a.Applying) f.recentOxidizedIronByCell = hasSignal ? new float[cells] : null;
        if (hasSignal) a.Block((f?.recentOxidizedIronByCell).AsSpan(), cells);
        var chemistryTicks = a.Value(f?.chemistryTicks ?? default);
        var reactedH2 = a.Value(f?.reactedH2 ?? default);
        var reactedH2S = a.Value(f?.reactedH2S ?? default);
        var reactedFe2 = a.Value(f?.reactedFe2 ?? default);
        var consumedO2 = a.Value(f?.consumedO2 ?? default);
        var precipitatedS0 = a.Value(f?.precipitatedS0 ?? default);
        var precipitatedFe3 = a.Value(f?.precipitatedFe3 ?? default);
        var precipitatedFeS = a.Value(f?.precipitatedFeS ?? default);
        if (!a.Applying) return;
        f.chemistryTicks = chemistryTicks;
        f.reactedH2 = reactedH2;
        f.reactedH2S = reactedH2S;
        f.reactedFe2 = reactedFe2;
        f.consumedO2 = consumedO2;
        f.precipitatedS0 = precipitatedS0;
        f.precipitatedFe3 = precipitatedFe3;
        f.precipitatedFeS = precipitatedFeS;
    }
}

public sealed partial class GeodesicSurfaceTemperatureField
{
    internal float[] WorkingTemperatureStorage => workingTemperatureKelvinByCell;

    internal static void TransferSnapshot(GeodesicArchive a, GeodesicSurfaceTemperatureField f, int cells, double time)
    {
        // The ocean retains a reference to one of the two alternating buffers.
        // Save its phase separately below, without changing the thermal algorithm.
        a.Temperatures(f?.surfaceTemperatureKelvinByCell, cells);
        a.Temperatures(f?.targetTemperatureKelvinByCell, cells);
        int limit = a.Value(f?.maximumThermalTicksPerFrame ?? 0);
        Require(limit >= 1 && limit <= 512, "Invalid thermal catch-up limit.");
        var thermalIntegrationCursorTime = a.Value(f?.thermalIntegrationCursorTime ?? default);
        var surfaceTemperatureTickSequence = a.Value(f?.surfaceTemperatureTickSequence ?? default);
        var lastCompletedTemperatureTick = a.Value(f?.lastCompletedTemperatureTick ?? default);
        var lastObservedAuthoritativeSimulationTime = a.Value(f?.lastObservedAuthoritativeSimulationTime ?? default);
        var currentAuthoritativeSimulationTime = a.Value(f?.currentAuthoritativeSimulationTime ?? default);
        var unconsumedThermalRemainderSeconds = a.Value(f?.unconsumedThermalRemainderSeconds ?? default);
        var totalAuthoritativeSimulationSecondsReceived = a.Value(f?.totalAuthoritativeSimulationSecondsReceived ?? default);
        var totalSimulationSecondsConsumedByThermalTicks = a.Value(f?.totalSimulationSecondsConsumedByThermalTicks ?? default);
        var atmosphereTotalPressureBar = a.Value(f?.atmosphereTotalPressureBar ?? default);
        var pressureInertiaMultiplier = a.Value(f?.pressureInertiaMultiplier ?? default);
        var co2GreenhouseDeltaKelvin = a.Value(f?.co2GreenhouseDeltaKelvin ?? default);
        var ch4GreenhouseDeltaKelvin = a.Value(f?.ch4GreenhouseDeltaKelvin ?? default);
        var totalGreenhouseDeltaKelvin = a.Value(f?.totalGreenhouseDeltaKelvin ?? default);
        var effectiveClimateBaseTargetKelvin = a.Value(f?.effectiveClimateBaseTargetKelvin ?? default);
        var lastThermalTickRepresentativeSimulationTime = a.Value(f?.lastThermalTickRepresentativeSimulationTime ?? default);
        var lastThermalTickSolarPhase01 = a.Value(f?.lastThermalTickSolarPhase01 ?? default);
        var accumulatingSolarDayIndex = a.Value(f?.accumulatingSolarDayIndex ?? default);
        var accumulatingDayMinimumTemperatureKelvin = a.Value(f?.accumulatingDayMinimumTemperatureKelvin ?? default);
        var accumulatingDayMaximumTemperatureKelvin = a.Value(f?.accumulatingDayMaximumTemperatureKelvin ?? default);
        var accumulatingDayMeanSum = a.Value(f?.accumulatingDayMeanSum ?? default);
        var accumulatingDaySampleCount = a.Value(f?.accumulatingDaySampleCount ?? default);
        var lastCompletedSolarDayIndex = a.Value(f?.lastCompletedSolarDayIndex ?? default);
        var lastCompletedDayMinimumTemperatureKelvin = a.Value(f?.lastCompletedDayMinimumTemperatureKelvin ?? default);
        var lastCompletedDayMeanTemperatureKelvin = a.Value(f?.lastCompletedDayMeanTemperatureKelvin ?? default);
        var lastCompletedDayMaximumTemperatureKelvin = a.Value(f?.lastCompletedDayMaximumTemperatureKelvin ?? default);

        Require(thermalIntegrationCursorTime >= 0 && thermalIntegrationCursorTime <= time + 1e-8
            && surfaceTemperatureTickSequence >= 0, "Invalid thermal cursor.");
        if (!a.Applying) return;
        f.maximumThermalTicksPerFrame = limit;
        f.thermalIntegrationCursorTime = thermalIntegrationCursorTime;
        f.surfaceTemperatureTickSequence = surfaceTemperatureTickSequence;
        f.lastCompletedTemperatureTick = lastCompletedTemperatureTick;
        f.lastObservedAuthoritativeSimulationTime = lastObservedAuthoritativeSimulationTime;
        f.currentAuthoritativeSimulationTime = currentAuthoritativeSimulationTime;
        f.unconsumedThermalRemainderSeconds = unconsumedThermalRemainderSeconds;
        f.totalAuthoritativeSimulationSecondsReceived = totalAuthoritativeSimulationSecondsReceived;
        f.totalSimulationSecondsConsumedByThermalTicks = totalSimulationSecondsConsumedByThermalTicks;
        f.atmosphereTotalPressureBar = atmosphereTotalPressureBar;
        f.pressureInertiaMultiplier = pressureInertiaMultiplier;
        f.co2GreenhouseDeltaKelvin = co2GreenhouseDeltaKelvin;
        f.ch4GreenhouseDeltaKelvin = ch4GreenhouseDeltaKelvin;
        f.totalGreenhouseDeltaKelvin = totalGreenhouseDeltaKelvin;
        f.effectiveClimateBaseTargetKelvin = effectiveClimateBaseTargetKelvin;
        f.lastThermalTickRepresentativeSimulationTime = lastThermalTickRepresentativeSimulationTime;
        f.lastThermalTickSolarPhase01 = lastThermalTickSolarPhase01;
        f.accumulatingSolarDayIndex = accumulatingSolarDayIndex;
        f.accumulatingDayMinimumTemperatureKelvin = accumulatingDayMinimumTemperatureKelvin;
        f.accumulatingDayMaximumTemperatureKelvin = accumulatingDayMaximumTemperatureKelvin;
        f.accumulatingDayMeanSum = accumulatingDayMeanSum;
        f.accumulatingDaySampleCount = accumulatingDaySampleCount;
        f.lastCompletedSolarDayIndex = lastCompletedSolarDayIndex;
        f.lastCompletedDayMinimumTemperatureKelvin = lastCompletedDayMinimumTemperatureKelvin;
        f.lastCompletedDayMeanTemperatureKelvin = lastCompletedDayMeanTemperatureKelvin;
        f.lastCompletedDayMaximumTemperatureKelvin = lastCompletedDayMaximumTemperatureKelvin;
        f.UpdateDiagnostics();
    }
}

public sealed partial class GeodesicOceanTemperatureField
{
    internal static void TransferSnapshot(GeodesicArchive a, GeodesicOceanTemperatureField f, int nodes)
    {
        a.Temperatures(f?.subsurfaceTemperatureKelvinByNode, nodes);
        bool usesWorkingBuffer = a.Value(f != null &&
            ReferenceEquals(f.approximateSurfaceTemperatureByCell, f.surfaceField.WorkingTemperatureStorage));
        if (a.Applying && f.activeThermalModel == GeodesicThermalModel.ApproximateEcologicalProfiles)
            f.approximateSurfaceTemperatureByCell = usesWorkingBuffer
                ? f.surfaceField.WorkingTemperatureStorage : f.surfaceField.AuthoritativeTemperatureStorage;
        var lastProcessedSurfaceTickSequence = a.Value(f?.lastProcessedSurfaceTickSequence ?? default);
        var liveCompletedOceanTemperatureTick = a.Value(f?.liveCompletedOceanTemperatureTick ?? default);
        if (!a.Applying) return;
        f.lastProcessedSurfaceTickSequence = lastProcessedSurfaceTickSequence;
        f.liveCompletedOceanTemperatureTick = liveCompletedOceanTemperatureTick;
        f.RefreshInspectorSnapshot(true);
    }
}
