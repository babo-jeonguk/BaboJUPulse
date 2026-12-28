using System.Runtime.InteropServices;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Ram;
using BaboJUPulse.SharedPlatform;

namespace BaboJUPulse.SystemMetrics.Ram;

internal sealed class WindowsMemoryStatusSource
{
    private readonly TimeProvider _timeProvider;

    public WindowsMemoryStatusSource(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
    }

    public MemoryStatusReadResult Read()
    {
        var buffer = new NativeMethods.MemoryStatusEx
        {
            Length = (uint)Marshal.SizeOf<NativeMethods.MemoryStatusEx>(),
        };

        if (!NativeMethods.GlobalMemoryStatusEx(ref buffer))
        {
            return MemoryStatusReadResult.Failed();
        }

        return MemoryStatusReadResult.Success(new MemoryStatus(
            buffer.TotalPhysical,
            buffer.AvailablePhysical,
            _timeProvider.GetUtcNow()));
    }
}
