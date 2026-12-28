namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;

/// <summary>
/// One available system-wide CPU utilization reading, as busy-time percentage.
/// </summary>
public sealed record CpuUtilizationSample
{
    public CpuUtilizationSample(double percent, DateTimeOffset observedAt)
    {
        if (!double.IsFinite(percent) || percent is < 0 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(percent));
        }

        Percent = percent;
        ObservedAt = observedAt;
    }

    public double Percent { get; }

    public DateTimeOffset ObservedAt { get; }
}
