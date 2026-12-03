using BaboJUPulse.Core.Accounts;

namespace BaboJUPulse.Accounts;

/// <summary>
/// Keeps application-lifetime collection ownership and owned runtime resources alive
/// through a timed-out shutdown. A timed-out read is still owned work; ownership is
/// released only after it actually completes or the process exits.
/// </summary>
internal static class AccountManagerShutdown
{
    internal static void Dispose(
        AccountRuntimeSet runtimes,
        IDisposable store,
        IDisposable? ownership)
    {
        ArgumentNullException.ThrowIfNull(runtimes);
        ArgumentNullException.ThrowIfNull(store);

        var disposal = DisposeAfterStopAsync(runtimes, store, ownership);
        if (disposal.IsCompleted)
        {
            _ = disposal.Exception;
            return;
        }

        _ = disposal.ContinueWith(
            static completed => _ = completed.Exception,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private static async Task DisposeAfterStopAsync(
        AccountRuntimeSet runtimes,
        IDisposable store,
        IDisposable? ownership)
    {
        try
        {
            _ = await runtimes.StopAllAsync().ConfigureAwait(false);
            await runtimes.Completion.ConfigureAwait(false);
        }
        finally
        {
            // Ownership is released last, after every owned runtime and the store have
            // stopped accepting or performing Account work.
            runtimes.Dispose();
            store.Dispose();
            ownership?.Dispose();
        }
    }
}
