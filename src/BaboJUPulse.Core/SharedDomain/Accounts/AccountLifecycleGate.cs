namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>
/// One per-Account lifecycle gate. It keeps a late release after teardown from faulting
/// and defers disposal of its semaphore until every admitted holder or waiter is gone.
/// New waits are rejected once the owning runtime set stops admitting operations.
/// </summary>
internal sealed class AccountLifecycleGate : IDisposable
{
    private readonly object _sync = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private int _pendingWaiters;
    private int _holders;
    private bool _disposeRequested;
    private bool _disposed;

    internal bool IsHeld
    {
        get
        {
            lock (_sync)
            {
                return _holders > 0;
            }
        }
    }

    internal async Task WaitAsync(CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposeRequested, this);
            _pendingWaiters++;
        }

        try
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            lock (_sync)
            {
                _pendingWaiters--;
                TryDisposeLocked();
            }

            throw;
        }

        lock (_sync)
        {
            _pendingWaiters--;
            _holders++;
        }
    }

    internal void Release()
    {
        _gate.Release();
        lock (_sync)
        {
            _holders--;
            TryDisposeLocked();
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposeRequested)
            {
                return;
            }

            _disposeRequested = true;
            TryDisposeLocked();
        }
    }

    private void TryDisposeLocked()
    {
        if (_disposeRequested &&
            _pendingWaiters == 0 &&
            _holders == 0 &&
            !_disposed)
        {
            _disposed = true;
            _gate.Dispose();
        }
    }
}
