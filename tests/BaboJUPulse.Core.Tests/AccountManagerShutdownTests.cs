namespace BaboJUPulse.Core.Tests;

public sealed class AccountManagerShutdownTests
{
    [Fact]
    public async Task DisposalReleasesOwnershipOnlyAfterTheRunningReadEnds()
    {
        using var ownership = new RecordingOwnership();
        using var context = new AccountManagerTestContext(new ManagedReads { Block = true }, ownership, "codex");
        await StartReadAsync(context);
        var saveDuringRelease = Task.CompletedTask;
        var rejectedAtRelease = false;
        ownership.OnRelease = () =>
        {
            saveDuringRelease = context.Store.RemoveAsync(Guid.NewGuid(), CancellationToken.None);
            rejectedAtRelease = saveDuringRelease.IsFaulted;
        };

        context.Manager.Dispose();
        var releasedDuringRead = ownership.Released.IsCompleted;
        context.Reads.Provider?.ReleaseSuccess();
        await ownership.Released.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.False(releasedDuringRead);
        Assert.True(rejectedAtRelease);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => saveDuringRelease);
    }

    private static async Task StartReadAsync(AccountManagerTestContext context)
    {
        _ = await context.EnrollAsync("codex", "Work");
        var provider = context.Reads.Provider ?? throw new InvalidOperationException("No provider was created.");
        await provider.WaitForCallsAsync(1);
    }

    private sealed class RecordingOwnership : IDisposable
    {
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal Task Released => _released.Task;

        /// <summary>Runs when ownership is released, before a waiter continues.</summary>
        internal Action? OnRelease { get; set; }

        public void Dispose()
        {
            if (!_released.Task.IsCompleted)
            {
                OnRelease?.Invoke();
                _released.TrySetResult();
            }
        }
    }
}
