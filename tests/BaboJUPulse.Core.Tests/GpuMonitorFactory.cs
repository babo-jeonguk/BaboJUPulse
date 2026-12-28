using BaboJUPulse.Core.Sampling;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Ram;

namespace BaboJUPulse.Core.Tests;

internal static class GpuMonitorFactory
{
    private static readonly DateTimeOffset SampleTime = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    internal static SystemMetricsMonitor CreateMonitor(
        Func<CancellationToken, Task<CpuTimesReadResult>> readCpuTimes,
        Func<CancellationToken, Task<MemoryStatusReadResult>> readMemoryStatus,
        Action<CpuUtilizationReading> publishCpu,
        Action<RamUsageReading> publishRam,
        Func<CancellationToken, Task<GpuAcquisitionResult>> readGpu,
        Action<GpuMetricsReading> publishGpu,
        IDisposable? ownedGpuResource = null,
        TimeProvider? timeProvider = null) =>
        new(
            readCpuTimes,
            readMemoryStatus,
            TimeSpan.FromSeconds(1),
            publishCpu,
            publishRam,
            (_, _) => Task.CompletedTask,
            timeProvider,
            readGpu,
            publishGpu,
            TimeSpan.FromSeconds(2),
            ownedGpuResource);

    internal static ManualTimeProvider CreateManualTimeProvider() => new(SampleTime);

    internal static Func<CancellationToken, Task<CpuTimesReadResult>> CpuRead =>
        _ => Task.FromResult(SuccessfulCpuTimes());

    internal static Func<CancellationToken, Task<MemoryStatusReadResult>> RamRead =>
        _ => Task.FromResult(SuccessfulMemoryStatus());

    internal static Func<CancellationToken, Task<GpuAcquisitionResult>> SuccessfulGpuRead =>
        _ => Task.FromResult(SuccessfulGpu());

    internal static Func<CancellationToken, Task<GpuAcquisitionResult>> FaultingGpuRead =>
        _ => throw new InvalidOperationException("Unexpected GPU collector defect.");

    internal static CpuTimesReadResult SuccessfulCpuTimes() =>
        CpuTimesReadResult.Success(new CpuTimes(100, 200, 100, SampleTime));

    internal static MemoryStatusReadResult SuccessfulMemoryStatus() =>
        MemoryStatusReadResult.Success(
            new MemoryStatus(16UL * 1024 * 1024 * 1024, 4UL * 1024 * 1024 * 1024, SampleTime));

    internal static GpuAcquisitionResult SuccessfulGpu() =>
        GpuTestSupport.Success(
            engine: [GpuTestSupport.Engine(1, 0, 0, "3D", 40)],
            dedicated: [GpuTestSupport.Memory(100)],
            shared: [GpuTestSupport.Memory(200)]);
}

internal static class GpuMonitorAssertions
{
    internal static async Task AssertCompleted(SystemMetricsMonitor monitor)
    {
        var result = await monitor.StopAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(SamplingShutdownOutcome.Completed, result.Outcome);
    }

    internal static async Task AssertFaulted(SystemMetricsMonitor monitor)
    {
        var result = await monitor.StopAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(SamplingShutdownOutcome.Faulted, result.Outcome);
        Assert.IsType<InvalidOperationException>(result.Fault);
    }

    internal static async Task AssertGpuFaultAsync(SystemMetricsMonitor monitor, PublicationSignals signals)
    {
        var reading = await signals.Gpu.WaitAsync(TimeSpan.FromSeconds(5));
        GpuTestSupport.AssertUnexpectedFailure(reading);
        await AssertFaulted(monitor);
    }

    internal static async Task WaitForGpuAndStop(SystemMetricsMonitor monitor, PublicationSignals signals)
    {
        await signals.Gpu.WaitAsync(TimeSpan.FromSeconds(5));
        await AssertCompleted(monitor);
    }

    internal static async Task WaitForCpuAndRam(PublicationSignals signals)
    {
        await signals.Cpu.WaitAsync(TimeSpan.FromSeconds(5));
        await signals.Ram.WaitAsync(TimeSpan.FromSeconds(5));
    }

    internal static async Task AssertTimeoutDefersDisposal(
        SystemMetricsMonitor monitor,
        GpuReadGate gate,
        ManualTimeProvider time,
        TrackingDisposable resource)
    {
        try
        {
            gate.AssertEntered();
            var stop = monitor.StopAsync(TimeSpan.FromSeconds(2));
            time.Advance(TimeSpan.FromSeconds(2));
            var result = await stop.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(SamplingShutdownOutcome.TimedOut, result.Outcome);
            Assert.False(resource.IsDisposed);
        }
        finally
        {
            gate.Release();
        }

        await resource.Disposed.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(resource.IsDisposed);
    }
}

internal sealed class TrackingDisposable : IDisposable
{
    private readonly TaskCompletionSource _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public bool IsDisposed { get; private set; }

    public Task Disposed => _disposed.Task;

    public void Dispose()
    {
        IsDisposed = true;
        _disposed.TrySetResult();
    }
}
