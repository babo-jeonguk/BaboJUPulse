namespace BaboJUPulse.Core.Tests;

internal static class BoundedWait
{
    internal static readonly TimeSpan StandardTimeout = TimeSpan.FromSeconds(5);

    internal static async Task<T> ForAsync<T>(
        Task<T> task,
        string description,
        TimeSpan? timeout = null)
    {
        var limit = timeout ?? StandardTimeout;
        using var cancellation = new CancellationTokenSource(limit);
        try
        {
            return await task.WaitAsync(cancellation.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            throw new TimeoutException($"Timed out after {limit} waiting for {description}.");
        }
    }

    internal static async Task ForAsync(
        Task task,
        string description,
        TimeSpan? timeout = null)
    {
        var limit = timeout ?? StandardTimeout;
        using var cancellation = new CancellationTokenSource(limit);
        try
        {
            await task.WaitAsync(cancellation.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            throw new TimeoutException($"Timed out after {limit} waiting for {description}.");
        }
    }

    internal static async Task UntilAsync(
        Func<bool> condition,
        string description,
        TimeSpan? timeout = null)
    {
        var limit = timeout ?? StandardTimeout;
        using var cancellation = new CancellationTokenSource(limit);
        while (!condition())
        {
            try
            {
                await Task.Delay(10, cancellation.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                throw new TimeoutException($"Timed out after {limit} waiting for {description}.");
            }
        }
    }
}
