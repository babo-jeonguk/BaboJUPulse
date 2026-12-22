using BaboJUPulse.Core.Notifications;
using BaboJUPulse.Core.Quotas;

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
    public async Task OneRequestStartsExactlyOneRead()
    {
        using var scenario = new ManualRefreshScenario();
        scenario.Start();

        Assert.True(scenario.RequestManual());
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

        Assert.True(scenario.RequestManual());
        Assert.False(scenario.RequestManual());
        await scenario.Provider.WaitForCallsAsync(1);
        Assert.False(scenario.RequestManual());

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

        Assert.True(scenario.RequestManual());
        await scenario.WaitForStatusAsync(QuotaRefreshStatus.Ready);

        Assert.False(scenario.GetState().CanRequestManualRefresh);
        Assert.False(scenario.RequestManual());
        scenario.Advance(TimeSpan.FromMinutes(2));
        Assert.True(scenario.GetState().CanRequestManualRefresh);
        Assert.True(scenario.RequestManual());
        await scenario.Provider.WaitForCallsAsync(2);

        await scenario.StopAsync();
    }

    [Fact]
    public async Task SimultaneousRequestsAdmitExactlyOneAttempt()
    {
        using var scenario = new ManualRefreshScenario();
        scenario.Start();

        var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstTask = Task.Run(async () =>
        {
            await barrier.Task;
            return scenario.RequestManual();
        });
        var secondTask = Task.Run(async () =>
        {
            await barrier.Task;
            return scenario.RequestManual();
        });
        barrier.SetResult();
        var results = await Task.WhenAll(firstTask, secondTask);

        Assert.Single(results, admitted => admitted);
        await scenario.Provider.WaitForCallsAsync(1);
        await scenario.WaitForNoAdditionalCallsAsync();
        Assert.Equal(1, scenario.Calls);

        await scenario.StopAsync();
    }

    [Fact]
    public async Task FailedManualReadRetainsThePriorObservationAndDoesNotRetry()
    {
        using var scenario = new ManualRefreshScenario();
        scenario.Start();
        Assert.True(scenario.RequestManual());
        var ready = await scenario.WaitForStatusAsync(QuotaRefreshStatus.Ready);
        Assert.NotNull(ready.Observation);

        scenario.Advance(TimeSpan.FromMinutes(2));
        scenario.Provider.ReturnsFailure(QuotaFailureKind.Transient);
        Assert.True(scenario.RequestManual());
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
        Assert.False(scenario.RequestManual());
        Assert.Equal(0, scenario.Calls);
    }

    [Fact]
    public async Task AStoppedCoordinatorStartsNothing()
    {
        using var scenario = new ManualRefreshScenario();
        scenario.Start();
        await scenario.StopAsync();

        Assert.False(scenario.RequestManual());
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
        Assert.False(oldScenario.RequestManual());
        await oldScenario.WaitForNoAdditionalCallsAsync();
        Assert.Equal(0, oldScenario.Calls);

        Assert.True(newScenario.RequestManual());
        await newScenario.Provider.WaitForCallsAsync(1);
        await newScenario.WaitForStatusAsync(QuotaRefreshStatus.Ready);
        Assert.Equal(1, newScenario.Calls);

        await newScenario.StopAsync();
    }

    [Fact]
    public async Task AvailabilityCheckDoesNotRunUnderTheReservationGate()
    {
        var state = new QuotaRefreshStateStore();
        state.SetInitialStatus(QuotaRefreshStatus.NotChecked);
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
        var availabilityEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var stateReadCompleted = new ManualResetEventSlim();
        var control = new ManualRefreshControl(
            state,
            new QuotaRefreshPolicy(minimumManualRefreshAge: TimeSpan.Zero),
            time,
            static () => false,
            () =>
            {
                availabilityEntered.TrySetResult();
                if (!stateReadCompleted.Wait(TimeSpan.FromSeconds(2)))
                {
                    throw new TimeoutException(
                        "The availability check blocked the reservation gate against a state read.");
                }

                return true;
            },
            static () => { },
            isExplicitManual: true);
        var stateRead = Task.Run(async () =>
        {
            await availabilityEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            _ = control.IsPending;
            stateReadCompleted.Set();
        });

        var admitted = control.TryRequest();

        Assert.True(admitted);
        await stateRead.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void StopBetweenAvailabilityCheckAndReservationRejectsWithoutPendingOrWake()
    {
        var state = new QuotaRefreshStateStore();
        state.SetInitialStatus(QuotaRefreshStatus.NotChecked);
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
        var checks = 0;
        var wakes = 0;
        var control = new ManualRefreshControl(
            state,
            new QuotaRefreshPolicy(minimumManualRefreshAge: TimeSpan.Zero),
            time,
            static () => false,
            () => ++checks == 1,
            () => wakes++,
            isExplicitManual: true);

        Assert.False(control.TryRequest());
        Assert.Equal(2, checks);
        Assert.Equal(0, wakes);
        Assert.False(control.IsPending);
    }

    [Fact]
    public async Task ManualSourceIsNotEligibleForQuotaOrRecoveryAlerts()
    {
        using var scenario = new ManualRefreshScenario();
        scenario.Start();
        Assert.True(scenario.RequestManual());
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

    internal ManualRefreshScenario(bool automatic = false)
    {
        _account = new QuotaAccount(
            QuotaAccountId.New(),
            new ProviderId("fake"),
            "Manual fake",
            QuotaAuthorizationKind.DelegatedProviderLogin);
        _time = new ManualTimeProvider(_start);
        _provider = new QuotaRefreshFakeProvider(
            _account.ProviderId,
            QuotaRefreshObservationFactory.Create(_account, _start, QuotaTestShape.Default));
        _coordinator = CreateCoordinator(_account, _provider, _time, automatic);
    }

    private static QuotaRefreshCoordinator CreateCoordinator(
        QuotaAccount account,
        QuotaRefreshFakeProvider provider,
        ManualTimeProvider time,
        bool automatic) =>
        new(
            account,
            provider,
            new QuotaRefreshCoordinatorOptions
            {
                Policy = new QuotaRefreshPolicy(
                    interval: TimeSpan.FromMinutes(10),
                    staleAfter: TimeSpan.FromMinutes(30),
                    minimumManualRefreshAge: TimeSpan.FromMinutes(2)),
                TimeProvider = time,
                Delay = static (_, cancellationToken) =>
                    Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken),
                JitterSample = static () => 0.5,
                AllowsAutomaticRefresh = automatic,
                IsExplicitManual = !automatic,
                AllowsNotifications = automatic,
            },
            static _ => { });

    internal QuotaRefreshFakeProvider Provider => _provider;

    internal int Calls => _provider.Calls;

    internal bool IsExplicitManual => _coordinator.IsExplicitManual;

    internal void Start() => _coordinator.Start();

    internal bool RequestManual() => _coordinator.Manual.TryRequest();

    internal bool Request(QuotaRefreshTrigger trigger) =>
        _coordinator.RequestRefresh(trigger);

    internal QuotaAccountState GetState() => _coordinator.GetState();

    internal void Advance(TimeSpan duration) => _time.Advance(duration);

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

    internal async Task WaitForNoAdditionalCallsAsync()
    {
        var before = _provider.Calls;
        await Task.Delay(100).ConfigureAwait(false);
        Assert.Equal(before, _provider.Calls);
    }

    internal async Task StopAsync()
    {
        _ = await _coordinator.StopAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
    }

    public void Dispose() => _coordinator.Dispose();
}
