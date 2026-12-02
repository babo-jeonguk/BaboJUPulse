using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class QuotaRefreshFailureTests
{
    [Fact]
    public async Task TransientFailureSchedulesBackoffAndRejectsManualRefresh()
    {
        using var scenario = new QuotaRefreshScenario(
            failure: QuotaFailureKind.Transient,
            waitForStatus: QuotaRefreshStatus.TransientFailure);
        scenario.StartScenario();

        var state = await scenario.WaitAsync();
        Assert.Equal(scenario.Start + TimeSpan.FromMinutes(1), state.NextRefreshAt);
        Assert.False(scenario.RequestManual());
        Assert.Equal(1, scenario.Calls);
        await scenario.StopAsync();
    }

    [Fact]
    public async Task AuthRequiredSuspendsAutomaticAndManualPolling()
    {
        using var scenario = new QuotaRefreshScenario(
            failure: QuotaFailureKind.AuthRequired,
            waitForStatus: QuotaRefreshStatus.AuthRequired);
        scenario.StartScenario();

        var state = await scenario.WaitAsync();
        Assert.True(state.IsSuspended);
        Assert.Null(state.NextRefreshAt);
        Assert.False(scenario.RequestManual());
        Assert.False(scenario.RequestScheduled());
        await scenario.StopAsync();
    }

    [Fact]
    public async Task DeferredFailureSuspendsAutomaticAndManualPolling()
    {
        using var scenario = new QuotaRefreshScenario(
            failure: QuotaFailureKind.Deferred,
            waitForStatus: QuotaRefreshStatus.Deferred);
        scenario.StartScenario();

        var state = await scenario.WaitAsync();
        Assert.True(state.IsSuspended);
        Assert.Null(state.NextRefreshAt);
        Assert.False(scenario.RequestManual());
        Assert.False(scenario.RequestScheduled());
        await scenario.StopAsync();
    }

    [Fact]
    public async Task FakeSecondProviderUsesArbitraryWindowAmountsAndPassiveTime()
    {
        using var scenario = new QuotaRefreshScenario(
            shape: QuotaTestShape.FakeSecondProvider,
            waitForStatus: QuotaRefreshStatus.Stale,
            intervalMinutes: 1,
            staleMinutes: 5,
            minimumManualMinutes: 2);
        scenario.StartScenario();

        var state = await scenario.WaitAsync();
        Assert.Equal(QuotaRefreshStatus.Stale, state.Status);
        Assert.True(state.IsStale);
        Assert.Equal(2, state.Observation?.Windows.Count);
        Assert.Equal("alpha", state.Observation?.Windows[0].Key);
        Assert.Equal(42m, state.Observation?.Windows[0].Value);
        Assert.Null(state.Observation?.BankedResets);

        var viewModel = new QuotaPopupViewModel();
        viewModel.Update(state, isEnabled: true);
        Assert.Contains("42 requests remaining", viewModel.Windows[0].ValueText, StringComparison.Ordinal);
        Assert.Contains("75% remaining", viewModel.Windows[1].RemainingText, StringComparison.Ordinal);
        Assert.Contains("Banked resets unavailable", viewModel.BankedResetsText, StringComparison.Ordinal);
        await scenario.StopAsync();
    }
}
