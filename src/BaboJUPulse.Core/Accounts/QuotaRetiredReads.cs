using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Accounts;

/// <summary>
/// Keeps ownership of a coordinator whose stop timed out until its outstanding read
/// actually completes. A new enrollment or activation must wait through this boundary,
/// so a retired read cannot overlap a replacement read for the single-account scope.
/// </summary>
internal sealed class QuotaRetiredReads
{
    private readonly object _gate = new();
    private readonly List<QuotaRefreshCoordinator> _coordinators = [];

    internal void Add(QuotaRefreshCoordinator coordinator)
    {
        ArgumentNullException.ThrowIfNull(coordinator);
        lock (_gate)
        {
            _coordinators.Add(coordinator);
        }

        _ = coordinator.Completion.ContinueWith(
            completed =>
            {
                _ = completed.Exception;
                lock (_gate)
                {
                    _coordinators.Remove(coordinator);
                }

                coordinator.Dispose();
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
    internal Task Completion
    {
        get
        {
            lock (_gate)
            {
                return _coordinators.Count == 0
                    ? Task.CompletedTask
                    : Task.WhenAll(_coordinators.Select(coordinator => coordinator.Completion));
            }
        }
    }

    internal async Task<bool> WaitAsync(
        TimeSpan grace,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        QuotaRefreshCoordinator[] retired;
        lock (_gate)
        {
            retired = [.. _coordinators];
        }

        if (retired.Length == 0)
        {
            return true;
        }

        using var waitCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var completion = Task.WhenAll(retired.Select(coordinator => coordinator.Completion));
        var timeout = Task.Delay(grace, timeProvider, waitCancellation.Token);
        var finished = await Task.WhenAny(completion, timeout).ConfigureAwait(false);
        if (finished != completion)
        {
            await waitCancellation.CancelAsync().ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return false;
        }

        Observe(completion);
        lock (_gate)
        {
            foreach (var coordinator in retired)
            {
                _coordinators.Remove(coordinator);
            }
        }

        foreach (var coordinator in retired)
        {
            coordinator.Dispose();
        }

        return true;
    }

    private static void Observe(Task task) =>
        _ = task.ContinueWith(
            static completed => _ = completed.Exception,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
}
