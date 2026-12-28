using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Ram;

namespace BaboJUPulse.Core.Tests;

internal sealed class GpuReadGate : IDisposable
{
    private readonly ManualResetEventSlim _entered = new();
    private readonly ManualResetEventSlim _release = new();

    public bool WaitEntered(TimeSpan timeout) => _entered.Wait(timeout);

    public void AssertEntered() => Assert.True(_entered.Wait(TimeSpan.FromSeconds(5)));

    public void Release() => _release.Set();

    public Task<GpuAcquisitionResult> ReadAsync(CancellationToken cancellationToken)
    {
        _entered.Set();
        _release.Wait(CancellationToken.None);
        cancellationToken.Register(static () => { });
        return Task.FromResult(GpuMonitorFactory.SuccessfulGpu());
    }

    public void Dispose()
    {
        _entered.Dispose();
        _release.Dispose();
    }
}

internal sealed class PublicationSignals
{
    private readonly TaskCompletionSource _cpu = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _ram = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<GpuMetricsReading> _gpu =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _gpuPublishCount;

    public Task Cpu => _cpu.Task;

    public Task Ram => _ram.Task;

    public Task<GpuMetricsReading> Gpu => _gpu.Task;

    public int GpuPublishCount => Volatile.Read(ref _gpuPublishCount);

    public void PublishCpu(CpuUtilizationReading reading) => _cpu.TrySetResult();

    public void PublishRam(RamUsageReading reading) => _ram.TrySetResult();

    public void PublishGpu(GpuMetricsReading reading)
    {
        _ = Interlocked.Increment(ref _gpuPublishCount);
        _gpu.TrySetResult(reading);
    }

    public void AssertNoGpuPublished() => Assert.Equal(0, GpuPublishCount);
}
