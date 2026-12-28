using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;
using BaboJUPulse.SharedPlatform;

namespace BaboJUPulse.SystemMetrics.Cpu;

internal sealed class WindowsCpuTimesSource
{
    private readonly TimeProvider _timeProvider;

    public WindowsCpuTimesSource(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
    }

    public CpuTimesReadResult Read()
    {
        var groupCount = NativeMethods.GetActiveProcessorGroupCount();
        var processorCount = NativeMethods.GetActiveProcessorCount(NativeMethods.AllProcessorGroups);
        if (!ProcessorGroupCoverage.IsSystemWideCpuTimeSupported(groupCount, processorCount))
        {
            return CpuTimesReadResult.Unsupported();
        }

        if (!NativeMethods.GetSystemTimes(out var idle, out var kernel, out var user))
        {
            return CpuTimesReadResult.Failed();
        }

        return CpuTimesReadResult.Success(new CpuTimes(
            ToTicks(idle),
            ToTicks(kernel),
            ToTicks(user),
            _timeProvider.GetUtcNow()));
    }

    private static ulong ToTicks(NativeMethods.NativeFileTime value) =>
        ((ulong)value.HighDateTime << 32) | value.LowDateTime;
}
