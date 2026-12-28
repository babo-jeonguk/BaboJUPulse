namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;

/// <summary>
/// <c>GetSystemTimes</c> aggregates all processors only when the system has at most
/// 64 processors in one active processor group. A group-only reading is not
/// system-wide CPU utilization.
/// </summary>
public static class ProcessorGroupCoverage
{
    public const uint MaximumSystemWideProcessorCount = 64;

    public static bool IsSystemWideCpuTimeSupported(ushort activeProcessorGroupCount, uint activeProcessorCount) =>
        activeProcessorGroupCount == 1 &&
        activeProcessorCount is > 0 and <= MaximumSystemWideProcessorCount;
}
