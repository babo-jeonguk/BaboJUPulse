namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Ram;

public sealed record MemoryStatus(
    ulong TotalPhysicalBytes,
    ulong AvailablePhysicalBytes,
    DateTimeOffset ObservedAt);
