namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Ram;

/// <summary>
/// The physical-memory fields of one successful <c>GlobalMemoryStatusEx</c> call.
/// </summary>
public sealed record MemoryStatus(
    ulong TotalPhysicalBytes,
    ulong AvailablePhysicalBytes,
    DateTimeOffset ObservedAt);
