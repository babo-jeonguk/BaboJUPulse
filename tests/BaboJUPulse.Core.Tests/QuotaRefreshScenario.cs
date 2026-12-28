using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

internal enum QuotaTestShape
{
    Default,
    FakeSecondProvider,
}

/// <summary>
/// Test-only scenario for the shared refresh loop. It hides provider, clock, policy,
/// and observation construction so behavior tests cross the coordinator contract.
/// </summary>
internal sealed class QuotaRefreshScenario : IDisposable
{
    private readonly DateTimeOffset _start;
    private readonly QuotaAccount _account;
    private readonly QuotaRefreshFakeProvider _provider;
    private readonly TimeProvider _time;
    private readonly StateProbe _probe;
    private readonly TaskCompletionSource _nextReadWait = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly QuotaRefreshCoordinator _coordinator;
    private bool _stopRequested;

    internal QuotaRefreshScenario(
        QuotaTestShape shape = QuotaTestShape.Default,
        QuotaFailureKind? failure = null,
        QuotaRefreshStatus waitForStatus = QuotaRefreshStatus.Ready,
        double intervalMinutes = 10,
        double staleMinutes = 30,
        double minimumManualMinutes = 2,
        double readTimeoutMilliseconds = 30000,
        double cleanupGraceMilliseconds = 2000,
        TimeProvider? timeProvider = null,
        bool explicitManual = false)
    {
        _start = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        _account = CreateAccount();
        _provider = CreateProvider(
            _account,
            QuotaRefreshObservationFactory.Create(_account, _start, shape),
            failure);
        _time = timeProvider ?? new ManualTimeProvider(_start);
        _probe = new StateProbe(waitForStatus);
        _coordinator = CreateCoordinator(
            _account,
            _provider,
            _time,
            CreatePolicy(
                intervalMinutes,
                staleMinutes,
                minimumManualMinutes,
                readTimeoutMilliseconds,
                cleanupGraceMilliseconds),
            WaitForNextReadAsync,
            Publish,
            explicitManual);
    }

    internal DateTimeOffset Start => _start;

    internal QuotaAccount Account => _account;

    internal TimeProvider Time => _time;

    internal int Calls => _provider.Calls;

    internal bool PublishedAfterStop { get; private set; }

    internal int PublishedCount { get; private set; }

    internal QuotaRefreshFakeProvider Provider => _provider;

    internal async Task<QuotaAccountState> WaitForStatusAsync(QuotaRefreshStatus status)
    {
        for (var attempt = 0; attempt < 500; attempt++)
        {
            var state = GetState();
            if (state.Status == status)
            {
                return state;
            }

            await Task.Delay(10).ConfigureAwait(false);
        }

        throw new TimeoutException($"The quota state did not become {status}.");
    }

    internal async Task WaitForPublishedCountAsync(int count)
    {
        for (var attempt = 0; attempt < 500 && PublishedCount < count; attempt++)
        {
            await Task.Delay(10).ConfigureAwait(false);
        }

        Assert.True(PublishedCount >= count);
    }

    internal void StartScenario() => _coordinator.Start();

    internal Task<QuotaAccountState> WaitAsync() => _probe.Ready.WaitAsync(TimeSpan.FromSeconds(5));

    internal bool RequestManual() => _coordinator.RequestRefresh(QuotaRefreshTrigger.Manual);

    internal bool RequestExplicitManual() => RequestExplicitManual(out _);

    internal bool RequestExplicitManual(out QuotaAccountState? admission) =>
        _coordinator.TryRequestExplicitManual(out admission);

    internal bool Request(QuotaRefreshTrigger trigger) => _coordinator.RequestRefresh(trigger);

    internal bool RequestScheduled() => _coordinator.RequestRefresh(QuotaRefreshTrigger.Scheduled);

    internal QuotaAccountState GetState() => _coordinator.GetState();

    internal void Advance(TimeSpan duration)
    {
        if (_time is ManualTimeProvider manual)
        {
            manual.Advance(duration);
        }
    }

    /// <summary>
    /// Completes when the worker waits for its next due time. Before that, advancing the
    /// clock can make the worker read again by itself.
    /// </summary>
    internal Task WaitUntilWorkerWaitsAsync() =>
        BoundedWait.ForAsync(_nextReadWait.Task, "the worker to wait for its next due time");

    internal void MarkStopRequested() => _stopRequested = true;

    internal async Task StopAsync()
    {
        _ = await _coordinator.StopAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
    }

    public void Dispose() => _coordinator.Dispose();

    private Task WaitForNextReadAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        _ = delay;
        _nextReadWait.TrySetResult();
        return Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
    }

    private void Publish(QuotaAccountState state)
    {
        PublishedCount++;
        if (_stopRequested && state.Status == QuotaRefreshStatus.Ready)
        {
            PublishedAfterStop = true;
        }

        _probe.Observe(state);
    }

    private static QuotaRefreshFakeProvider CreateProvider(
        QuotaAccount account,
        QuotaObservation observation,
        QuotaFailureKind? failure)
    {
        var provider = new QuotaRefreshFakeProvider(account.ProviderId, observation);
        if (failure is { } kind)
        {
            provider.ReturnsFailure(kind);
        }

        return provider;
    }

    private static QuotaRefreshPolicy CreatePolicy(
        double intervalMinutes,
        double staleMinutes,
        double minimumManualMinutes,
        double readTimeoutMilliseconds,
        double cleanupGraceMilliseconds) =>
        new(
            interval: TimeSpan.FromMinutes(intervalMinutes),
            staleAfter: TimeSpan.FromMinutes(staleMinutes),
            minimumManualRefreshAge: TimeSpan.FromMinutes(minimumManualMinutes),
            readTimeout: TimeSpan.FromMilliseconds(readTimeoutMilliseconds),
            cleanupGrace: TimeSpan.FromMilliseconds(cleanupGraceMilliseconds));

    private static QuotaRefreshCoordinator CreateCoordinator(
        QuotaAccount account,
        QuotaRefreshFakeProvider provider,
        TimeProvider time,
        QuotaRefreshPolicy policy,
        Func<TimeSpan, CancellationToken, Task> delay,
        Action<QuotaAccountState> publish,
        bool explicitManual) =>
        new(
            account,
            provider,
            new QuotaRefreshCoordinatorOptions
            {
                Policy = policy,
                TimeProvider = time,
                Delay = delay,
                JitterSample = static () => 0.5,
                AllowsAutomaticRefresh = !explicitManual,
                IsExplicitManual = explicitManual,
                AllowsNotifications = !explicitManual,
            },
            publish);

    private static QuotaAccount CreateAccount() =>
        new(
            QuotaAccountId.New(),
            new ProviderId("fake"),
            "Fake account",
            QuotaAuthorizationKind.DelegatedProviderLogin);

    private sealed class StateProbe
    {
        private readonly TaskCompletionSource<QuotaAccountState> _ready =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly QuotaRefreshStatus _target;

        internal StateProbe(QuotaRefreshStatus target) => _target = target;

        internal Task<QuotaAccountState> Ready => _ready.Task;

        internal void Observe(QuotaAccountState state)
        {
            if (state.Status == _target)
            {
                _ready.TrySetResult(state);
            }
        }
    }
}
