namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>
/// Remembers the reads that outlived the bounded stop of an already detached coordinator,
/// so this Account can report them and wait for them before it starts another read. It does
/// not own their resources: the stopped coordinator releases those when its read ends.
/// </summary>
internal sealed class QuotaRetiredReads
{
    private readonly object _gate = new();
    private readonly List<Task> _reads = [];

    /// <summary>
    /// Adds the actual completion of a detached coordinator, not its bounded stop result.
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

    /// <summary>
    /// Completes when every currently retired read has actually finished. It does not
    /// wait for a bounded grace and is used by a collection that keeps a removed runtime
    /// alive until its owned work ends.
    /// </summary>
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
    /// Whether the read ended within the grace, whatever its result was. Cancellation
    /// throws only while the read is still running, and it never cancels the read.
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
