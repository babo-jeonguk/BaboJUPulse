namespace BaboJUPulse.Core.SharedDomain.Accounts;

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
            _ = await runtimes.StopAndCompleteAsync().ConfigureAwait(false);
        }
        finally
        {
            runtimes.Dispose();
            store.Dispose();
            ownership?.Dispose();
        }
    }
}
