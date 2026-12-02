namespace BaboJUPulse.Core.Quotas;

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

    internal int AvailableSlots => _slots.CurrentCount;

    public async Task<IDisposable> AcquireAsync(CancellationToken cancellationToken)
    {
        await _slots.WaitAsync(cancellationToken).ConfigureAwait(false);
        return new Lease(_slots);
    }

    public void Dispose() => _slots.Dispose();

    private sealed class Lease : IDisposable
    {
        private SemaphoreSlim? _slots;

        internal Lease(SemaphoreSlim slots) => _slots = slots;

        public void Dispose()
        {
            var slots = Interlocked.Exchange(ref _slots, null);
            slots?.Release();
        }
    }
}
