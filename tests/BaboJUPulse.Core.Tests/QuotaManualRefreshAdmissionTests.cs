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

        Assert.Equal(QuotaRefreshStatus.NotChecked, scenario.GetState().Status);
        Assert.True(scenario.GetState().CanRequestManualRefresh);
        Assert.False(scenario.Request(QuotaRefreshTrigger.Startup));
        Assert.False(scenario.Request(QuotaRefreshTrigger.Scheduled));
        Assert.False(scenario.Request(QuotaRefreshTrigger.PopupOpen));
        Assert.False(scenario.Request(QuotaRefreshTrigger.Manual));
        await scenario.WaitForNoAdditionalCallsAsync();
        Assert.Equal(0, scenario.Calls);

        await scenario.StopAsync();
    }

    [Fact]
    public async Task OneConfirmedRequestStartsExactlyOneRead()
    {
        using var scenario = new ManualRefreshScenario();
        scenario.Start();

        var confirmation = scenario.CreateConfirmation();
        Assert.NotNull(confirmation);
        Assert.True(scenario.Request(confirmation));
        await scenario.Provider.WaitForCallsAsync(1);

        var ready = await scenario.WaitForStatusAsync(QuotaRefreshStatus.Ready);
        Assert.NotNull(ready.Observation);
        Assert.True(ready.RequiresManualRefreshConfirmation);
        Assert.False(ready.IsNotificationEligible);

        scenario.Advance(TimeSpan.FromHours(1));
        await scenario.WaitForNoAdditionalCallsAsync();
        Assert.Equal(1, scenario.Calls);

        await scenario.StopAsync();
    }

    [Fact]
    public async Task ASecondRequestWhileTheFirstIsReservedIsRejectedAndNotQueued()
    {
        using var scenario = new ManualRefreshScenario();
        scenario.Provider.Blocks();
        scenario.Start();

        var first = scenario.CreateConfirmation();
        var second = scenario.CreateConfirmation();
        Assert.NotNull(first);
        Assert.NotNull(second);

        Assert.True(scenario.Request(first));
        Assert.False(scenario.Request(second));
        await scenario.Provider.WaitForCallsAsync(1);
        Assert.Null(scenario.CreateConfirmation());

        scenario.Provider.ReleaseSuccess();
        await scenario.WaitForStatusAsync(QuotaRefreshStatus.Ready);
        await scenario.WaitForNoAdditionalCallsAsync();
        Assert.Equal(1, scenario.Calls);

        await scenario.StopAsync();
    }

    [Fact]
    public async Task MinimumManualAgeBlocksThenAdmitsALaterEligibleRequest()
    {
        using var scenario = new ManualRefreshScenario();
        scenario.Start();

        var first = scenario.CreateConfirmation();
        Assert.NotNull(first);
        Assert.True(scenario.Request(first));
        await scenario.WaitForStatusAsync(QuotaRefreshStatus.Ready);

        Assert.Null(scenario.CreateConfirmation());
        scenario.Advance(TimeSpan.FromMinutes(2));
        var second = scenario.CreateConfirmation();
        Assert.NotNull(second);
        Assert.True(scenario.Request(second));
        await scenario.Provider.WaitForCallsAsync(2);

        await scenario.StopAsync();
    }

    [Fact]
    public async Task SimultaneousConfirmedRequestsAdmitExactlyOneAttempt()
    {
        using var scenario = new ManualRefreshScenario();
        scenario.Start();
        var first = scenario.CreateConfirmation();
        var second = scenario.CreateConfirmation();
        Assert.NotNull(first);
        Assert.NotNull(second);

        var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstTask = Task.Run(async () =>
        {
            await barrier.Task;
            return scenario.Request(first);
        });
        var secondTask = Task.Run(async () =>
        {
            await barrier.Task;
            return scenario.Request(second);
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
    public async Task FailedManualReadRetainsThePriorObservationWithItsOriginalAge()
    {
        using var scenario = new ManualRefreshScenario();
        scenario.Start();
        var first = scenario.CreateConfirmation();
        Assert.NotNull(first);
        Assert.True(scenario.Request(first));
        var ready = await scenario.WaitForStatusAsync(QuotaRefreshStatus.Ready);
        Assert.NotNull(ready.Observation);

        scenario.Advance(TimeSpan.FromMinutes(2));
        scenario.Provider.ReturnsFailure(QuotaFailureKind.Transient);
        var second = scenario.CreateConfirmation();
        Assert.NotNull(second);
        Assert.True(scenario.Request(second));
        var failed = await scenario.WaitForStatusAsync(QuotaRefreshStatus.TransientFailure);

        Assert.NotNull(failed.Observation);
        Assert.Equal(ready.Observation.AcquiredAt, failed.Observation.AcquiredAt);
        Assert.Equal(ready.Observation.ObservedAt, failed.Observation.ObservedAt);

        await scenario.StopAsync();
    }

    [Fact]
    public void AnAutomaticCoordinatorCannotIssueOrAdmitAManualAttempt()
    {
        using var scenario = new ManualRefreshScenario(automatic: true);

        Assert.Null(scenario.CreateConfirmation());
        Assert.Equal(0, scenario.Calls);
    }

    [Fact]
    public async Task AStaleConfirmationFromAPreviousGenerationCannotAdmitARead()
    {
        using var oldScenario = new ManualRefreshScenario();
        oldScenario.Start();
        var stale = oldScenario.CreateConfirmation();
        Assert.NotNull(stale);
        await oldScenario.StopAsync();
        oldScenario.Dispose();

        using var newScenario = new ManualRefreshScenario();
        newScenario.Start();
        Assert.False(newScenario.Request(stale));
        await newScenario.WaitForNoAdditionalCallsAsync();
        Assert.Equal(0, newScenario.Calls);

        await newScenario.StopAsync();
    }

    [Fact]
    public async Task CancellationBeforeLaunchRejectsTheConfirmationWithoutARead()
    {
        using var scenario = new ManualRefreshScenario();
        scenario.Start();
        var confirmation = scenario.CreateConfirmation();
        Assert.NotNull(confirmation);

        await scenario.StopAsync();

        Assert.False(scenario.Request(confirmation));
        await scenario.WaitForNoAdditionalCallsAsync();
        Assert.Equal(0, scenario.Calls);
    }

    [Fact]
    public async Task ManualSourceIsNotEligibleForQuotaOrRecoveryAlerts()
    {
        using var scenario = new ManualRefreshScenario();
        scenario.Start();
        var confirmation = scenario.CreateConfirmation();
        Assert.NotNull(confirmation);
        Assert.True(scenario.Request(confirmation));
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
                RequiresManualRefreshConfirmation = !automatic,
                AllowsNotifications = automatic,
            },
            static _ => { });

    internal QuotaRefreshFakeProvider Provider => _provider;

    internal int Calls => _provider.Calls;

    internal void Start() => _coordinator.Start();

    internal QuotaManualRefreshConfirmation? CreateConfirmation() =>
        _coordinator.Manual.Create();

    internal bool Request(QuotaRefreshTrigger trigger) =>
        _coordinator.RequestRefresh(trigger);

    internal bool Request(QuotaManualRefreshConfirmation confirmation) =>
        _coordinator.Manual.TryRequest(confirmation);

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
