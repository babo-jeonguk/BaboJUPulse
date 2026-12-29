namespace BaboJUPulse.Core.Presentation.Settings;

/// <summary>
/// Tracks coordinator admission, bounded shutdown waiting, actual work completion, and
/// one-time lifetime source disposal without blocking a thread. The shutdown deadline
/// starts at admission, the dialog close request is issued promptly, cancellation has a
/// single owner shared by Stop and Dispose, and cancellation callbacks are tracked
/// separately from the bounded stop result.
/// </summary>
internal sealed class CoordinatorWorkGate : IDisposable
{
    private readonly TimeProvider _timeProvider;
    private readonly object _gate = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly TaskCompletionSource _drained =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task? _cancellationTask;
    private int _activeWork;
    private bool _stopping;
    private bool _cancellationStarted;
    private bool _cancellationPending;
    private bool _disposed;
    private int _resourcesDisposed;

    internal CoordinatorWorkGate(TimeProvider? timeProvider = null) =>
        _timeProvider = timeProvider ?? TimeProvider.System;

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
        var deadline = grace > TimeSpan.Zero ? Task.Delay(grace, _timeProvider) : Task.CompletedTask;
        var startCancellation = false;
        lock (_gate)
        {
            _stopping = true;
            if (!_cancellationStarted)
            {
                _cancellationStarted = true;
                _cancellationPending = true;
                startCancellation = true;
            }

            TrySignalDrainedLocked();
        }

        try
        {
            requestClose();
        }
        finally
        {
            if (startCancellation)
            {
                StartCancellation();
            }
        }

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
            .WhenAny(drained, deadline)
            .ConfigureAwait(false);
        return completed != drained;
    }

    public void Dispose()
    {
        Task drained;
        var startCancellation = false;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _stopping = true;
            if (!_cancellationStarted)
            {
                _cancellationStarted = true;
                _cancellationPending = true;
                startCancellation = true;
            }

            TrySignalDrainedLocked();
            drained = _drained.Task;
        }

        try
        {
            if (startCancellation)
            {
                StartCancellation();
            }
        }
        finally
        {
            if (drained.IsCompleted)
            {
                DisposeResources();
            }
            else
            {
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
        }
    }

    private void StartCancellation()
    {
        Task cancellation = Task.CompletedTask;
        try
        {
            try
            {
                cancellation = _lifetime.CancelAsync();
            }
            catch (ObjectDisposedException)
            {
                cancellation = Task.CompletedTask;
            }
        }
        finally
        {
            PublishCancellation(cancellation);
        }
    }

    private void PublishCancellation(Task cancellation)
    {
        lock (_gate)
        {
            _cancellationPending = false;
            _cancellationTask = cancellation;
        }

        _ = cancellation.ContinueWith(
            static (task, state) =>
            {
                _ = task.Exception;
                if (state is CoordinatorWorkGate owner)
                {
                    owner.OnCancellationCompleted();
                }
            },
            this,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

        lock (_gate)
        {
            TrySignalDrainedLocked();
        }
    }

    private void OnCancellationCompleted()
    {
        lock (_gate)
        {
            TrySignalDrainedLocked();
        }
    }

    private void TrySignalDrainedLocked()
    {
        if (_stopping &&
            !_cancellationPending &&
            _activeWork == 0 &&
            (_cancellationTask is null || _cancellationTask.IsCompleted))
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
