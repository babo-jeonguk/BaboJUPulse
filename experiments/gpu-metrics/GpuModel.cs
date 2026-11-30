namespace GpuMetricsProbe;

public enum GpuMemoryKind
{
    DedicatedUsage,
    SharedUsage,
}

public readonly record struct Luid(uint LowPart, int HighPart)
{
    public override string ToString() => $"0x{HighPart:X8}_0x{LowPart:X8}";
}

public readonly record struct EngineInstance(
    uint ProcessId,
    Luid AdapterLuid,
    uint PhysicalEngine,
    uint EngineIndex,
    string EngineType,
    string InstanceName);

public readonly record struct EngineReading(
    EngineInstance Instance,
    uint Status,
    double Utilization);

public readonly record struct MemoryReading(
    GpuMemoryKind Kind,
    string InstanceName,
    Luid AdapterLuid,
    uint PhysicalNode,
    uint Status,
    ulong Value);

public sealed record AdapterInfo(
    int Index,
    string Description,
    uint VendorId,
    uint DeviceId,
    uint Flags,
    ulong DedicatedVideoMemory,
    ulong DedicatedSystemMemory,
    ulong SharedSystemMemory,
    Luid Luid,
    ulong ProcessLocalUsage,
    ulong ProcessNonLocalUsage,
    bool ProcessMemoryAvailable)
{
    public bool IsSoftware => (Flags & 2) != 0;
}

public readonly record struct AdapterUtilization(
    double Percent,
    uint PhysicalEngine,
    uint EngineIndex,
    string EngineType,
    int EngineGroupCount,
    int ProcessCount,
    double MaxProcessPercent,
    bool Saturated);

public readonly record struct AdapterMemory(
    ulong DedicatedUsed,
    ulong SharedUsed,
    double? DedicatedPercent,
    string? DedicatedPercentUnavailableReason,
    uint PhysicalNode);

public readonly record struct AdapterSample(
    int Index,
    AdapterUtilization? Utilization,
    string? UtilizationReason,
    AdapterMemory? Memory,
    string? MemoryReason);

public readonly record struct GpuSample(
    int Index,
    double CollectMilliseconds,
    double FormatMilliseconds,
    uint CollectStatus,
    IReadOnlyList<EngineReading> EngineReadings,
    IReadOnlyList<MemoryReading> MemoryReadings,
    int MalformedEngineInstances,
    int MalformedMemoryInstances);
