namespace BaboJUPulse.Tray;

/// <summary>
/// Tracks coordinator admission, bounded shutdown waiting, actual work completion, and
/// one-time lifetime source disposal without blocking a thread.
/// </summary>
internal sealed class CoordinatorWorkGate : IDisposable
{
    private readonly object _gate = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly TaskCompletionSource _drained =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _activeWork;
    private bool _stopping;
    private int _resourcesDisposed;

    internal CancellationToken Token => _lifetime.Token;

    internal Task Completion => _drained.Task;

    internal bool IsStopping
    {
        get
        {
            lock (_gate)
            {
                return _stopping;
            }
        }
    }

    internal bool TryEnter()
    {
        lock (_gate)
        {
            if (_stopping)
            {
                return false;
            }

            _activeWork++;
            return true;
        }
    }

    internal void Exit()
    {
        lock (_gate)
        {
            _activeWork--;
            TrySignalDrainedLocked();
        }
    }

    internal async Task<bool> StopAsync(TimeSpan grace, Action requestClose)
    {
        ArgumentNullException.ThrowIfNull(requestClose);
        lock (_gate)
        {
            _stopping = true;
            TrySignalDrainedLocked();
        }

        try
        {
            await _lifetime.CancelAsync().ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            return false;
        }

        requestClose();
        var drained = Completion;
        if (drained.IsCompleted)
        {
            return false;
        }

        if (grace <= TimeSpan.Zero)
        {
            return true;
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
            if (_resourcesDisposed != 0)
            {
                return;
            }

            _stopping = true;
            TrySignalDrainedLocked();
            drained = _drained.Task;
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
                if (state is CoordinatorWorkGate owner)
                {
                    owner.DisposeResources();
                }
            },
            this,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private void TrySignalDrainedLocked()
    {
        if (_stopping && _activeWork == 0)
        {
            _drained.TrySetResult();
        }
    }

    private void DisposeResources()
    {
        if (Interlocked.Exchange(ref _resourcesDisposed, 1) != 0)
        {
            return;
        }

        _lifetime.Dispose();
    }
}
