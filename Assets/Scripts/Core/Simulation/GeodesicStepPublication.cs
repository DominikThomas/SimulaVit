using System;

internal enum GeodesicSchedulingMode
{
    LegacyFrame,
    AuthoritativeStep,
    FixedDemand
}

/// <summary>Owns environment publication for one initialized geodesic world.</summary>
internal sealed class GeodesicStepPublication : IDisposable
{
    internal const double DueEpsilon = 1e-9d;
    private readonly GeodesicOceanResourceField resource;
    private readonly GeodesicSurfaceTemperatureField thermal;
    internal GeodesicStepPublication(GeodesicOceanResourceField resource, GeodesicSurfaceTemperatureField thermal)
    {
        if (resource.UsesStepPublication || thermal.UsesStepPublication)
            throw new InvalidOperationException("Environment already has a step publication owner.");
        this.resource = resource;
        this.thermal = thermal;
        resource.UsesStepPublication = thermal.UsesStepPublication = true;
    }

    internal void BeginFrame()
    {
        resource.BeginScheduledFrame();
        thermal.BeginScheduledFrame();
    }

    internal void FinishFrame(double target)
    {
        resource.FinishScheduledFrame(target);
        thermal.FinishScheduledFrame(target);
    }

    internal void ResetIfClockRegressed(double target)
    {
        resource.ResetScheduledClockIfRegressed(target);
        thermal.ResetScheduledClockIfRegressed(target);
    }

    internal void PublishDue(double target)
    {
        int resourcesServed = 0, thermalServed = 0;
        PublishDue(target, ref resourcesServed, ref thermalServed);
    }

    internal void PublishDue(double target, ref int resourcesServed, ref int thermalServed)
    {
        double nextResource = resource.NextScheduledDeadline;
        double nextThermal = thermal.NextScheduledDeadline;
        double due = target + DueEpsilon;
        if (nextResource > due && nextThermal > due) return;

        while (nextResource <= due || nextThermal <= due)
        {
            // At a shared deadline resource exchange supplies the atmosphere for thermal forcing.
            bool publishThermal = nextThermal <= due &&
                (nextResource > due || nextResource - nextThermal > DueEpsilon);
            if (publishThermal)
            {
                if (thermalServed == thermal.ScheduledCatchUpLimit) break;
                thermal.PublishScheduledEpoch();
                thermalServed++;
                nextThermal = thermal.NextScheduledDeadline;
            }
            else
            {
                if (resourcesServed == resource.ScheduledCatchUpLimit) break;
                resource.PublishScheduledEpoch();
                resourcesServed++;
                nextResource = resource.NextScheduledDeadline;
            }
        }
        // Keep the earlier deadline queued when a guard stops publication. The next step
        // can service it without letting a later event jump ahead on a faster render schedule.
    }

    public void Dispose()
    {
        if (resource != null) resource.UsesStepPublication = false;
        if (thermal != null) thermal.UsesStepPublication = false;
    }
}
