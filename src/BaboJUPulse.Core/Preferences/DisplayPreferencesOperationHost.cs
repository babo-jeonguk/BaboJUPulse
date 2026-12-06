namespace BaboJUPulse.Core.Preferences;

/// <summary>
/// Owns and serializes display-preference load, save, and reset operations. Initial load
/// and settings commits cannot overlap, and shutdown closes admission, cancels admitted
/// work, and exposes <see cref="Completion"/> so the application-lifetime collection owner
/// is retained until any filesystem work actually ends or the process terminates.
/// </summary>
public sealed class DisplayPreferencesOperationHost : IDisposable
{
    private readonly DisplayPreferencesStore _store;
    private readonly SemaphoreSlim _operations = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private readonly object _gate = new();
    private readonly TaskCompletionSource _operationsDrained =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _activeOperations;
    private bool _acceptingOperations = true;
    private bool _disposed;
    private int _resourcesDisposed;

    public DisplayPreferencesOperationHost()
        : this(new DisplayPreferencesStore())
    {
    }

    internal DisplayPreferencesOperationHost(DisplayPreferencesStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
    }

    /// <summary>
    /// The token is captured by the caller before disposal and cancelled when shutdown
    /// stops admission. Reading the token after <see cref="Dispose"/> is not supported.
    /// </summary>
    public CancellationToken LifetimeToken => _lifetime.Token;

    /// <summary>
    /// Completes only after every admitted load, save, or reset has actually ended. The
    /// bounded <see cref="StopAsync"/> result does not satisfy this separately.
    /// </summary>
    public Task Completion => _operationsDrained.Task;

    public Task<DisplayPreferencesLoadResult> LoadAsync(CancellationToken cancellationToken) =>
        ExecuteAsync(token => _store.LoadAsync(token), cancellationToken);

    public Task<DisplayPreferencesStoreResult> SaveAsync(
        DisplayPreferences preferences,
        CancellationToken cancellationToken) =>
        ExecuteAsync(token => _store.SaveAsync(preferences, token), cancellationToken);

    public Task<DisplayPreferencesStoreResult> ResetAsync(CancellationToken cancellationToken) =>
        ExecuteAsync(_store.ResetAsync, cancellationToken);

    /// <summary>
    /// Stops admission and cancels admitted work. Returns true when admitted operations
    /// did not end within <paramref name="grace"/>; <see cref="Completion"/> still tracks
    /// their actual end so ownership is not released early.
    /// </summary>
    public async Task<bool> StopAsync(TimeSpan grace)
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
            // A concurrent Dispose won the drain race and released the lifetime source.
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
                if (state is DisplayPreferencesOperationHost owner)
                {
                    owner.DisposeResources();
                }
            },
            this,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private async Task<T> ExecuteAsync<T>(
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

    private OperationScope BeginOperation(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_disposed || !_acceptingOperations)
            {
                throw new OperationCanceledException("Display preference operations have stopped.");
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
        private DisplayPreferencesOperationHost? _owner;

        internal OperationScope(
            DisplayPreferencesOperationHost owner,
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
