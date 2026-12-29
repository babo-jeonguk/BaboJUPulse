namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;

/// <summary>
/// <c>GetSystemTimes</c> covers the whole system only with one active processor group of at most 64
/// processors.
/// </summary>
public static class ProcessorGroupCoverage
{
    public const uint MaximumSystemWideProcessorCount = 64;

    public static bool IsSystemWideCpuTimeSupported(ushort activeProcessorGroupCount, uint activeProcessorCount) =>
        activeProcessorGroupCount == 1 &&
        activeProcessorCount is > 0 and <= MaximumSystemWideProcessorCount;
}
