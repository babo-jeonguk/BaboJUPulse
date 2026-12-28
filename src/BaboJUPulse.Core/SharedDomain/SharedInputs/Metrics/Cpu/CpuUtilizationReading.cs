namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;

public enum CpuUtilizationAvailability
{
    Available,
    WarmingUp,
    UnsupportedAggregateCoverage,
    Failed,
}

/// <summary>
/// The current CPU utilization outcome, plus the last successful sample when it is
/// retained for display. A retained sample keeps its original observation time and
/// is stale; it is never presented as the current reading.
/// </summary>
public sealed record CpuUtilizationReading
{
    private CpuUtilizationReading(
        CpuUtilizationAvailability availability,
        CpuUtilizationSample? current,
        CpuUtilizationSample? retained)
    {
        Availability = availability;
        Current = current;
        Retained = retained;
    }

    public CpuUtilizationAvailability Availability { get; }

    public CpuUtilizationSample? Current { get; }

    public CpuUtilizationSample? Retained { get; }

    public bool IsStale => Current is null && Retained is not null;

    public static CpuUtilizationReading Available(CpuUtilizationSample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        return new CpuUtilizationReading(CpuUtilizationAvailability.Available, sample, null);
    }

    public static CpuUtilizationReading WarmingUp(CpuUtilizationSample? retained) =>
        new(CpuUtilizationAvailability.WarmingUp, null, retained);

    public static CpuUtilizationReading Unsupported(CpuUtilizationSample? retained) =>
        new(CpuUtilizationAvailability.UnsupportedAggregateCoverage, null, retained);

    public static CpuUtilizationReading Failed(CpuUtilizationSample? retained) =>
        new(CpuUtilizationAvailability.Failed, null, retained);
}
