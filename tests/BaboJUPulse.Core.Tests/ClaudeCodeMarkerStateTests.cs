using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeMarkerStateTests : ClaudeCodeCaptureTestBase
{
    [Fact]
    public void ValidMarkerWithoutSnapshotIsNotAvailable()
    {
        var (store, generation, context) = CreateStoreWithEnrollment(Start);

        var read = store.Read(generation, context);

        Assert.True(File.Exists(Paths(generation).MarkerPath));
        Assert.Null(read.Snapshot);
        Assert.Equal(QuotaFailureKind.NotAvailable, read.Failure);
        Assert.Equal(
            PassiveReceiptStatus.Waiting,
            new ClaudeCodeSetupReceiptReader(TimeProvider.System, Root)
                .Read(generation.ToString("D"), context.ToString("D")));
    }

    [Fact]
    public async Task MissingMarkerWithSnapshotIsMalformed()
    {
        var (store, generation, context) = CreateStoreWithEnrollment(Start);
        Assert.True(store.Write(generation, context, Payload(10, 20), Start));
        File.Delete(Paths(generation).MarkerPath);

        var read = store.Read(generation, context);

        Assert.Null(read.Snapshot);
        Assert.Equal(QuotaFailureKind.Malformed, read.Failure);
        Assert.False(store.Write(generation, context, Payload(30, 40), Start.AddMinutes(1)));
        Assert.Equal(
            PassiveReceiptStatus.Unavailable,
            new ClaudeCodeSetupReceiptReader(TimeProvider.System, Root)
                .Read(generation.ToString("D"), context.ToString("D")));
    }

    [Fact]
    public void MissingMarkerWithoutSnapshotIsMalformed()
    {
        var (store, generation, context) = CreateStoreWithEnrollment(Start);
        File.Delete(Paths(generation).MarkerPath);

        var read = store.Read(generation, context);

        Assert.Null(read.Snapshot);
        Assert.Equal(QuotaFailureKind.Malformed, read.Failure);
        Assert.False(store.Write(generation, context, Payload(10, 20), Start));
    }

    [Fact]
    public async Task HeldCaptureLockIsTransient()
    {
        var (store, generation, context) = CreateStoreWithEnrollment(Start);
        using var acquired = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var holder = Task.Run(() =>
        {
            using var coordination = ClaudeCodeCaptureLock.TryAcquire(
                Paths(generation),
                TimeSpan.FromSeconds(5));
            acquired.Set();
            _ = release.Wait(TimeSpan.FromSeconds(10));
        });

        try
        {
            Assert.True(acquired.Wait(TimeSpan.FromSeconds(5)));
            var read = store.Read(generation, context);
            Assert.Null(read.Snapshot);
            Assert.Equal(QuotaFailureKind.Transient, read.Failure);
        }
        finally
        {
            release.Set();
            await holder;
        }
    }
}
