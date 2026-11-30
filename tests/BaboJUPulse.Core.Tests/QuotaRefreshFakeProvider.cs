using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

internal sealed class QuotaRefreshFakeProvider : IQuotaProvider
{
    private readonly QuotaObservation _observation;
    private readonly Queue<QuotaObservation> _queued = new();
    private TaskCompletionSource<QuotaReadResult>? _release;
    private bool _throws;
    private bool _throwsSynchronously;
    private QuotaFailureKind? _failure;
    private bool _blocked;
    private int _calls;

    internal QuotaRefreshFakeProvider(ProviderId providerId, QuotaObservation observation)
    {
        ProviderId = providerId;
        _observation = observation;
    }

    public ProviderId ProviderId { get; }

    internal int Calls => Volatile.Read(ref _calls);

    internal void ReturnsSuccess()
    {
        _failure = null;
        _blocked = false;
    }

    internal void ReturnsFailure(QuotaFailureKind kind)
    {
        _failure = kind;
        _blocked = false;
    }

    internal void EnqueueObservation(QuotaObservation observation) => _queued.Enqueue(observation);

    internal void ThrowsUnexpectedException() => _throws = true;

    internal void ThrowsSynchronously() => _throwsSynchronously = true;

    internal void Blocks()
    {
        _blocked = true;
        _release = new TaskCompletionSource<QuotaReadResult>(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    internal void ReleaseSuccess()
    {
        _blocked = false;
        _release?.TrySetResult(QuotaReadResult.Success(_observation));
    }

    internal async Task WaitForCallsAsync(int count)
    {
        for (var attempt = 0; attempt < 500 && Calls < count; attempt++)
        {
            await Task.Delay(10).ConfigureAwait(false);
        }

        Assert.True(Calls >= count);
    }

    public Task<QuotaReadResult> ReadQuotaAsync(QuotaAccount account, CancellationToken cancellationToken)
    {
        _ = account;
        _ = cancellationToken;
        _ = Interlocked.Increment(ref _calls);

        if (_throwsSynchronously)
        {
            throw new InvalidOperationException("Synchronous test provider failure.");
        }

        if (_blocked)
        {
            return _release?.Task ?? Task.FromResult(QuotaReadResult.Success(_observation));
        }

        if (_throws)
        {
            return Task.FromException<QuotaReadResult>(new InvalidOperationException("Unexpected test provider failure."));
        }

        if (_failure is { } failure)
        {
            return Task.FromResult(QuotaReadResult.Failed(new QuotaReadFailure(failure)));
        }

        var observation = _queued.Count > 0 ? _queued.Dequeue() : _observation;
        return Task.FromResult(QuotaReadResult.Success(observation));
    }
}
