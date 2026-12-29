namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

public enum GpuCounterItemStatus
{
    ValidData,
    NewData,
    InvalidData,
    NoInstance,
}

public static class GpuCounterItemStatusExtensions
{
    public static bool IsValidValue(this GpuCounterItemStatus status) =>
        status is GpuCounterItemStatus.ValidData or GpuCounterItemStatus.NewData;
}

public readonly record struct GpuEngineCounterItem(
    string InstanceName,
    GpuCounterItemStatus Status,
    double UtilizationPercent);

public readonly record struct GpuMemoryCounterItem(
    string InstanceName,
    GpuCounterItemStatus Status,
    long ValueBytes);
