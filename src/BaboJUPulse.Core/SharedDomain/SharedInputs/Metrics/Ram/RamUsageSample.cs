namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Ram;

/// <summary>
/// One available physical-RAM reading. The exact used and total bytes are retained;
/// percentage is derived from those bytes. GiB formatting belongs to presentation.
/// </summary>
public sealed record RamUsageSample
{
    public RamUsageSample(ulong usedBytes, ulong totalBytes, DateTimeOffset observedAt)
    {
        if (totalBytes == 0)
        {
            ArgumentOutOfRangeException.ThrowIfZero(totalBytes);
        }

        if (usedBytes > totalBytes)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan(usedBytes, totalBytes);
        }

        UsedBytes = usedBytes;
        TotalBytes = totalBytes;
        ObservedAt = observedAt;
    }

    public ulong UsedBytes { get; }

    public ulong TotalBytes { get; }

    public DateTimeOffset ObservedAt { get; }

    public double UsedPercent => 100.0 * UsedBytes / TotalBytes;
}
