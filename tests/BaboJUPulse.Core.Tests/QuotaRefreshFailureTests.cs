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
    public async Task MissingPassiveDataIsNonSuspendingAndRetriesOnTheNormalInterval()
    {
        using var scenario = new QuotaRefreshScenario(
            failure: QuotaFailureKind.NotAvailable,
            waitForStatus: QuotaRefreshStatus.WaitingForData,
            minimumManualMinutes: 0);
        scenario.StartScenario();

        var state = await scenario.WaitAsync();

        Assert.False(state.IsSuspended);
        Assert.NotNull(state.NextRefreshAt);
        Assert.Equal(QuotaFailureKind.NotAvailable, state.Failure?.Kind);
        Assert.True(scenario.RequestManual());
        await scenario.StopAsync();
    }

    [Fact]
    public async Task MissingIdentityIsDistinctFromMissingQuotaAndIsNonSuspending()
    {
        using var scenario = new QuotaRefreshScenario(
            failure: QuotaFailureKind.IdentityUnavailable,
            waitForStatus: QuotaRefreshStatus.IdentityUnavailable,
            minimumManualMinutes: 0);
        scenario.StartScenario();

        var state = await scenario.WaitAsync();

        Assert.False(state.IsSuspended);
        Assert.NotNull(state.NextRefreshAt);
        Assert.Equal(QuotaFailureKind.IdentityUnavailable, state.Failure?.Kind);
        Assert.True(scenario.RequestManual());
        await scenario.StopAsync();
    }

    [Fact]
    public async Task ConflictingPassiveDataIsNonSuspendingAndRetriesOnTheNormalInterval()
    {
        using var scenario = new QuotaRefreshScenario(
            failure: QuotaFailureKind.Conflict,
            waitForStatus: QuotaRefreshStatus.Conflict,
            minimumManualMinutes: 0);
        scenario.StartScenario();

        var state = await scenario.WaitAsync();

        Assert.False(state.IsSuspended);
        Assert.NotNull(state.NextRefreshAt);
        Assert.Equal(QuotaFailureKind.Conflict, state.Failure?.Kind);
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

        var viewModel = CreateQuotaViewModel(scenario.Start);
        viewModel.Update(state, isEnabled: true);
        Assert.Contains("42 requests remaining", viewModel.Windows[0].ValueText, StringComparison.Ordinal);
        Assert.Contains("75% remaining", viewModel.Windows[1].RemainingText, StringComparison.Ordinal);
        Assert.Contains("Banked resets unavailable", viewModel.BankedResetsText, StringComparison.Ordinal);
        await scenario.StopAsync();
    }

    private static QuotaPopupViewModel CreateQuotaViewModel(DateTimeOffset start) =>
        new(new ManualTimeProvider(start));
}
