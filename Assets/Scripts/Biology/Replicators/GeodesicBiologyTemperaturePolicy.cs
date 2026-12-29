using UnityEngine;
using static LifecycleAttributionCounters.Counter;

public struct GeodesicBiologyTemperatureSettings
{
    public float DormancyFloor, ReplicationMinEfficiency;
    public bool DirectDamageEnabled;
    public float ExtremeColdKelvin, ExtremeHeatKelvin;
    public float StressMaintenanceMultiplier;
    public float ColdExposureDeathSeconds, HeatExposureDeathSeconds, ExposureRecoveryPerSecond;
    public float MutationChance, MutationScale;

    public static GeodesicBiologyTemperatureSettings Default => new GeodesicBiologyTemperatureSettings
    {
        DormancyFloor = 0.02f, ReplicationMinEfficiency = 0.15f, DirectDamageEnabled = true,
        ExtremeColdKelvin = 233.15f, ExtremeHeatKelvin = 423.15f,
        StressMaintenanceMultiplier = 1f, ColdExposureDeathSeconds = 120f,
        HeatExposureDeathSeconds = 60f, ExposureRecoveryPerSecond = 1f,
        MutationChance = 0.02f, MutationScale = 2f
    };
}

/// <summary>Individual thermal traits govern biology; vent distance is never an input.</summary>
public static class GeodesicBiologyTemperaturePolicy
{
    public enum SuitabilityBand { Suitable, Marginal, Unsuitable }

    public static bool CanReproduce(float performance, in GeodesicBiologyTemperatureSettings settings)
        => float.IsFinite(performance) && performance > 0f && performance >= Mathf.Clamp01(settings.ReplicationMinEfficiency);

    public static SuitabilityBand GetBand(float performance, in GeodesicBiologyTemperatureSettings settings)
    {
        if (!CanReproduce(performance, settings)) return SuitabilityBand.Unsuitable;
        return performance >= Mathf.Max(0.5f, Mathf.Clamp01(settings.ReplicationMinEfficiency))
            ? SuitabilityBand.Suitable : SuitabilityBand.Marginal;
    }

    public static float MaintenanceMultiplier(float performance, in GeodesicBiologyTemperatureSettings settings)
        => MaintenanceMultiplier(performance, Mathf.Max(0f, settings.StressMaintenanceMultiplier));

    internal static float MaintenanceMultiplier(float performance, float nonnegativeStressMultiplier)
        => 1f + (1f - Mathf.Clamp01(performance)) * nonnegativeStressMultiplier;

    public static bool IsDormant(float performance, in GeodesicBiologyTemperatureSettings settings)
        => performance <= Mathf.Max(0.05f, Mathf.Clamp01(settings.DormancyFloor) + 0.01f);

    public static DeathCause AdvanceExposure(float temperature, float optimumMin, float optimumMax, float margin,
        float dt, in GeodesicBiologyTemperatureSettings settings, ref float coldExposure, ref float heatExposure)
    {
        if (!settings.DirectDamageEnabled)
        {
            coldExposure = heatExposure = 0f;
            return DeathCause.Unknown;
        }
        if (!(dt > 0f) || !float.IsFinite(temperature) || !float.IsFinite(optimumMin)
            || !float.IsFinite(optimumMax) || !float.IsFinite(margin) || margin <= 0f || optimumMax < optimumMin)
            return DeathCause.Unknown;

        // Stress begins outside this individual's zero-performance edges. The legacy
        // broad extreme settings anchor full severity, rather than causing instant death.
        float coldEdge = optimumMin - margin;
        float heatEdge = optimumMax + margin;
        // A nonpositive severity always takes the existing recovery branch. Evaluate
        // the corresponding extreme and division only outside the tolerance edge.
        float coldSeverity = 0f, heatSeverity = 0f;
        if (temperature < coldEdge && settings.ColdExposureDeathSeconds > 0f)
        {
            float coldExtreme = settings.ExtremeColdKelvin > 0f ? Mathf.Min(coldEdge, settings.ExtremeColdKelvin) : optimumMin - 2f * margin;
            coldSeverity = Mathf.Clamp01((coldEdge - temperature) / Mathf.Max(0.0001f, coldEdge - coldExtreme));
        }
        if (temperature > heatEdge && settings.HeatExposureDeathSeconds > 0f)
        {
            float heatExtreme = settings.ExtremeHeatKelvin > 0f ? Mathf.Max(heatEdge, settings.ExtremeHeatKelvin) : optimumMax + 2f * margin;
            heatSeverity = Mathf.Clamp01((temperature - heatEdge) / Mathf.Max(0.0001f, heatExtreme - heatEdge));
        }
        float recovery = Mathf.Max(0f, settings.ExposureRecoveryPerSecond) * dt;
        coldExposure = settings.ColdExposureDeathSeconds > 0f
            ? (coldSeverity > 0f ? Mathf.Max(0f, coldExposure) + coldSeverity * dt : Mathf.Max(0f, coldExposure - recovery)) : 0f;
        heatExposure = settings.HeatExposureDeathSeconds > 0f
            ? (heatSeverity > 0f ? Mathf.Max(0f, heatExposure) + heatSeverity * dt : Mathf.Max(0f, heatExposure - recovery)) : 0f;
        if (settings.ColdExposureDeathSeconds > 0f && coldExposure >= settings.ColdExposureDeathSeconds) return DeathCause.TemperatureTooLow;
        if (settings.HeatExposureDeathSeconds > 0f && heatExposure >= settings.HeatExposureDeathSeconds) return DeathCause.TemperatureTooHigh;
        return DeathCause.Unknown;
    }

    internal readonly struct LifecycleSettings
    {
        internal readonly float DormancyFloor, ReplicationThreshold;
        internal readonly bool DirectDamageEnabled, AdvanceTimers, ColdEnabled, HeatEnabled;
        internal readonly float ExtremeColdKelvin, ExtremeHeatKelvin, ColdDeathSeconds, HeatDeathSeconds;
        internal readonly float DeltaTime, Recovery;

        internal LifecycleSettings(in GeodesicBiologyTemperatureSettings settings, float dt)
        {
            DormancyFloor = Mathf.Clamp01(settings.DormancyFloor);
            ReplicationThreshold = Mathf.Clamp01(settings.ReplicationMinEfficiency);
            DirectDamageEnabled = settings.DirectDamageEnabled;
            AdvanceTimers = dt > 0f;
            ColdDeathSeconds = settings.ColdExposureDeathSeconds;
            HeatDeathSeconds = settings.HeatExposureDeathSeconds;
            ColdEnabled = ColdDeathSeconds > 0f;
            HeatEnabled = HeatDeathSeconds > 0f;
            ExtremeColdKelvin = settings.ExtremeColdKelvin;
            ExtremeHeatKelvin = settings.ExtremeHeatKelvin;
            DeltaTime = dt;
            Recovery = DirectDamageEnabled && AdvanceTimers
                ? Mathf.Max(0f, settings.ExposureRecoveryPerSecond) * dt : 0f;
        }
    }

    internal readonly struct LifecycleResult
    {
        internal readonly float Performance, ColdExposure, HeatExposure;
        internal readonly bool CanReproduce, WriteExposure;
        internal readonly DeathCause ExposureCause;

        internal LifecycleResult(float performance, bool canReproduce, float coldExposure, float heatExposure,
            bool writeExposure, DeathCause exposureCause = DeathCause.Unknown)
        {
            Performance = performance;
            CanReproduce = canReproduce;
            ColdExposure = coldExposure;
            HeatExposure = heatExposure;
            WriteExposure = writeExposure;
            ExposureCause = exposureCause;
        }
    }

    internal static LifecycleResult EvaluateLifecycle(float temperature, float optimumMin, float optimumMax,
        float margin, float coldExposure, float heatExposure, in LifecycleSettings settings,
        LifecycleAttributionCounters attribution = null)
    {
        var result = EvaluateLifecycleKernel(temperature, optimumMin, optimumMax, margin, coldExposure,
            heatExposure, settings, attribution != null, out uint observations);
        if (attribution != null)
        {
            for (int i = (int)Optimal; i <= (int)InvalidTimers; i++)
                if ((observations & (1u << i)) != 0) attribution.Record((LifecycleAttributionCounters.Counter)i);
        }
        return result;
    }

    private static void Record(ref uint observations, LifecycleAttributionCounters.Counter counter) =>
        observations |= 1u << (int)counter;

    internal static LifecycleResult EvaluateLifecycleKernel(float temperature, float optimumMin, float optimumMax,
        float margin, float coldExposure, float heatExposure, in LifecycleSettings settings,
        bool collectObservations, out uint observations)
    {
        observations = 0;
        bool valid = float.IsFinite(temperature) && float.IsFinite(optimumMin) && float.IsFinite(optimumMax)
            && float.IsFinite(margin) && margin > 0f && optimumMax >= optimumMin;
        float performance = 0f;
        if (valid)
        {
            if (temperature >= optimumMin && temperature <= optimumMax)
            {
                performance = 1f;
                if (collectObservations) Record(ref observations, Optimal);
            }
            else
            {
                bool belowOptimum = temperature < optimumMin;
                float distance = belowOptimum ? optimumMin - temperature : temperature - optimumMax;
                float shoulder = Mathf.Clamp01(1f - distance / margin);
                performance = shoulder > 0f ? Mathf.Max(shoulder, settings.DormancyFloor) : 0f;
                if (collectObservations) Record(ref observations, belowOptimum ? BelowOptimum : AboveOptimum);
            }
        }
        else if (collectObservations) Record(ref observations, InvalidThermalInputs);
        bool canReproduce = float.IsFinite(performance) && performance > 0f && performance >= settings.ReplicationThreshold;

        // Damage disabled clears timers even on invalid inputs. With damage enabled, an
        // invalid duration suppresses timer updates but leaves temperature performance intact.
        if (!settings.DirectDamageEnabled)
        {
            if (collectObservations) Record(ref observations, DamageDisabled);
            return new LifecycleResult(performance, canReproduce, 0f, 0f, true);
        }
        if (collectObservations)
        {
            if (!settings.AdvanceTimers) Record(ref observations, InvalidDuration);
            if (!settings.ColdEnabled) Record(ref observations, ColdTimerDisabled);
            if (!settings.HeatEnabled) Record(ref observations, HeatTimerDisabled);
            if (!float.IsFinite(coldExposure) || !float.IsFinite(heatExposure)) Record(ref observations, InvalidTimers);
        }
        if (!valid || !settings.AdvanceTimers)
            return new LifecycleResult(performance, canReproduce, coldExposure, heatExposure, false);

        // Keep the exposure edges distinct from the division used for performance.
        float coldEdge = optimumMin - margin;
        float heatEdge = optimumMax + margin;
        float coldSeverity = 0f, heatSeverity = 0f;
        if (temperature < coldEdge && settings.ColdEnabled)
        {
            float extreme = settings.ExtremeColdKelvin > 0f ? Mathf.Min(coldEdge, settings.ExtremeColdKelvin) : optimumMin - 2f * margin;
            coldSeverity = Mathf.Clamp01((coldEdge - temperature) / Mathf.Max(0.0001f, coldEdge - extreme));
        }
        if (temperature > heatEdge && settings.HeatEnabled)
        {
            float extreme = settings.ExtremeHeatKelvin > 0f ? Mathf.Max(heatEdge, settings.ExtremeHeatKelvin) : optimumMax + 2f * margin;
            heatSeverity = Mathf.Clamp01((temperature - heatEdge) / Mathf.Max(0.0001f, extreme - heatEdge));
        }
        if (collectObservations)
        {
            if (coldSeverity > 0f) Record(ref observations, ColdStress);
            if (heatSeverity > 0f) Record(ref observations, HeatStress);
            if (settings.Recovery > 0f &&
                ((settings.ColdEnabled && !(coldSeverity > 0f) && coldExposure > 0f) ||
                 (settings.HeatEnabled && !(heatSeverity > 0f) && heatExposure > 0f)))
                Record(ref observations, Recovery);
        }
        coldExposure = settings.ColdEnabled
            ? (coldSeverity > 0f ? Mathf.Max(0f, coldExposure) + coldSeverity * settings.DeltaTime
                : Mathf.Max(0f, coldExposure - settings.Recovery)) : 0f;
        heatExposure = settings.HeatEnabled
            ? (heatSeverity > 0f ? Mathf.Max(0f, heatExposure) + heatSeverity * settings.DeltaTime
                : Mathf.Max(0f, heatExposure - settings.Recovery)) : 0f;
        DeathCause cause = DeathCause.Unknown;
        if (settings.ColdEnabled && coldExposure >= settings.ColdDeathSeconds) cause = DeathCause.TemperatureTooLow;
        else if (settings.HeatEnabled && heatExposure >= settings.HeatDeathSeconds) cause = DeathCause.TemperatureTooHigh;
        return new LifecycleResult(performance, canReproduce, coldExposure, heatExposure, true, cause);
    }

    public static void MutateInheritedTraits(Replicator child, System.Random random, in GeodesicBiologyTemperatureSettings settings)
    {
        // A separate deterministic stream keeps trait mutation out of movement and
        // reproduction's random decisions. Damage/exposure is not inherited.
        float chance = Mathf.Clamp01(settings.MutationChance), scale = Mathf.Abs(settings.MutationScale);
        bool bandMutated = false;
        if (random.NextDouble() < chance) { child.optimalTempMin += SignedMutation(random, scale); bandMutated = true; }
        if (random.NextDouble() < chance) { child.optimalTempMax += SignedMutation(random, scale); bandMutated = true; }
        if (bandMutated)
        {
            float minimum = Mathf.Min(child.optimalTempMin, child.optimalTempMax);
            float maximum = Mathf.Max(child.optimalTempMin, child.optimalTempMax);
            float center = Mathf.Clamp((minimum + maximum) * 0.5f, 151f, 499f);
            float halfWidth = Mathf.Max(1f, (maximum - minimum) * 0.5f);
            child.optimalTempMin = Mathf.Clamp(center - halfWidth, 150f, 498f);
            child.optimalTempMax = Mathf.Clamp(center + halfWidth, child.optimalTempMin + 2f, 500f);
        }
        if (random.NextDouble() < chance) child.lethalTempMargin += SignedMutation(random, scale);
        child.lethalTempMargin = Mathf.Max(1f, child.lethalTempMargin);
    }

    private static float SignedMutation(System.Random random, float scale) => ((float)random.NextDouble() * 2f - 1f) * scale;
}
