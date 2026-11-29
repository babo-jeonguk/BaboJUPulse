using BaboJUPulse.Core.Metrics;

namespace BaboJUPulse.Core.Sampling;

/// <summary>
/// Runs CPU and RAM sampling as independent loops and publishes each reading through
/// its own callback. A slow or failing CPU read cannot delay the RAM loop, and a
/// cancellation stops both without publishing an in-flight result.
/// </summary>
public sealed class SystemMetricsMonitor
{
    private readonly MetricSamplingLoop<CpuUtilizationReading> _cpuLoop;
    private readonly MetricSamplingLoop<RamUsageReading> _ramLoop;

    public SystemMetricsMonitor(
        Func<CancellationToken, Task<CpuTimesReadResult>> readCpuTimes,
        Func<CancellationToken, Task<MemoryStatusReadResult>> readMemoryStatus,
        TimeSpan interval,
        Action<CpuUtilizationReading> publishCpu,
        Action<RamUsageReading> publishRam,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        ArgumentNullException.ThrowIfNull(readCpuTimes);
        ArgumentNullException.ThrowIfNull(readMemoryStatus);
        ArgumentNullException.ThrowIfNull(publishCpu);
        ArgumentNullException.ThrowIfNull(publishRam);

        var cpuTracker = new CpuUtilizationTracker();
        var ramTracker = new RamUsageTracker();

        _cpuLoop = new MetricSamplingLoop<CpuUtilizationReading>(
            interval,
            async cancellationToken => cpuTracker.Observe(
                await readCpuTimes(cancellationToken).ConfigureAwait(false)),
            publishCpu,
            delay);

        _ramLoop = new MetricSamplingLoop<RamUsageReading>(
            interval,
            async cancellationToken => ramTracker.Observe(
                await readMemoryStatus(cancellationToken).ConfigureAwait(false)),
            publishRam,
            delay);
    }

    public Task RunAsync(CancellationToken cancellationToken) =>
        Task.WhenAll(_cpuLoop.RunAsync(cancellationToken), _ramLoop.RunAsync(cancellationToken));
}
