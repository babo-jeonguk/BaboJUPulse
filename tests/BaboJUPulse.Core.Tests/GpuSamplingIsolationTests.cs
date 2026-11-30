namespace BaboJUPulse.Core.Tests;

public sealed class GpuSamplingIsolationTests
{
    [Fact]
    public async Task SlowGpuDoesNotBlockCpuAndRam()
    {
        using var gate = new GpuReadGate();
        var signals = new PublicationSignals();
        using var monitor = GpuMonitorFactory.CreateMonitor(
            GpuMonitorFactory.CpuRead,
            GpuMonitorFactory.RamRead,
            signals.PublishCpu,
            signals.PublishRam,
            gate.ReadAsync,
            signals.PublishGpu);

        monitor.Start();
        try
        {
            gate.AssertEntered();
            await GpuMonitorAssertions.WaitForCpuAndRam(signals);
            signals.AssertNoGpuPublished();
        }
        finally
        {
            gate.Release();
        }

        await GpuMonitorAssertions.AssertCompleted(monitor);
    }

    [Fact]
    public async Task GpuFaultPublishesFailedReadingAndIsObserved()
    {
        var signals = new PublicationSignals();
        using var monitor = GpuMonitorFactory.CreateMonitor(
            GpuMonitorFactory.CpuRead,
            GpuMonitorFactory.RamRead,
            _ => { },
            _ => { },
            GpuMonitorFactory.FaultingGpuRead,
            signals.PublishGpu);

        monitor.Start();
        await GpuMonitorAssertions.AssertGpuFaultAsync(monitor, signals);
    }
}
