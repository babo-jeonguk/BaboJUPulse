using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;
using static BaboJUPulse.Core.Tests.QuotaPresentationFixtures;

namespace BaboJUPulse.Core.Tests;

public sealed class ManualRefreshPendingPresentationTests
{
    [Fact]
    public async Task ReplacementGenerationWithoutAttemptTimeDoesNotInheritOldPending()
    {
        var result = await DisplayRefreshScenarios.RunReplacementWithoutAttemptTimeAsync();

        Assert.Equal("Not checked", result.Row.StatusText);
        Assert.True(result.Row.CanRefresh);
        Assert.False(result.IsExplicitManualReadRunning);
        Assert.False(result.Row.IsRefreshing);
        Assert.True(result.StateIsEnabled);
        Assert.NotNull(result.State);
        Assert.Equal(QuotaRefreshStatus.NotChecked, result.State.Status);
        Assert.Null(result.State.LastAttemptAt);
        Assert.NotNull(result.AdmissionGeneration);
        Assert.NotNull(result.State.RuntimeGeneration);
        Assert.NotEqual(result.AdmissionGeneration, result.State.RuntimeGeneration);
        Assert.Contains("Not checked", result.DetailAfterReplacement, StringComparison.Ordinal);
        Assert.DoesNotContain("Reading the current", result.DetailAfterReplacement, StringComparison.Ordinal);
    }

    [Fact]
    public async Task QueuedWaitingBeforeClickCannotUndoRefreshing()
    {
        var result = await DisplayRefreshScenarios.RunQueuedWaitingBeforeClickAsync();

        Assert.Equal("Refreshing", result.AfterClick.StatusText);
        Assert.Equal(PresentationTone.Normal, result.AfterClick.StatusTone);
        Assert.Contains("Refreshing", result.AfterClick.AccessibleName, StringComparison.Ordinal);
        Assert.Contains("Refreshing", result.AfterClick.TooltipText, StringComparison.Ordinal);
        Assert.Equal("Try again later", result.AfterClick.RefreshTooltip);
        Assert.False(result.AfterClick.CanRefresh);
        Assert.Equal("Refreshing", result.AfterDrain.StatusText);
        Assert.Equal(PresentationTone.Normal, result.AfterDrain.StatusTone);
        Assert.Contains("Refreshing", result.AfterDrain.AccessibleName, StringComparison.Ordinal);
        Assert.Contains("Refreshing", result.AfterDrain.TooltipText, StringComparison.Ordinal);
        Assert.Equal("Try again later", result.AfterDrain.RefreshTooltip);
        Assert.False(result.AfterDrain.CanRefresh);
        Assert.True(result.RunningAfterDrain);
        Assert.Contains("Reading the current Antigravity CLI sign-in", result.DetailDuringRead, StringComparison.Ordinal);
        Assert.Equal("Current (unverified)", result.Terminal.StatusText);
        Assert.False(result.RunningAtTerminal);
    }

    [Fact]
    public async Task OnlyTerminalDrainStillFollowsSynchronousRefreshing()
    {
        var result = await DisplayRefreshScenarios.RunInstantTerminalBeforeDrainAsync();

        Assert.Equal(
            ["Not checked", "Refreshing", "Provider error"],
            result.StatusHistory.ToArray());
        Assert.Contains("Reading the current Antigravity CLI sign-in", result.DetailDuringRead, StringComparison.Ordinal);
        Assert.Equal("Refreshing", result.BeforeDrainAfterTerminal.StatusText);
        Assert.Equal("Provider error", result.Terminal.StatusText);
        Assert.Equal(PresentationTone.Critical, result.Terminal.StatusTone);
        Assert.False(result.RunningAtTerminal);
    }

    [Fact]
    public async Task RebindAndFreshnessWithEqualNullTimesLeaveReplacementEligible()
    {
        var result = await DisplayRefreshScenarios.RunReplacementWithoutAttemptTimeAsync();

        Assert.Equal("Not checked", result.AfterTick.StatusText);
        Assert.True(result.AfterTick.CanRefresh);
        Assert.False(result.RunningAfterTick);
    }

    [Fact]
    public async Task OldRemovalCannotEraseReplacementAndOldPayloadCannotResurrectRemovedRow()
    {
        var result = await DisplayRefreshScenarios.RunOldRemovalAndPayloadAsync();

        Assert.True(result.ReplacementRowKept);
        Assert.Equal("Not checked", result.ReplacementStatus);
        Assert.False(result.RemovedRowRestored);
        Assert.Empty(result.RemainingItemIds);
    }

    [Fact]
    public async Task UnresolvedRegisteredIdIsRetriedAtTickNotDeleted()
    {
        var result = await DisplayRefreshScenarios.RunUnresolvedRegisteredIdAsync();

        Assert.True(result.DeferredAfterDrain);
        Assert.False(result.RowVisibleAfterDrain);
        Assert.Empty(result.AppliedIdsDuringDrain);
        Assert.True(result.RowVisibleAfterTick);
        Assert.False(result.DeferredAfterTick);
        Assert.Equal("Not checked", result.StatusAfterTick);
    }

    [Fact]
    public async Task DisablingOrChangingToAutomaticClearsHoldOnlyForThatAccount()
    {
        var result = await DisplayRefreshScenarios.RunDisableOnlyThisAccountAsync();

        Assert.True(result.RunningBeforeDisable);
        Assert.True(result.OtherAccountStillRunning);
        Assert.False(result.DisabledRowRefreshing);
        Assert.Equal("Refreshing", result.OtherRowStatus);
        Assert.False(result.AutomaticRunning);
    }

    [Fact]
    public void ViewModelNotifiesRunningOnlyForEnabledUnsuspendedExplicitRefreshing()
    {
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
        var viewModel = new TrayPopupViewModel(time, TimeSpan.FromSeconds(3));
        var accountId = QuotaAccountId.New();
        var changes = new List<string?>();
        viewModel.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        viewModel.UpdateQuota(
            accountId,
            State(QuotaRefreshStatus.NotChecked, isExplicitManual: true, accountId: accountId),
            isEnabled: true);
        Assert.False(viewModel.IsExplicitManualReadRunning);

        viewModel.UpdateQuota(
            accountId,
            State(QuotaRefreshStatus.Refreshing, isExplicitManual: true, accountId: accountId),
            isEnabled: true);
        Assert.True(viewModel.IsExplicitManualReadRunning);
        Assert.Contains(nameof(TrayPopupViewModel.IsExplicitManualReadRunning), changes);
        changes.Clear();

        viewModel.UpdateQuota(
            accountId,
            State(QuotaRefreshStatus.Refreshing, isExplicitManual: true, accountId: accountId),
            isEnabled: true);
        Assert.DoesNotContain(nameof(TrayPopupViewModel.IsExplicitManualReadRunning), changes);

        viewModel.UpdateQuota(
            accountId,
            State(QuotaRefreshStatus.Refreshing, isExplicitManual: true, accountId: accountId),
            isEnabled: false);
        Assert.False(viewModel.IsExplicitManualReadRunning);
        Assert.Contains(nameof(TrayPopupViewModel.IsExplicitManualReadRunning), changes);
        changes.Clear();

        viewModel.UpdateQuota(
            accountId,
            State(QuotaRefreshStatus.Refreshing, isExplicitManual: false, accountId: accountId),
            isEnabled: true);
        Assert.False(viewModel.IsExplicitManualReadRunning);
        Assert.DoesNotContain(nameof(TrayPopupViewModel.IsExplicitManualReadRunning), changes);

        viewModel.UpdateQuota(
            accountId,
            State(
                QuotaRefreshStatus.Refreshing,
                suspended: true,
                isExplicitManual: true,
                accountId: accountId),
            isEnabled: true);
        Assert.False(viewModel.IsExplicitManualReadRunning);
    }
}
