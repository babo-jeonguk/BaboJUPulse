namespace BaboJUPulse.Core.Preferences;

/// <summary>
/// The shared serialized-operation lifecycle used by non-secret preference documents. It
/// admits one load, save, or reset at a time, stops admission at shutdown, cancels admitted
/// work, and completes only when the admitted work actually ends. A bounded
/// <see cref="StopAsync"/> timeout is not a completion claim.
/// </summary>
internal sealed class PreferenceOperationEngine : IDisposable
{
    private readonly SemaphoreSlim _operations = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private readonly object _gate = new();
    private readonly TaskCompletionSource _operationsDrained =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _activeOperations;
    private bool _acceptingOperations = true;
    private bool _disposed;
    private int _resourcesDisposed;

    internal CancellationToken LifetimeToken => _lifetime.Token;

    internal Task Completion => _operationsDrained.Task;

    internal async Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken)
    {
        using var scope = BeginOperation(cancellationToken);
        await _operations.WaitAsync(scope.Token).ConfigureAwait(false);
        try
        {
            return await operation(scope.Token).ConfigureAwait(false);
        }
        finally
        {
            _operations.Release();
        }
    }

    internal async Task<bool> StopAsync(TimeSpan grace)
    {
        Task drained;
        lock (_gate)
        {
            _acceptingOperations = false;
            TrySignalOperationsDrainedLocked();
            drained = _operationsDrained.Task;
        }

        if (drained.IsCompleted)
        {
            return false;
        }

        try
        {
            await _lifetime.CancelAsync().ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            return false;
        }

        if (drained.IsCompleted || grace <= TimeSpan.Zero)
        {
            return !drained.IsCompleted;
        }

        var completed = await Task
            .WhenAny(drained, Task.Delay(grace))
            .ConfigureAwait(false);
        return completed != drained;
    }

    public void Dispose()
    {
        Task drained;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _acceptingOperations = false;
            TrySignalOperationsDrainedLocked();
            drained = _operationsDrained.Task;
        }

        _lifetime.Cancel();
        if (drained.IsCompleted)
        {
            DisposeResources();
            return;
        }

        _ = drained.ContinueWith(
            static (_, state) =>
            {
                if (state is PreferenceOperationEngine owner)
                {
                    owner.DisposeResources();
                }
            },
            this,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private OperationScope BeginOperation(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_disposed || !_acceptingOperations)
            {
                throw new OperationCanceledException("Preference operations have stopped.");
            }

            var linked = CancellationTokenSource.CreateLinkedTokenSource(
                _lifetime.Token,
                cancellationToken);
            _activeOperations++;
            return new OperationScope(this, linked);
        }
    }

    private void EndOperation()
    {
        lock (_gate)
        {
            _activeOperations--;
            TrySignalOperationsDrainedLocked();
        }
    }

    private void TrySignalOperationsDrainedLocked()
    {
        if (!_acceptingOperations && _activeOperations == 0)
        {
            _operationsDrained.TrySetResult();
        }
    }

    private void DisposeResources()
    {
        if (Interlocked.Exchange(ref _resourcesDisposed, 1) != 0)
        {
            return;
        }

        _operations.Dispose();
        _lifetime.Dispose();
    }

    private sealed class OperationScope : IDisposable
    {
        private readonly CancellationTokenSource _linked;
        private PreferenceOperationEngine? _owner;

        internal OperationScope(
            PreferenceOperationEngine owner,
            CancellationTokenSource linked)
        {
            _owner = owner;
            _linked = linked;
        }

        internal CancellationToken Token => _linked.Token;

        public void Dispose()
        {
            var owner = Interlocked.Exchange(ref _owner, null);
            owner?.EndOperation();
            _linked.Dispose();
        }
    }
}
