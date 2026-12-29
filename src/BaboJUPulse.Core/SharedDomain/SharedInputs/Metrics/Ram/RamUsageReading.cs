namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Ram;

public enum RamUsageAvailability
{
    Available,
    Failed,
}

public sealed record RamUsageReading
{
    private RamUsageReading(
        RamUsageAvailability availability,
        RamUsageSample? current,
        RamUsageSample? retained)
    {
        Availability = availability;
        Current = current;
        Retained = retained;
    }

    public RamUsageAvailability Availability { get; }

    public RamUsageSample? Current { get; }

    public RamUsageSample? Retained { get; }

    public bool IsStale => Current is null && Retained is not null;

    public static RamUsageReading Available(RamUsageSample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        return new RamUsageReading(RamUsageAvailability.Available, sample, null);
    }

    public static RamUsageReading Failed(RamUsageSample? retained) =>
        new(RamUsageAvailability.Failed, null, retained);
}
