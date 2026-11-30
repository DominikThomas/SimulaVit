using System;
using NUnit.Framework;

public sealed class GeodesicLifecycleThermalExecutionTests
{
    [TestCase(MetabolismType.SulfurChemosynthesis, 333.15f, 393.15f)]
    [TestCase(MetabolismType.Hydrogenotrophy, 293.15f, 343.15f)]
    [TestCase(MetabolismType.Photosynthesis, 283.15f, 313.15f)]
    [TestCase(MetabolismType.Saprotrophy, 278.15f, 308.15f)]
    [TestCase(MetabolismType.Predation, 283.15f, 323.15f)]
    [TestCase(MetabolismType.Fermentation, 285.15f, 330.15f)]
    [TestCase(MetabolismType.Methanogenesis, 305.15f, 355.15f)]
    [TestCase(MetabolismType.Methanotrophy, 280.15f, 320.15f)]
    public void MatchesMetabolismBandsAndInheritedTraitVariants(MetabolismType metabolism, float min, float max)
    {
        var settings = GeodesicBiologyTemperatureSettings.Default;
        foreach (var (minimum, maximum, margin) in new[] { (min, max, 20f), (min - .731f, max + 1.381f, 17.793f) })
        {
            foreach (float edge in new[] { minimum - margin, minimum, maximum, maximum + margin })
            {
                for (int neighbor = -1; neighbor <= 1; neighbor++)
                    AssertParity(AdjacentPositiveFloat(edge, neighbor), minimum, maximum, margin, .025f, settings,
                        .015f, .01f, metabolism.ToString());
            }
            AssertParity(100f, minimum, maximum, margin, .025f, settings, 119.975f, 0f);
            AssertParity(600f, minimum, maximum, margin, .025f, settings, 0f, 59.975f);
        }
    }

    [Test]
    public void ReadinessThresholdAndDormancyFloorPreserveExactComparisons()
    {
        var settings = GeodesicBiologyTemperatureSettings.Default;
        for (int neighbor = -1; neighbor <= 1; neighbor++)
        {
            settings.ReplicationMinEfficiency = AdjacentPositiveFloat(.75f, neighbor);
            Assert.That(AssertParity(285f, 290f, 310f, 20f, .25f, settings, 0f, 0f).CanReproduce,
                Is.EqualTo(neighbor <= 0));
        }
        settings.DormancyFloor = .1f;
        settings.ReplicationMinEfficiency = .1f;
        Assert.That(AssertParity(271f, 290f, 310f, 20f, .25f, settings, 0f, 0f).Performance, Is.EqualTo(.1f));
        Assert.That(AssertParity(270f, 290f, 310f, 20f, .25f, settings, 0f, 0f).Performance, Is.Zero);
        foreach (float threshold in new[] { -1f, 2f, float.NaN, float.NegativeInfinity, float.PositiveInfinity })
        {
            settings.ReplicationMinEfficiency = threshold;
            AssertParity(285f, 290f, 310f, 20f, .25f, settings, 0f, 0f);
        }
    }

    [Test]
    public void ExposureReachesExactThresholdsAndPrefersColdWhenBothQualify()
    {
        var settings = GeodesicBiologyTemperatureSettings.Default;
        settings.ColdExposureDeathSeconds = settings.HeatExposureDeathSeconds = 1f;
        settings.ExtremeColdKelvin = settings.ExtremeHeatKelvin = 0f;
        Assert.That(AssertParity(250f, 290f, 310f, 20f, .25f, settings, .75f, 0f).ExposureCause,
            Is.EqualTo(DeathCause.TemperatureTooLow));
        Assert.That(AssertParity(350f, 290f, 310f, 20f, .25f, settings, 0f, .75f).ExposureCause,
            Is.EqualTo(DeathCause.TemperatureTooHigh));
        Assert.That(AssertParity(300f, 290f, 310f, 20f, .25f, settings, 1.25f, 1.25f).ExposureCause,
            Is.EqualTo(DeathCause.TemperatureTooLow));
        Assert.That(AssertParity(300f, 290f, 310f, 20f, .25f, settings, 1.249f, 1.249f).ExposureCause,
            Is.EqualTo(DeathCause.Unknown));
        settings.ColdExposureDeathSeconds = 0f;
        settings.HeatExposureDeathSeconds = float.NaN;
        var disabled = AssertParity(100f, 290f, 310f, 20f, .25f, settings, 3f, 3f);
        Assert.That(disabled.ColdExposure, Is.Zero);
        Assert.That(disabled.HeatExposure, Is.Zero);
    }

    [Test]
    public void MatchesInvalidInputsAndUnusualFloatSettings()
    {
        var settings = GeodesicBiologyTemperatureSettings.Default;
        foreach (float dt in new[] { .03333333f, float.Epsilon, 0f, -0f, -1f, float.NaN, float.NegativeInfinity, float.PositiveInfinity })
        {
            var result = AssertParity(300f, 290f, 310f, 20f, dt, settings, -0f, -2f);
            Assert.That(result.WriteExposure, Is.EqualTo(dt > 0f));
            Assert.That(result.CanReproduce, Is.True);
            AssertParity(200f, 290f, 310f, 20f, dt, settings, float.NaN, float.PositiveInfinity);
        }
        foreach (float input in new[] { float.NaN, float.NegativeInfinity, float.PositiveInfinity })
        {
            AssertParity(input, 290f, 310f, 20f, .25f, settings, -0f, 2f);
            AssertParity(300f, input, 310f, 20f, .25f, settings, -0f, 2f);
            AssertParity(300f, 290f, input, 20f, .25f, settings, -0f, 2f);
            AssertParity(300f, 290f, 310f, input, .25f, settings, -0f, 2f);
        }
        AssertParity(300f, 310f, 290f, 20f, .25f, settings, 1f, 2f);
        AssertParity(300f, 300f, 300f, 20f, .25f, settings, 1f, 2f);
        AssertParity(300f, 290f, 310f, -1f, .25f, settings, 1f, 2f);
        AssertParity(300f, 290f, 310f, 0f, .25f, settings, 1f, 2f);
        AssertParity(300f, 290f, 310f, float.Epsilon, .25f, settings, 1f, 2f);
        settings.DormancyFloor = float.NaN;
        settings.ExposureRecoveryPerSecond = -0f;
        AssertParity(285f, 290f, 310f, 20f, .25f, settings, -0f, 0f);
        AssertParity(300f, 290f, 310f, 20f, float.PositiveInfinity, settings, -0f, 1f);
        settings.ExposureRecoveryPerSecond = float.NaN;
        AssertParity(300f, 290f, 310f, 20f, .25f, settings, 1f, 2f);
        settings.DirectDamageEnabled = false;
        var disabled = AssertParity(float.NaN, 290f, 310f, 0f, float.NaN, settings, 3f, 4f);
        Assert.That(disabled.WriteExposure, Is.True);
        Assert.That(disabled.ColdExposure, Is.Zero);
        Assert.That(disabled.HeatExposure, Is.Zero);
    }

    [Test]
    public void RepeatedStressAndRecoveryRemainIdentical()
    {
        var settings = GeodesicBiologyTemperatureSettings.Default;
        float cold = -1f, heat = -0f;
        foreach (var (temperature, dt) in new[] { (240f, .125f), (230f, .25f), (300f, .1f),
            (440f, .05f), (400f, .3f), (300f, .1f), (300f, 1f) })
        {
            var result = AssertParity(temperature, 290f, 310f, 20f, dt, settings, cold, heat);
            cold = result.ColdExposure;
            heat = result.HeatExposure;
        }
        Assert.That(cold, Is.Zero);
        Assert.That(heat, Is.Zero);
    }

    private static GeodesicBiologyTemperaturePolicy.LifecycleResult AssertParity(float temperature, float min,
        float max, float margin, float dt, GeodesicBiologyTemperatureSettings settings, float cold, float heat,
        string context = null)
    {
        context = $"{context} T={temperature:R} [{min:R},{max:R}] margin={margin:R} dt={dt:R}";
        float performance = GeodesicBiologyRuntime.CalculateTemperaturePerformance(temperature, min, max, margin, settings.DormancyFloor);
        bool canReproduce = GeodesicBiologyTemperaturePolicy.CanReproduce(performance, settings);
        var prepared = new GeodesicBiologyTemperaturePolicy.LifecycleSettings(settings, dt);
        var actual = GeodesicBiologyTemperaturePolicy.EvaluateLifecycle(temperature, min, max, margin, cold, heat, prepared);
        var cause = GeodesicBiologyTemperaturePolicy.AdvanceExposure(temperature, min, max, margin, dt, settings, ref cold, ref heat);
        AssertFloat(actual.Performance, performance, $"performance {context}");
        AssertFloat(actual.ColdExposure, cold, $"cold {context}");
        AssertFloat(actual.HeatExposure, heat, $"heat {context}");
        Assert.That(actual.CanReproduce, Is.EqualTo(canReproduce), context);
        Assert.That(actual.ExposureCause, Is.EqualTo(cause), context);
        return actual;
    }

    private static void AssertFloat(float actual, float expected, string context)
    {
        if (float.IsNaN(expected))
            Assert.That(float.IsNaN(actual), Is.True, context);
        else
            Assert.That(BitConverter.SingleToInt32Bits(actual), Is.EqualTo(BitConverter.SingleToInt32Bits(expected)), context);
    }

    private static float AdjacentPositiveFloat(float value, int offset) =>
        BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(value) + offset);
}
