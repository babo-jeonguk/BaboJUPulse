using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class QuotaRefreshCoordinatorTests
{
    [Fact]
    public async Task SuccessfulRefreshRetainsObservationAndLastSync()
    {
        using var scenario = new QuotaRefreshScenario();
        scenario.Provider.ReturnsSuccess();
        scenario.StartScenario();

        var state = await scenario.WaitAsync();
        Assert.NotNull(state.Observation);
        Assert.Equal(scenario.Start, state.LastSuccessfulSyncAt);
        Assert.False(state.IsStale);
        Assert.Equal(1, scenario.Calls);
        await scenario.StopAsync();
    }

    [Fact]
    public async Task UpdatingTheAccountKeepsTheObservationAndReadsNothing()
    {
        using var scenario = new QuotaRefreshScenario();
        scenario.Provider.ReturnsSuccess();
        scenario.StartScenario();
        var before = await scenario.WaitAsync();
        await scenario.WaitUntilWorkerWaitsAsync();

        scenario.UpdateAccount(new QuotaAccount(
            scenario.Account.AccountId,
            scenario.Account.ProviderId,
            "New alias",
            scenario.Account.AuthorizationKind));

        var after = scenario.GetState();
        Assert.Equal("New alias", after.Account.Alias);
        Assert.NotNull(after.Observation);
        Assert.Same(before.Observation, after.Observation);
        await scenario.StopAsync();
        Assert.Equal(1, scenario.Calls);
    }

    [Fact]
    public async Task ManualRefreshRespectsMinimumAgeThenWakesTheLoop()
    {
        using var scenario = new QuotaRefreshScenario();
        scenario.Provider.ReturnsSuccess();
        scenario.StartScenario();
        _ = await scenario.WaitAsync();

        Assert.False(scenario.GetState().CanRequestManualRefresh);
        Assert.False(scenario.RequestManual());
        scenario.Advance(TimeSpan.FromMinutes(2));
        Assert.True(scenario.GetState().CanRequestManualRefresh);
        Assert.True(scenario.RequestManual());
        await scenario.Provider.WaitForCallsAsync(2);
        await scenario.StopAsync();
    }

    [Theory]
    [InlineData(null, QuotaRefreshStatus.Ready, 2, 2)]
    [InlineData(QuotaFailureKind.Malformed, QuotaRefreshStatus.Malformed, 0, 10)]
    public async Task PopupOpenWaitsForTheManualWindowButAScheduledRequestDoesNot(
        QuotaFailureKind? failure,
        QuotaRefreshStatus settled,
        double minimumManualMinutes,
        double opensAfterMinutes)
    {
        using var popup = CreateScenario();
        await SettleAsync(popup);
        Assert.False(popup.GetState().CanRequestManualRefresh);
        Assert.False(popup.Request(QuotaRefreshTrigger.PopupOpen));
        Assert.False(popup.Request(QuotaRefreshTrigger.Manual));
        popup.Advance(TimeSpan.FromMinutes(opensAfterMinutes));
        Assert.True(popup.GetState().CanRequestManualRefresh);
        Assert.True(popup.Request(QuotaRefreshTrigger.PopupOpen));
        await popup.Provider.WaitForCallsAsync(2);
        await popup.StopAsync();

        using var scheduled = CreateScenario();
        await SettleAsync(scheduled);
        Assert.True(scheduled.Request(QuotaRefreshTrigger.Scheduled));
        await scheduled.Provider.WaitForCallsAsync(2);
        await scheduled.StopAsync();

        QuotaRefreshScenario CreateScenario() => new(
            failure: failure,
            waitForStatus: settled,
            intervalMinutes: 10,
            minimumManualMinutes: minimumManualMinutes);

        static async Task SettleAsync(QuotaRefreshScenario scenario)
        {
            scenario.StartScenario();
            _ = await scenario.WaitAsync();
            await scenario.WaitUntilWorkerWaitsAsync();
        }
    }

    [Fact]
    public async Task InFlightReadCoalescesAnotherRequest()
    {
        using var scenario = new QuotaRefreshScenario(waitForStatus: QuotaRefreshStatus.Refreshing);
        scenario.Provider.Blocks();
        scenario.StartScenario();
        _ = await scenario.WaitAsync();
        await scenario.Provider.WaitForCallsAsync(1);

        Assert.False(scenario.RequestManual());
        Assert.Equal(1, scenario.Calls);

        scenario.Provider.ReleaseSuccess();
        await scenario.StopAsync();
    }

    [Fact]
    public async Task StaleExpiryDoesNotRewriteTheOriginalObservationOrLastSync()
    {
        using var scenario = new QuotaRefreshScenario(
            intervalMinutes: 1,
            staleMinutes: 5,
            minimumManualMinutes: 2);
        scenario.Provider.ReturnsSuccess();
        scenario.StartScenario();
        _ = await scenario.WaitAsync();
        scenario.Advance(TimeSpan.FromMinutes(6));

        var state = scenario.GetState();
        Assert.True(state.IsStale);
        Assert.Equal(QuotaRefreshStatus.Stale, state.Status);
        Assert.Equal(scenario.Start, state.Observation?.ObservedAt);
        Assert.Equal(scenario.Start, state.LastSuccessfulSyncAt);
        await scenario.StopAsync();
    }

    [Fact]
    public async Task StoppedScenarioDoesNotPublishWhenAnotherScenarioStarts()
    {
        using var oldScenario = new QuotaRefreshScenario(waitForStatus: QuotaRefreshStatus.Refreshing);
        oldScenario.Provider.Blocks();
        oldScenario.StartScenario();
        _ = await oldScenario.WaitAsync();

        using var newScenario = new QuotaRefreshScenario();
        newScenario.Provider.ReturnsSuccess();
        newScenario.StartScenario();
        var newState = await newScenario.WaitAsync();
        Assert.NotNull(newState.Observation);

        oldScenario.MarkStopRequested();
        var stopTask = oldScenario.StopAsync();
        oldScenario.Provider.ReleaseSuccess();
        await stopTask;

        Assert.False(oldScenario.PublishedAfterStop);
        await newScenario.StopAsync();
    }

    [Fact]
    public async Task StopSuppressesAReadThatCompletesAfterTheStopRequest()
    {
        using var scenario = new QuotaRefreshScenario(waitForStatus: QuotaRefreshStatus.Refreshing);
        scenario.Provider.Blocks();
        scenario.StartScenario();
        _ = await scenario.WaitAsync();

        scenario.MarkStopRequested();
        var stopTask = scenario.StopAsync();
        scenario.Provider.ReleaseSuccess();
        await stopTask;

        Assert.False(scenario.PublishedAfterStop);
    }
}
