using BaboJUPulse.Core.SharedDomain.Notifications;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class QuotaManualRefreshAdmissionTests
{
    [Fact]
    public async Task ExplicitManualStartPublishesNotCheckedAndPerformsNoRead()
    {
        using var scenario = new ManualRefreshScenario();
        scenario.Start();

        var state = scenario.GetState();
        Assert.Equal(QuotaRefreshStatus.NotChecked, state.Status);
        Assert.True(state.CanRequestManualRefresh);
        Assert.True(state.IsExplicitManual);
        Assert.False(scenario.Request(QuotaRefreshTrigger.Startup));
        Assert.False(scenario.Request(QuotaRefreshTrigger.Scheduled));
        Assert.False(scenario.Request(QuotaRefreshTrigger.PopupOpen));
        Assert.False(scenario.Request(QuotaRefreshTrigger.Manual));
        await scenario.WaitForNoAdditionalCallsAsync();
        Assert.Equal(0, scenario.Calls);

        await scenario.StopAsync();
    }

    [Fact]
    public async Task AdmissionSnapshotIsBusyBeforeWorkerEvenWhenProviderCompletesImmediately()
    {
        using var scenario = new ManualRefreshScenario();
        scenario.Start();

        Assert.True(scenario.RequestManual(out var admission));

        Assert.NotNull(admission);
        Assert.Equal(QuotaRefreshStatus.Refreshing, admission.Status);
        Assert.False(admission.CanRequestManualRefresh);
        Assert.Null(admission.LastAttemptAt);
        Assert.True(admission.IsExplicitManual);
        Assert.False(admission.IsNotificationEligible);

        var ready = await scenario.WaitForStatusAsync(QuotaRefreshStatus.Ready);
        Assert.NotNull(ready.Observation);
        Assert.Equal(1, scenario.Calls);

        await scenario.StopAsync();
    }

    [Fact]
    public async Task OneRequestStartsExactlyOneRead()
    {
        using var scenario = new ManualRefreshScenario();
        scenario.Start();

        Assert.True(scenario.RequestManual(out var admission));
        Assert.NotNull(admission);
        await scenario.Provider.WaitForCallsAsync(1);

        var ready = await scenario.WaitForStatusAsync(QuotaRefreshStatus.Ready);
        Assert.NotNull(ready.Observation);
        Assert.True(ready.IsExplicitManual);
        Assert.False(ready.IsNotificationEligible);

        scenario.Advance(TimeSpan.FromHours(1));
        await scenario.WaitForNoAdditionalCallsAsync();
        Assert.Equal(1, scenario.Calls);

        await scenario.StopAsync();
    }

    [Fact]
    public async Task ASecondRequestWhilePendingOrActiveIsIgnoredAndNotQueued()
    {
        using var scenario = new ManualRefreshScenario();
        scenario.Provider.Blocks();
        scenario.Start();

        Assert.True(scenario.RequestManual(out var firstAdmission));
        Assert.NotNull(firstAdmission);
        Assert.False(scenario.RequestManual(out var rejectedAdmission));
        Assert.Null(rejectedAdmission);
        await scenario.Provider.WaitForCallsAsync(1);
        Assert.False(scenario.RequestManual(out var activeAdmission));
        Assert.Null(activeAdmission);

        scenario.Provider.ReleaseSuccess();
        await scenario.WaitForStatusAsync(QuotaRefreshStatus.Ready);
        await scenario.WaitForNoAdditionalCallsAsync();
        Assert.Equal(1, scenario.Calls);

        await scenario.StopAsync();
    }

    [Fact]
    public async Task TooEarlyRequestIsRejectedThenALaterEligibleRequestIsAdmitted()
    {
        using var scenario = new ManualRefreshScenario();
        scenario.Start();

        Assert.True(scenario.RequestManual(out _));
        await scenario.WaitForStatusAsync(QuotaRefreshStatus.Ready);

        Assert.False(scenario.GetState().CanRequestManualRefresh);
        Assert.False(scenario.RequestManual(out var earlyAdmission));
        Assert.Null(earlyAdmission);
        scenario.Advance(TimeSpan.FromMinutes(2));
        Assert.True(scenario.GetState().CanRequestManualRefresh);
        Assert.True(scenario.RequestManual(out var laterAdmission));
        Assert.NotNull(laterAdmission);
        await scenario.Provider.WaitForCallsAsync(2);

        await scenario.StopAsync();
    }

    [Fact]
    public async Task SimultaneousClicksReserveOneAttemptThroughWorkerTake()
    {
        using var scenario = new ManualRefreshScenario();
        scenario.Provider.Blocks();
        scenario.Start();

        var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstTask = Task.Run(async () =>
        {
            await barrier.Task;
            var admitted = scenario.RequestManual(out var admission);
            return (admitted, admission);
        });
        var secondTask = Task.Run(async () =>
        {
            await barrier.Task;
            var admitted = scenario.RequestManual(out var admission);
            return (admitted, admission);
        });
        barrier.SetResult();
        var results = await Task.WhenAll(firstTask, secondTask);

        var winner = Assert.Single(results, result => result.admitted);
        Assert.NotNull(winner.admission);
        Assert.Equal(QuotaRefreshStatus.Refreshing, winner.admission.Status);
        Assert.Null(winner.admission.LastAttemptAt);
        var loser = Assert.Single(results, result => !result.admitted);
        Assert.Null(loser.admission);
        await scenario.Provider.WaitForCallsAsync(1);
        Assert.False(scenario.RequestManual(out _));
        await scenario.WaitForNoAdditionalCallsAsync();
        Assert.Equal(1, scenario.Calls);

        scenario.Provider.ReleaseSuccess();
        await scenario.WaitForStatusAsync(QuotaRefreshStatus.Ready);
        await scenario.StopAsync();
    }

    [Fact]
    public async Task TerminalPublicationMatchesReentrantGetStateAndZeroAgeEligibility()
    {
        using var scenario = new ManualRefreshScenario(minimumManualMinutes: 0);
        QuotaAccountState? terminal = null;
        QuotaAccountState? nextAdmission = null;
        var terminalMatches = false;
        var nextAdmitted = false;
        var terminalSeen = false;
        scenario.OnPublish = state =>
        {
            if (terminalSeen || state.Status != QuotaRefreshStatus.Ready)
            {
                return;
            }

            terminalSeen = true;
            terminal = state;
            var current = scenario.Coordinator.GetState();
            terminalMatches = current.Status == state.Status &&
                current.CanRequestManualRefresh == state.CanRequestManualRefresh &&
                current.IsExplicitManual == state.IsExplicitManual &&
                current.IsNotificationEligible == state.IsNotificationEligible &&
                current.IsSuspended == state.IsSuspended &&
                current.LastAttemptAt == state.LastAttemptAt;
            nextAdmitted = scenario.Coordinator.TryRequestExplicitManual(out nextAdmission);
        };
        scenario.Start();

        Assert.True(scenario.RequestManual(out var firstAdmission));
        Assert.NotNull(firstAdmission);
        await scenario.Provider.WaitForCallsAsync(2);
        await scenario.WaitForStatusAsync(QuotaRefreshStatus.Ready);

        Assert.True(terminalSeen);
        Assert.NotNull(terminal);
        Assert.True(terminal.CanRequestManualRefresh);
        Assert.True(terminalMatches);
        Assert.True(nextAdmitted);
        Assert.NotNull(nextAdmission);
        Assert.Equal(QuotaRefreshStatus.Refreshing, nextAdmission.Status);
        Assert.False(nextAdmission.CanRequestManualRefresh);
        await scenario.WaitForNoAdditionalCallsAsync();
        Assert.Equal(2, scenario.Calls);

        await scenario.StopAsync();
    }

    [Fact]
    public async Task BoundedOutstandingReadStillRejectsAfterLogicalTerminal()
    {
        using var scenario = new ManualRefreshScenario(
            minimumManualMinutes: 0,
            readTimeoutMilliseconds: 50,
            cleanupGraceMilliseconds: 20);
        scenario.Provider.Blocks();
        scenario.Start();
        Assert.True(scenario.RequestManual(out _));
        await scenario.Provider.WaitForCallsAsync(1);
        await scenario.WaitForTimerAsync(TimeSpan.FromMilliseconds(50));
        scenario.Advance(TimeSpan.FromMilliseconds(50));
        await scenario.WaitForTimerAsync(TimeSpan.FromMilliseconds(20));
        scenario.Advance(TimeSpan.FromMilliseconds(20));

        var failed = await scenario.WaitForStatusAsync(QuotaRefreshStatus.TransientFailure);
        Assert.False(failed.CanRequestManualRefresh);
        Assert.False(scenario.RequestManual(out var secondAdmission));
        Assert.Null(secondAdmission);
        await scenario.WaitForNoAdditionalCallsAsync();
        Assert.Equal(1, scenario.Calls);

        // Past the backoff, only the provider read that is still running blocks a new one.
        var retryAt = failed.NextRefreshAt ??
            throw new InvalidOperationException("The failed attempt must have a next due time.");
        scenario.Advance(retryAt - scenario.Now);
        Assert.False(scenario.GetState().CanRequestManualRefresh);
        Assert.False(scenario.RequestManual(out var thirdAdmission));
        Assert.Null(thirdAdmission);
        Assert.Equal(1, scenario.Calls);

        scenario.Provider.ReleaseSuccess();
        await BoundedWait.UntilAsync(
            () => scenario.GetState().CanRequestManualRefresh,
            "the timed-out read to end");
        Assert.Equal(1, scenario.Calls);
        Assert.True(scenario.RequestManual(out _));
        await scenario.Provider.WaitForCallsAsync(2);
        await scenario.StopAsync();
    }

    [Fact]
    public async Task StopWinsOrCancelsAnAlreadyReservedAttemptWithoutASecondWakeRead()
    {
        using var scenario = new ManualRefreshScenario();
        Task<QuotaRefreshShutdownResult>? stopTask = null;
        var stopIssued = false;
        scenario.OnPublish = state =>
        {
            if (!stopIssued &&
                state.Status == QuotaRefreshStatus.Refreshing &&
                state.LastAttemptAt is null)
            {
                stopIssued = true;
                stopTask = scenario.Coordinator.StopAsync(TimeSpan.FromSeconds(1));
            }
        };
        scenario.Start();

        Assert.True(scenario.RequestManual(out var admission));
        Assert.NotNull(admission);
        Assert.True(stopIssued);
        if (stopTask is not { } stop)
        {
            throw new InvalidOperationException("The stop request was not captured.");
        }

        _ = await BoundedWait.ForAsync(stop, "the coordinator stop");
        await scenario.WaitForNoAdditionalCallsAsync();
        Assert.Equal(0, scenario.Calls);
        var state = scenario.GetState();
        Assert.NotEqual(QuotaRefreshStatus.Refreshing, state.Status);
        Assert.False(state.CanRequestManualRefresh);
    }

    [Fact]
    public async Task CanceledAttemptRestoresRetainedStatusWithoutPublishingAfterStop()
    {
        using var scenario = new ManualRefreshScenario();
        scenario.Start();
        Assert.True(scenario.RequestManual(out _));
        await scenario.WaitForStatusAsync(QuotaRefreshStatus.Ready);
        scenario.Advance(TimeSpan.FromMinutes(2));
        scenario.Provider.Blocks();

        Assert.True(scenario.RequestManual(out _));
        await scenario.Provider.WaitForCallsAsync(2);
        await scenario.WaitForStatusAsync(QuotaRefreshStatus.Refreshing);
        scenario.MarkStopRequested();
        var stopTask = scenario.StopAsync();
        scenario.Provider.ReleaseSuccess();
        await BoundedWait.ForAsync(stopTask, "the canceled attempt stop");

        Assert.False(scenario.PublishedAfterStop);
        var restored = scenario.GetState();
        Assert.Equal(QuotaRefreshStatus.Ready, restored.Status);
        Assert.False(restored.CanRequestManualRefresh);
        Assert.Equal(2, scenario.Calls);
    }

    [Fact]
    public async Task FailedManualReadRetainsThePriorObservationAndDoesNotRetry()
    {
        using var scenario = new ManualRefreshScenario();
        scenario.Start();
        Assert.True(scenario.RequestManual(out _));
        var ready = await scenario.WaitForStatusAsync(QuotaRefreshStatus.Ready);
        Assert.NotNull(ready.Observation);

        scenario.Advance(TimeSpan.FromMinutes(2));
        scenario.Provider.ReturnsFailure(QuotaFailureKind.Transient);
        Assert.True(scenario.RequestManual(out _));
        var failed = await scenario.WaitForStatusAsync(QuotaRefreshStatus.TransientFailure);

        Assert.NotNull(failed.Observation);
        Assert.Equal(ready.Observation.AcquiredAt, failed.Observation.AcquiredAt);
        Assert.Equal(ready.Observation.ObservedAt, failed.Observation.ObservedAt);
        Assert.Equal(2, scenario.Calls);

        scenario.Advance(TimeSpan.FromHours(1));
        await scenario.WaitForNoAdditionalCallsAsync();
        Assert.Equal(2, scenario.Calls);

        await scenario.StopAsync();
    }

    [Fact]
    public void AnAutomaticCoordinatorCannotUseTheExplicitManualReservation()
    {
        using var scenario = new ManualRefreshScenario(automatic: true);

        Assert.False(scenario.IsExplicitManual);
        Assert.False(scenario.RequestManual(out var admission));
        Assert.Null(admission);
        Assert.Equal(0, scenario.Calls);
    }

    [Fact]
    public async Task AStoppedCoordinatorStartsNothing()
    {
        using var scenario = new ManualRefreshScenario();
        scenario.Start();
        await scenario.StopAsync();

        Assert.False(scenario.RequestManual(out var admission));
        Assert.Null(admission);
        await scenario.WaitForNoAdditionalCallsAsync();
        Assert.Equal(0, scenario.Calls);
    }

    [Fact]
    public async Task AStoppedOldCoordinatorStartsNothingWhileTheNewCoordinatorReadsOnce()
    {
        using var oldScenario = new ManualRefreshScenario();
        oldScenario.Start();
        await oldScenario.StopAsync();

        using var newScenario = new ManualRefreshScenario();
        newScenario.Start();
        Assert.False(oldScenario.RequestManual(out var oldAdmission));
        Assert.Null(oldAdmission);
        await oldScenario.WaitForNoAdditionalCallsAsync();
        Assert.Equal(0, oldScenario.Calls);

        Assert.True(newScenario.RequestManual(out var admission));
        Assert.NotNull(admission);
        await newScenario.Provider.WaitForCallsAsync(1);
        await newScenario.WaitForStatusAsync(QuotaRefreshStatus.Ready);
        Assert.Equal(1, newScenario.Calls);

        await newScenario.StopAsync();
    }

    [Fact]
    public async Task ManualSourceIsNotEligibleForQuotaOrRecoveryAlerts()
    {
        using var scenario = new ManualRefreshScenario();
        scenario.Start();
        Assert.True(scenario.RequestManual(out _));
        var state = await scenario.WaitForStatusAsync(QuotaRefreshStatus.Ready);

        Assert.False(QuotaNotificationLookup.IsEligible(state));

        await scenario.StopAsync();
    }
}

internal sealed class ManualRefreshScenario : IDisposable
{
    private readonly DateTimeOffset _start =
        new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly QuotaAccount _account;
    private readonly ManualTimeProvider _time;
    private readonly QuotaRefreshFakeProvider _provider;
    private readonly QuotaRefreshCoordinator _coordinator;
    private readonly object _publicationGate = new();
    private readonly List<QuotaAccountState> _publications = [];
    private bool _publishedAfterStop;
    private bool _stopRequested;

    internal ManualRefreshScenario(
        bool automatic = false,
        int minimumManualMinutes = 2,
        int readTimeoutMilliseconds = 30000,
        int cleanupGraceMilliseconds = 2000)
    {
        _time = new ManualTimeProvider(_start);
        _account = CreateAccount();
        _provider = CreateProvider(_account, _start);
        _coordinator = CreateCoordinator(
            _account,
            _provider,
            _time,
            automatic,
            minimumManualMinutes,
            readTimeoutMilliseconds,
            cleanupGraceMilliseconds);
    }

    private static QuotaAccount CreateAccount() =>
        new(
            QuotaAccountId.New(),
            new ProviderId("fake"),
            "Manual fake",
            QuotaAuthorizationKind.DelegatedProviderLogin);

    private static QuotaRefreshFakeProvider CreateProvider(
        QuotaAccount account,
        DateTimeOffset start) =>
        new(
            account.ProviderId,
            QuotaRefreshObservationFactory.Create(account, start, QuotaTestShape.Default));

    private QuotaRefreshCoordinator CreateCoordinator(
        QuotaAccount account,
        QuotaRefreshFakeProvider provider,
        ManualTimeProvider time,
        bool automatic,
        int minimumManualMinutes,
        int readTimeoutMilliseconds,
        int cleanupGraceMilliseconds) =>
        new(
            account,
            provider,
            new QuotaRefreshCoordinatorOptions
            {
                Policy = CreatePolicy(minimumManualMinutes, readTimeoutMilliseconds, cleanupGraceMilliseconds),
                TimeProvider = time,
                Delay = static (_, cancellationToken) =>
                    Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken),
                JitterSample = static () => 0.5,
                AllowsAutomaticRefresh = automatic,
                IsExplicitManual = !automatic,
                AllowsNotifications = automatic,
            },
            Publish);

    private static QuotaRefreshPolicy CreatePolicy(
        int minimumManualMinutes,
        int readTimeoutMilliseconds,
        int cleanupGraceMilliseconds) =>
        new(
            interval: TimeSpan.FromMinutes(10),
            staleAfter: TimeSpan.FromMinutes(30),
            minimumManualRefreshAge: TimeSpan.FromMinutes(minimumManualMinutes),
            readTimeout: TimeSpan.FromMilliseconds(readTimeoutMilliseconds),
            cleanupGrace: TimeSpan.FromMilliseconds(cleanupGraceMilliseconds));

    internal QuotaRefreshCoordinator Coordinator => _coordinator;

    internal QuotaRefreshFakeProvider Provider => _provider;

    internal int Calls => _provider.Calls;

    internal DateTimeOffset Now => _time.GetUtcNow();

    internal bool IsExplicitManual => _coordinator.IsExplicitManual;

    internal bool PublishedAfterStop
    {
        get
        {
            lock (_publicationGate)
            {
                return _publishedAfterStop;
            }
        }
    }

    internal Action<QuotaAccountState>? OnPublish { get; set; }

    internal void Start() => _coordinator.Start();

    internal bool RequestManual() => RequestManual(out _);

    internal bool RequestManual(out QuotaAccountState? admission) =>
        _coordinator.TryRequestExplicitManual(out admission);

    internal bool Request(QuotaRefreshTrigger trigger) =>
        _coordinator.RequestRefresh(trigger);

    internal QuotaAccountState GetState() => _coordinator.GetState();

    internal void Advance(TimeSpan duration) => _time.Advance(duration);

    internal void MarkStopRequested() => _stopRequested = true;

    internal async Task<QuotaAccountState> WaitForStatusAsync(QuotaRefreshStatus status)
    {
        QuotaAccountState? found = null;
        await BoundedWait.UntilAsync(
            () => (found = GetState()).Status == status,
            $"the quota state to become {status}");
        return found ?? throw new InvalidOperationException("The quota state was not captured.");
    }

    internal Task WaitForTimerAsync(TimeSpan dueIn) =>
        BoundedWait.UntilAsync(
            () => _time.HasPendingTimer(dueIn),
            $"the coordinator timer due in {dueIn}");

    internal async Task WaitForNoAdditionalCallsAsync()
    {
        var before = _provider.Calls;
        await Task.Delay(100).ConfigureAwait(false);
        Assert.Equal(before, _provider.Calls);
    }

    internal async Task StopAsync()
    {
        _ = await BoundedWait.ForAsync(
            _coordinator.StopAsync(TimeSpan.FromSeconds(1)),
            "the coordinator stop").ConfigureAwait(false);
    }

    public void Dispose() => _coordinator.Dispose();

    private void Publish(QuotaAccountState state)
    {
        lock (_publicationGate)
        {
            if (_stopRequested)
            {
                _publishedAfterStop = true;
            }

            _publications.Add(state);
        }

        OnPublish?.Invoke(state);
    }
}
