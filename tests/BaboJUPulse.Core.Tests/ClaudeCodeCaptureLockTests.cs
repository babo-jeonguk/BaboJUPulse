using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.ClaudeCode;
using BaboJUPulse.Core.Quotas.PassiveCapture;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeCaptureLockTests : ClaudeCodeCaptureTestBase
{
    [Fact]
    public async Task FirstReadWithAnExistingSnapshotAndHeldLockIsTransient()
    {
        var result = await ReadWithHeldLockAsync();

        Assert.Null(result.Read.Snapshot);
        Assert.Equal(QuotaFailureKind.Transient, result.Read.Failure);
        Assert.Equal(PassiveReceiptStatus.Waiting, result.Receipt);
        Assert.NotNull(result.AfterRelease);
    }

    private async Task<(ClaudeCodeCaptureReadResult Read, PassiveReceiptStatus Receipt, ClaudeCodeCaptureSnapshot? AfterRelease)>
        ReadWithHeldLockAsync()
    {
        var (store, generation, context) = CreateStoreWithEnrollment(Start);
        Assert.True(store.Write(generation, context, Payload(10m, 20m)));
        using var held = await HeldCaptureLock.AcquireAsync(
            ClaudeCodeCapturePaths.Create(Root, generation));
        var read = store.Read(generation, context);
        var receipt = new ClaudeCodeSetupReceiptReader(TimeProvider.System, Root)
            .Read(generation.ToString("D"), context.ToString("D"));
        held.Release();
        await held.Completion;
        return (read, receipt, store.Read(generation, context).Snapshot);
    }

    private sealed class HeldCaptureLock : IDisposable
    {
        private readonly ManualResetEventSlim _acquired = new();
        private readonly ManualResetEventSlim _release = new();
        private readonly Task _holder;

        private HeldCaptureLock(PassiveCapturePaths paths)
        {
            _holder = Task.Run(() =>
            {
                using var held = ClaudeCodeCaptureLock.TryAcquire(paths, TimeSpan.FromSeconds(5));
                _acquired.Set();
                _ = _release.Wait(TimeSpan.FromSeconds(10));
            });
        }

        internal Task Completion => _holder;

        internal static async Task<HeldCaptureLock> AcquireAsync(PassiveCapturePaths paths)
        {
            var result = new HeldCaptureLock(paths);
            await Task.Run(() => Assert.True(result._acquired.Wait(TimeSpan.FromSeconds(5))))
                .ConfigureAwait(false);
            return result;
        }

        internal void Release() => _release.Set();

        public void Dispose()
        {
            _release.Set();
            _acquired.Dispose();
            _release.Dispose();
        }
    }
}
