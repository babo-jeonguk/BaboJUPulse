namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// Runs one provider read with the shared timeout and retired-read ownership. A read that
/// outlives the cleanup grace is retained until it actually finishes, so an operation lease
/// and its provider resources are not released early. The coordinator owns admission and
/// state transitions; this type owns only read completion.
/// </summary>
internal sealed class QuotaProviderReadExecutor
{
    private readonly IQuotaProvider _provider;
    private readonly QuotaRefreshPolicy _policy;
    private readonly TimeProvider _timeProvider;
    private readonly Func<CancellationToken, Task<IDisposable>>? _acquireOperationLease;
    private readonly object _gate = new();
    private OutstandingRead? _outstandingRead;

    internal QuotaProviderReadExecutor(
        IQuotaProvider provider,
        QuotaRefreshPolicy policy,
        TimeProvider timeProvider,
        Func<CancellationToken, Task<IDisposable>>? acquireOperationLease)
    {
        _provider = provider;
        _policy = policy;
        _timeProvider = timeProvider;
        _acquireOperationLease = acquireOperationLease;
    }

    internal bool IsOutstandingReadActive
    {
        get
        {
            lock (_gate)
            {
                return _outstandingRead is { } outstanding && !outstanding.Task.IsCompleted;
            }
        }
    }

    internal async Task<QuotaReadResult> ReadAsync(
        QuotaAccount account,
        CancellationToken cancellationToken)
    {
        CancellationTokenSource? timeoutCancellation =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var cancellation = timeoutCancellation;
        IDisposable? operationLease = null;
        try
        {
            if (_acquireOperationLease is not null)
            {
                operationLease = await _acquireOperationLease(cancellationToken).ConfigureAwait(false);
            }

            var readTask = ReadProviderAsync(account, cancellation.Token);
            ReleaseLeaseWhenReadCompletes(readTask, operationLease);
            operationLease = null;
            var timeoutTask = Task.Delay(_policy.ReadTimeout, _timeProvider, cancellation.Token);

            var finished = await Task.WhenAny(readTask, timeoutTask).ConfigureAwait(false);
            if (finished == readTask)
            {
                await cancellation.CancelAsync().ConfigureAwait(false);
                if (readTask.IsFaulted)
                {
                    _ = readTask.Exception;
                    return QuotaReadResult.Failed(new QuotaReadFailure(QuotaFailureKind.Transient));
                }

                if (readTask.IsCanceled)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    return QuotaReadResult.Failed(new QuotaReadFailure(QuotaFailureKind.Transient));
                }

                return await readTask.ConfigureAwait(false);
            }

            await cancellation.CancelAsync().ConfigureAwait(false);
            if (!await ObserveCleanupAsync(readTask).ConfigureAwait(false))
            {
                lock (_gate)
                {
                    _outstandingRead = new OutstandingRead(readTask, cancellation);
                }

                timeoutCancellation = null;
            }

            cancellationToken.ThrowIfCancellationRequested();
            return QuotaReadResult.Failed(new QuotaReadFailure(QuotaFailureKind.Transient));
        }
        finally
        {
            operationLease?.Dispose();
            timeoutCancellation?.Dispose();
        }
    }

    internal async Task WaitForOutstandingReadAsync()
    {
        OutstandingRead? outstanding;
        lock (_gate)
        {
            outstanding = _outstandingRead;
        }

        if (outstanding is null)
        {
            return;
        }

        await outstanding.Task.ContinueWith(
            static completed => _ = completed.Exception,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default).ConfigureAwait(false);

        lock (_gate)
        {
            if (ReferenceEquals(_outstandingRead, outstanding))
            {
                _outstandingRead = null;
            }
        }

        outstanding.Cancellation.Dispose();
    }

    private static void ReleaseLeaseWhenReadCompletes(Task readTask, IDisposable? lease)
    {
        if (lease is null)
        {
            return;
        }

        _ = readTask.ContinueWith(
            static (_, state) =>
            {
                if (state is IDisposable disposable)
                {
                    disposable.Dispose();
                }
            },
            lease,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private async Task<QuotaReadResult> ReadProviderAsync(
        QuotaAccount account,
        CancellationToken cancellationToken) =>
        await _provider.ReadQuotaAsync(account, cancellationToken).ConfigureAwait(false);

    private async Task<bool> ObserveCleanupAsync(Task task)
    {
        var cleanupTimeout = Task.Delay(_policy.CleanupGrace, _timeProvider);
        var finished = await Task.WhenAny(task, cleanupTimeout).ConfigureAwait(false);
        if (finished != task)
        {
            Observe(task);
            return false;
        }

        if (task.IsFaulted)
        {
            _ = task.Exception;
            return true;
        }

        if (!task.IsCanceled)
        {
            await task.ConfigureAwait(false);
        }

        return true;
    }

    private static void Observe(Task task) =>
        _ = task.ContinueWith(
            static completed => _ = completed.Exception,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

    private sealed record OutstandingRead(Task Task, CancellationTokenSource Cancellation);
}
