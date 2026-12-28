using BaboJUPulse.Core.Sampling;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Ram;

namespace BaboJUPulse.Infrastructure;

/// <summary>
/// Owns the system metric sampling loop and its independent UI callbacks. The
/// application host schedules it but does not own metric calculation or shutdown
/// semantics.
/// </summary>
internal sealed class SystemMetricsHost : IDisposable
{
    private readonly SystemMetricsMonitor _monitor;

    internal SystemMetricsHost(
        TimeProvider timeProvider,
        TimeSpan samplingInterval,
        TimeSpan gpuSamplingInterval,
        Action<CpuUtilizationReading> publishCpu,
        Action<RamUsageReading> publishRam,
        Action<GpuMetricsReading> publishGpu)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(publishCpu);
        ArgumentNullException.ThrowIfNull(publishRam);
        ArgumentNullException.ThrowIfNull(publishGpu);

        _monitor = SystemMetricsComposition.Create(
            timeProvider,
            samplingInterval,
            gpuSamplingInterval,
            publishCpu,
            publishRam,
            publishGpu);
    }

    internal void Start() => _monitor.Start();

    internal async Task<bool> StopAsync(TimeSpan grace) =>
        (await _monitor.StopAsync(grace).ConfigureAwait(false)).Outcome ==
        SamplingShutdownOutcome.TimedOut;

    public void Dispose() => _monitor.Dispose();
}
