using BaboJUPulse.Core.Sampling;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Ram;
using BaboJUPulse.SystemMetrics.Cpu;
using BaboJUPulse.SystemMetrics.Gpu;
using BaboJUPulse.SystemMetrics.Ram;

namespace BaboJUPulse.SystemMetrics;

/// <summary>
/// Composes the independent CPU, RAM, and GPU sources with the shared monitor. The
/// monitor owns the GPU source so native cleanup follows the in-flight loop lifetime.
/// </summary>
internal static class SystemMetricsComposition
{
    internal static SystemMetricsMonitor Create(
        TimeProvider timeProvider,
        TimeSpan cpuRamInterval,
        TimeSpan gpuInterval,
        Action<CpuUtilizationReading> publishCpu,
        Action<RamUsageReading> publishRam,
        Action<GpuMetricsReading> publishGpu)
    {
        var cpuSource = new WindowsCpuTimesSource(timeProvider);
        var memorySource = new WindowsMemoryStatusSource(timeProvider);
        var gpuSource = new WindowsGpuMetricsSource(timeProvider);
        WindowsGpuMetricsSource? ownedGpuSource = gpuSource;

        try
        {
            var monitor = new SystemMetricsMonitor(
                _ => Task.FromResult(cpuSource.Read()),
                _ => Task.FromResult(memorySource.Read()),
                cpuRamInterval,
                publishCpu,
                publishRam,
                timeProvider: timeProvider,
                readGpu: _ => Task.FromResult(gpuSource.Read()),
                publishGpu: publishGpu,
                gpuInterval: gpuInterval,
                ownedGpuResource: ownedGpuSource);
            ownedGpuSource = null;
            return monitor;
        }
        finally
        {
            ownedGpuSource?.Dispose();
        }
    }
}
