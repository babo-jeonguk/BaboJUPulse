namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// Bounds owned provider work without exposing a scheduler. A slot is released only
/// when the operation actually finishes.
/// </summary>
public interface IProviderOperationLimiter
{
    Task<IDisposable> AcquireAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Bounds the number of simultaneous owned provider operations across Accounts. A slot
/// is held for the actual lifetime of an operation, including a timed-out read that is
/// still running and owned by a retired coordinator. The limiter is a resource guard,
/// not a priority scheduler.
/// </summary>
internal sealed class ProviderOperationLimiter : IProviderOperationLimiter, IDisposable
{
    public const int DefaultMaximumConcurrentOperations = 4;

    private readonly SemaphoreSlim _slots;
    private readonly object _gate = new();
    private int _pendingAcquires;
    private int _outstandingLeases;
    private bool _disposeRequested;
    private bool _disposedSlots;

    internal ProviderOperationLimiter(int maximumConcurrentOperations)
    {
        if (maximumConcurrentOperations < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maximumConcurrentOperations),
                "The provider operation bound must be positive.");
        }

        _slots = new SemaphoreSlim(maximumConcurrentOperations, maximumConcurrentOperations);
    }

    internal ProviderOperationLimiter()
        : this(DefaultMaximumConcurrentOperations)
    {
    }

    internal int AvailableSlots
    {
        get
        {
            lock (_gate)
            {
                return _disposedSlots ? 0 : _slots.CurrentCount;
            }
        }
    }

    public async Task<IDisposable> AcquireAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposeRequested, this);
            _pendingAcquires++;
        }

        try
        {
            await _slots.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            lock (_gate)
            {
                _pendingAcquires--;
                TryDisposeSlotsLocked();
            }

            throw;
        }

        lock (_gate)
        {
            _pendingAcquires--;
            _outstandingLeases++;
        }

        return new Lease(this);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposeRequested)
            {
                return;
            }

            _disposeRequested = true;
            TryDisposeSlotsLocked();
        }
    }

    private void ReleaseLease()
    {
        // The semaphore is still alive because it is disposed only after the last
        // outstanding lease has released it. A timed-out shutdown therefore cannot turn
        // a late read completion into an ObjectDisposedException.
        _slots.Release();
        lock (_gate)
        {
            _outstandingLeases--;
            TryDisposeSlotsLocked();
        }
    }

    private void TryDisposeSlotsLocked()
    {
        if (_disposeRequested &&
            _pendingAcquires == 0 &&
            _outstandingLeases == 0 &&
            !_disposedSlots)
        {
            _disposedSlots = true;
            _slots.Dispose();
        }
    }

    private sealed class Lease : IDisposable
    {
        private ProviderOperationLimiter? _owner;

        internal Lease(ProviderOperationLimiter owner) => _owner = owner;

        public void Dispose()
        {
            var owner = Interlocked.Exchange(ref _owner, null);
            owner?.ReleaseLease();
        }
    }
}
