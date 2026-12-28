using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

internal sealed class QuotaRefreshFakeProvider : IQuotaProvider
{
    private readonly QuotaObservation _observation;
    private readonly Queue<QuotaObservation> _queued = new();
    private readonly object _callGate = new();
    private readonly List<(int Count, TaskCompletionSource Completion)> _callWaiters = [];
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

    internal void ReleaseSuccess() => ReleaseSuccess(_observation);

    internal void ReleaseSuccess(QuotaObservation observation)
    {
        _blocked = false;
        _release?.TrySetResult(QuotaReadResult.Success(observation));
    }

    internal async Task WaitForCallsAsync(int count)
    {
        TaskCompletionSource completion;
        lock (_callGate)
        {
            if (Calls >= count)
            {
                return;
            }

            completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _callWaiters.Add((count, completion));
        }

        try
        {
            await completion.Task.WaitAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            throw new TimeoutException($"The provider did not reach {count} calls within 30 seconds.");
        }

        Assert.True(Calls >= count);
    }

    public Task<QuotaReadResult> ReadQuotaAsync(QuotaAccount account, CancellationToken cancellationToken)
    {
        _ = account;
        _ = cancellationToken;
        var calls = Interlocked.Increment(ref _calls);
        lock (_callGate)
        {
            for (var index = _callWaiters.Count - 1; index >= 0; index--)
            {
                if (_callWaiters[index].Count > calls)
                {
                    continue;
                }

                _callWaiters[index].Completion.TrySetResult();
                _callWaiters.RemoveAt(index);
            }
        }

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
