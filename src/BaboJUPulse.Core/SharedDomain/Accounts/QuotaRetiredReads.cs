namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>
/// Does not own the resources of a read. The stopped coordinator releases them when the read ends.
/// </summary>
internal sealed class QuotaRetiredReads
{
    private readonly object _gate = new();
    private readonly List<Task> _reads = [];

    /// <summary>
    /// <paramref name="completion"/> is the actual end of the read, not the result of the bounded stop.
    /// </summary>
    internal void Add(Task completion)
    {
        ArgumentNullException.ThrowIfNull(completion);
        lock (_gate)
        {
            _reads.Add(completion);
        }

        _ = completion.ContinueWith(
            finished =>
            {
                _ = finished.Exception;
                Remove([finished]);
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    /// <summary>Completes when every retired read has ended, without a time limit.</summary>
    internal Task Completion => Task.WhenAll(Snapshot());

    internal async Task<bool> WaitAsync(
        TimeSpan grace,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var retired = Snapshot();
        if (retired.Length == 0)
        {
            return true;
        }

        if (!await WaitForActualEndAsync(Task.WhenAll(retired), grace, timeProvider, cancellationToken)
            .ConfigureAwait(false))
        {
            return false;
        }

        Remove(retired);
        return true;
    }

    /// <summary>
    /// Returns true when the read ended within the grace, also with a failure. Cancellation never
    /// cancels the read.
    /// </summary>
    internal static async Task<bool> WaitForActualEndAsync(
        Task completion,
        TimeSpan grace,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        using var graceCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var timeout = Task.Delay(grace, timeProvider, graceCancellation.Token);
        var finished = await Task.WhenAny(completion, timeout).ConfigureAwait(false);
        await graceCancellation.CancelAsync().ConfigureAwait(false);
        if (finished == completion)
        {
            _ = completion.Exception;
            return true;
        }

        cancellationToken.ThrowIfCancellationRequested();
        return false;
    }

    private Task[] Snapshot()
    {
        lock (_gate)
        {
            return [.. _reads];
        }
    }

    private void Remove(Task[] finished)
    {
        lock (_gate)
        {
            foreach (var read in finished)
            {
                _ = _reads.Remove(read);
            }
        }
    }
}
