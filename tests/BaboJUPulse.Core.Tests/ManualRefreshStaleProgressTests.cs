using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class ManualRefreshStaleProgressTests
{
    [Fact]
    public async Task BlockedManualRefreshKeepsRefreshingAndHoldWhenRetainedDataIsStale()
    {
        using var scenario = new QuotaRefreshScenario(
            explicitManual: true,
            minimumManualMinutes: 2);
        var viewModel = new TrayPopupViewModel(scenario.Time, TimeSpan.FromSeconds(3));
        scenario.StartScenario();
        viewModel.UpdateQuota(scenario.Account.AccountId, scenario.GetState(), isEnabled: true);
        var row = viewModel.AccountList.Items.Single();
        await AssertInitialAsync(viewModel, row);
        await AssertSuccessAsync(scenario, viewModel, row);
        await AssertStaleAsync(scenario, viewModel, row);
        await AssertBlockedAsync(scenario, viewModel, row);
        await AssertTickAsync(scenario, viewModel, row);
        await AssertTerminalAsync(scenario, viewModel, row);
    }

    private static Task AssertInitialAsync(TrayPopupViewModel viewModel, AccountListItemViewModel row)
    {
        Assert.Equal("Not checked", row.StatusText);
        Assert.False(viewModel.IsExplicitManualReadRunning);
        Assert.Equal(TrayPopupDeactivationAction.Hide, DismissalDecision(viewModel));
        return Task.CompletedTask;
    }

    private static async Task AssertSuccessAsync(
        QuotaRefreshScenario scenario,
        TrayPopupViewModel viewModel,
        AccountListItemViewModel row)
    {
        Assert.True(scenario.RequestExplicitManual());
        await scenario.Provider.WaitForCallsAsync(1);
        var ready = await scenario.WaitForStatusAsync(QuotaRefreshStatus.Ready);
        _ = ready;
        viewModel.UpdateQuota(scenario.Account.AccountId, scenario.GetState(), isEnabled: true);
        Assert.Equal("Current (unverified)", row.StatusText);
        Assert.False(viewModel.IsExplicitManualReadRunning);
        Assert.Equal(TrayPopupDeactivationAction.Hide, DismissalDecision(viewModel));
    }

    private static Task AssertStaleAsync(
        QuotaRefreshScenario scenario,
        TrayPopupViewModel viewModel,
        AccountListItemViewModel row)
    {
        scenario.Advance(TimeSpan.FromMinutes(31));
        var stale = scenario.GetState();
        Assert.Equal(QuotaRefreshStatus.Stale, stale.Status);
        Assert.True(stale.IsStale);
        viewModel.UpdateQuota(scenario.Account.AccountId, stale, isEnabled: true);
        Assert.Equal("Stale", row.StatusText);
        Assert.False(viewModel.IsExplicitManualReadRunning);
        Assert.Equal(TrayPopupDeactivationAction.Hide, DismissalDecision(viewModel));
        return Task.CompletedTask;
    }

    private static async Task AssertBlockedAsync(
        QuotaRefreshScenario scenario,
        TrayPopupViewModel viewModel,
        AccountListItemViewModel row)
    {
        scenario.Provider.Blocks();
        Assert.True(scenario.RequestExplicitManual(out var admission));
        Assert.NotNull(admission);
        viewModel.UpdateQuota(scenario.Account.AccountId, admission, isEnabled: true);
        Assert.True(viewModel.IsExplicitManualReadRunning);
        Assert.Equal(TrayPopupDeactivationAction.HoldForManualRead, DismissalDecision(viewModel));
        await scenario.Provider.WaitForCallsAsync(2);
        var refreshing = await scenario.WaitForStatusAsync(QuotaRefreshStatus.Refreshing);
        Assert.True(refreshing.IsStale);
        viewModel.UpdateQuota(scenario.Account.AccountId, refreshing, isEnabled: true);
        Assert.Equal("Refreshing", row.StatusText);
        Assert.Equal(PresentationTone.Normal, row.StatusTone);
        Assert.True(viewModel.IsExplicitManualReadRunning);
        Assert.Equal(TrayPopupDeactivationAction.HoldForManualRead, DismissalDecision(viewModel));
    }

    private static Task AssertTickAsync(
        QuotaRefreshScenario scenario,
        TrayPopupViewModel viewModel,
        AccountListItemViewModel row)
    {
        scenario.Advance(TimeSpan.FromSeconds(1));
        var tick = scenario.GetState();
        Assert.Equal(QuotaRefreshStatus.Refreshing, tick.Status);
        Assert.True(tick.IsStale);
        viewModel.UpdateQuota(scenario.Account.AccountId, tick, isEnabled: true);
        Assert.Equal("Refreshing", row.StatusText);
        Assert.True(viewModel.IsExplicitManualReadRunning);
        Assert.Equal(TrayPopupDeactivationAction.HoldForManualRead, DismissalDecision(viewModel));
        return Task.CompletedTask;
    }

    private static async Task AssertTerminalAsync(
        QuotaRefreshScenario scenario,
        TrayPopupViewModel viewModel,
        AccountListItemViewModel row)
    {
        scenario.Provider.ReleaseSuccess(
            QuotaRefreshObservationFactory.Create(
                scenario.Account,
                scenario.Start,
                scenario.Start.AddMinutes(31),
                scenario.Start.AddMinutes(31)));
        await scenario.WaitForStatusAsync(QuotaRefreshStatus.Ready);
        viewModel.UpdateQuota(scenario.Account.AccountId, scenario.GetState(), isEnabled: true);
        Assert.Equal("Current (unverified)", row.StatusText);
        Assert.False(viewModel.IsExplicitManualReadRunning);
        Assert.Equal(TrayPopupDeactivationAction.Hide, DismissalDecision(viewModel));
        await scenario.StopAsync();
    }

    private static TrayPopupDeactivationAction DismissalDecision(TrayPopupViewModel viewModel) =>
        TrayPopupDismissalPolicy.DecideDeactivation(new TrayPopupDeactivationInput(
            ExitRequested: false,
            PopupVisible: true,
            WasActivated: true,
            CanDismissOnDeactivate: true,
            OwnModalOpen: false,
            ExplicitManualReadRunning: viewModel.IsExplicitManualReadRunning,
            PointerButtonDown: false));
}
