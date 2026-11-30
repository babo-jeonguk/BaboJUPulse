using BaboJUPulse.Core.Quotas;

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
    private readonly FakeProvider _provider;
    private readonly ManualTimeProvider _time;
    private readonly StateProbe _probe;
    private readonly QuotaRefreshCoordinator _coordinator;
    private bool _stopRequested;

    internal QuotaRefreshScenario(
        QuotaTestShape shape = QuotaTestShape.Default,
        QuotaFailureKind? failure = null,
        QuotaRefreshStatus waitForStatus = QuotaRefreshStatus.Ready,
        double intervalMinutes = 10,
        double staleMinutes = 30,
        double minimumManualMinutes = 2)
    {
        _start = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var account = CreateAccount();
        _provider = CreateProvider(account, CreateObservation(account, _start, shape), failure);
        _time = new ManualTimeProvider(_start);
        _probe = new StateProbe(waitForStatus);
        _coordinator = CreateCoordinator(
            account,
            _provider,
            _time,
            CreatePolicy(intervalMinutes, staleMinutes, minimumManualMinutes),
            Publish);
    }

    internal DateTimeOffset Start => _start;

    internal int Calls => _provider.Calls;

    internal bool PublishedAfterStop { get; private set; }

    internal FakeProvider Provider => _provider;

    internal void StartScenario() => _coordinator.Start();

    internal Task<QuotaAccountState> WaitAsync() => _probe.Ready.WaitAsync(TimeSpan.FromSeconds(5));

    internal bool RequestManual() => _coordinator.RequestRefresh(QuotaRefreshTrigger.Manual);

    internal bool RequestScheduled() => _coordinator.RequestRefresh(QuotaRefreshTrigger.Scheduled);

    internal QuotaAccountState GetState() => _coordinator.GetState();

    internal void Advance(TimeSpan duration) => _time.Advance(duration);

    internal void MarkStopRequested() => _stopRequested = true;

    internal async Task StopAsync()
    {
        _ = await _coordinator.StopAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
    }

    public void Dispose() => _coordinator.Dispose();

    private void Publish(QuotaAccountState state)
    {
        if (_stopRequested && state.Status == QuotaRefreshStatus.Ready)
        {
            PublishedAfterStop = true;
        }

        _probe.Observe(state);
    }

    private static FakeProvider CreateProvider(
        QuotaAccount account,
        QuotaObservation observation,
        QuotaFailureKind? failure)
    {
        var provider = new FakeProvider(account.ProviderId, observation);
        if (failure is { } kind)
        {
            provider.ReturnsFailure(kind);
        }

        return provider;
    }

    private static QuotaRefreshPolicy CreatePolicy(
        double intervalMinutes,
        double staleMinutes,
        double minimumManualMinutes) =>
        new(
            interval: TimeSpan.FromMinutes(intervalMinutes),
            staleAfter: TimeSpan.FromMinutes(staleMinutes),
            minimumManualRefreshAge: TimeSpan.FromMinutes(minimumManualMinutes));

    private static QuotaRefreshCoordinator CreateCoordinator(
        QuotaAccount account,
        FakeProvider provider,
        ManualTimeProvider time,
        QuotaRefreshPolicy policy,
        Action<QuotaAccountState> publish) =>
        new(
            account,
            provider,
            policy,
            time,
            publish,
            delay: static (_, cancellationToken) => Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken),
            jitterSample: static () => 0.5);

    private static QuotaAccount CreateAccount() =>
        new(
            QuotaAccountId.New(),
            new ProviderId("fake"),
            "Fake account",
            QuotaAuthorizationKind.DelegatedProviderLogin);

    private static QuotaObservation CreateObservation(
        QuotaAccount account,
        DateTimeOffset start,
        QuotaTestShape shape)
    {
        if (shape == QuotaTestShape.FakeSecondProvider)
        {
            return new QuotaObservation(
                account,
                new QuotaSource("Passive fake", "1.0", QuotaDeliveryMode.Passive),
                start.AddHours(-2),
                start,
                [
                    new QuotaWindow(
                        "alpha",
                        "Alpha",
                        QuotaWindowDirection.Remaining,
                        QuotaWindowValueKind.Amount,
                        42m,
                        "requests",
                        resetsAt: null,
                        duration: null),
                    new QuotaWindow(
                        "beta",
                        "Beta",
                        QuotaWindowDirection.Consumed,
                        QuotaWindowValueKind.Percent,
                        25m,
                        unit: null,
                        start.AddHours(1),
                        TimeSpan.FromHours(3)),
                ],
                bankedResets: null,
                planLabel: "Plus");
        }

        return new QuotaObservation(
            account,
            new QuotaSource("Fake provider", "1.0", QuotaDeliveryMode.OnDemand),
            start,
            start,
            [
                new QuotaWindow(
                    "codex:primary",
                    "Codex primary",
                    QuotaWindowDirection.Consumed,
                    QuotaWindowValueKind.Percent,
                    25m,
                    unit: null,
                    start.AddHours(1),
                    TimeSpan.FromHours(5)),
            ],
            bankedResets: new BankedResets(0, null),
            planLabel: "Plus");
    }

    internal sealed class FakeProvider : IQuotaProvider
    {
        private readonly QuotaObservation _observation;
        private TaskCompletionSource<QuotaReadResult>? _release;
        private QuotaFailureKind? _failure;
        private bool _blocked;
        private int _calls;

        internal FakeProvider(ProviderId providerId, QuotaObservation observation)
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
            var call = Interlocked.Increment(ref _calls);

            if (_blocked)
            {
                return _release?.Task ?? Task.FromResult(QuotaReadResult.Success(_observation));
            }

            if (_failure is { } failure)
            {
                return Task.FromResult(QuotaReadResult.Failed(new QuotaReadFailure(failure)));
            }

            return Task.FromResult(QuotaReadResult.Success(_observation));
        }
    }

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
