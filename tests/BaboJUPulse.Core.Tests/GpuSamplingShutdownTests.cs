namespace BaboJUPulse.Core.Tests;

public sealed class GpuSamplingShutdownTests
{
    [Fact]
    public async Task StopDisposesOwnedGpuResourceAfterCompletion()
    {
        var signals = new PublicationSignals();
        using var resource = new TrackingDisposable();
        using var monitor = GpuMonitorFactory.CreateMonitor(
            GpuMonitorFactory.CpuRead,
            GpuMonitorFactory.RamRead,
            _ => { },
            _ => { },
            GpuMonitorFactory.SuccessfulGpuRead,
            signals.PublishGpu,
            ownedGpuResource: resource);

        monitor.Start();
        await GpuMonitorAssertions.WaitForGpuAndStop(monitor, signals);

        Assert.True(resource.IsDisposed);
    }

    [Fact]
    public async Task StopTimeoutDefersGpuResourceDisposalUntilInFlightReadCompletes()
    {
        using var gate = new GpuReadGate();
        using var resource = new TrackingDisposable();
        var time = GpuMonitorFactory.CreateManualTimeProvider();
        using var monitor = GpuMonitorFactory.CreateMonitor(
            GpuMonitorFactory.CpuRead,
            GpuMonitorFactory.RamRead,
            _ => { },
            _ => { },
            gate.ReadAsync,
            _ => { },
            ownedGpuResource: resource,
            timeProvider: time);

        monitor.Start();
        await GpuMonitorAssertions.AssertTimeoutDefersDisposal(monitor, gate, time, resource);
    }
}
