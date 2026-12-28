namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Ram;

/// <summary>
/// Validates physical-memory readings and retains the last successful sample.
/// Each successful read is independent; there is no baseline to preserve.
/// </summary>
public sealed class RamUsageTracker
{
    private RamUsageSample? _lastAvailable;

    public RamUsageSample? LastAvailable => _lastAvailable;

    public RamUsageReading Observe(MemoryStatusReadResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (result.Status != MemoryStatusReadStatus.Success)
        {
            return RamUsageReading.Failed(_lastAvailable);
        }

        var memoryStatus = result.MemoryStatus ??
            throw new InvalidOperationException("A successful memory read result must carry a status.");

        if (memoryStatus.TotalPhysicalBytes == 0 ||
            memoryStatus.AvailablePhysicalBytes > memoryStatus.TotalPhysicalBytes)
        {
            return RamUsageReading.Failed(_lastAvailable);
        }

        var usedBytes = memoryStatus.TotalPhysicalBytes - memoryStatus.AvailablePhysicalBytes;
        var sample = new RamUsageSample(usedBytes, memoryStatus.TotalPhysicalBytes, memoryStatus.ObservedAt);
        _lastAvailable = sample;
        return RamUsageReading.Available(sample);
    }
}
