using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;
using static BaboJUPulse.Core.Tests.QuotaPresentationFixtures;

namespace BaboJUPulse.Core.Tests;

public sealed class ManualRefreshPendingPresentationTests
{
    [Fact]
    public void AdmissionShowsRefreshingImmediatelyOnRowAndDetail()
    {
        var fixture = new PendingRefreshFixture();

        fixture.Admit();

        Assert.Equal("Refreshing", fixture.Row.StatusText);
        Assert.Equal(PresentationTone.Normal, fixture.Row.StatusTone);
        Assert.Contains("Refreshing", fixture.Row.AccessibleName, StringComparison.Ordinal);
        Assert.Contains("Refreshing", fixture.Row.TooltipText, StringComparison.Ordinal);
        Assert.Equal("Try again later", fixture.Row.RefreshTooltip);
        Assert.False(fixture.Row.CanRefresh);
        Assert.True(fixture.ViewModel.IsExplicitManualReadRunning);
        Assert.Contains(
            "Reading the current Antigravity CLI sign-in",
            fixture.ViewModel.Quota.StatusText,
            StringComparison.Ordinal);
    }

    [Fact]
    public void CoalescedTerminalRejectionReplacesPendingPresentation()
    {
        var fixture = new PendingRefreshFixture();
        fixture.Admit();

        fixture.ApplyTerminalRejection();

        Assert.Equal("Close sessions", fixture.Row.StatusText);
        Assert.Equal(PresentationTone.Caution, fixture.Row.StatusTone);
        Assert.False(fixture.ViewModel.IsExplicitManualReadRunning);
        Assert.NotEqual("Refreshing", fixture.Row.StatusText);
    }

    [Fact]
    public void UnchangedSnapshotAndFreshnessRefreshKeepPendingPresentation()
    {
        var fixture = new PendingRefreshFixture();
        fixture.Admit();

        fixture.ApplyUnchangedWaitingSnapshot();
        fixture.RefreshFreshness();

        Assert.Equal("Refreshing", fixture.Row.StatusText);
        Assert.True(fixture.ViewModel.IsExplicitManualReadRunning);
    }

    [Fact]
    public void DisableClearsPendingPresentation()
    {
        var fixture = new PendingRefreshFixture();
        fixture.Admit();

        fixture.Disable();

        Assert.NotEqual("Refreshing", fixture.Row.StatusText);
        Assert.False(fixture.ViewModel.IsExplicitManualReadRunning);
    }

    [Fact]
    public void SuspensionClearsPendingPresentation()
    {
        var fixture = new PendingRefreshFixture();
        fixture.Admit();

        fixture.Suspend();

        Assert.NotEqual("Refreshing", fixture.Row.StatusText);
        Assert.False(fixture.ViewModel.IsExplicitManualReadRunning);
    }
}

internal sealed class PendingRefreshFixture
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly TrayPopupViewModel _viewModel;
    private readonly QuotaAccountState _waiting;

    internal PendingRefreshFixture()
    {
        AccountId = QuotaAccountId.New();
        _viewModel = new TrayPopupViewModel(new ManualTimeProvider(Start), TimeSpan.FromSeconds(3));
        _waiting = State(QuotaRefreshStatus.Waiting, isExplicitManual: true, accountId: AccountId);
        _viewModel.UpdateQuota(AccountId, _waiting, isEnabled: true);
        Row = _viewModel.AccountList.Items.Single();
    }

    internal QuotaAccountId AccountId { get; }

    internal TrayPopupViewModel ViewModel => _viewModel;

    internal AccountListItemViewModel Row { get; }

    internal void Admit() => _viewModel.MarkRefreshAdmitted(AccountId);

    internal void ApplyTerminalRejection() =>
        _viewModel.UpdateQuota(
            AccountId,
            State(
                QuotaRefreshStatus.PreflightRejected,
                failure: new QuotaReadFailure(QuotaFailureKind.PreflightRejected),
                isExplicitManual: true,
                accountId: AccountId,
                lastAttemptAt: Start.AddMinutes(1)),
            isEnabled: true);

    internal void ApplyUnchangedWaitingSnapshot() =>
        _viewModel.UpdateQuota(AccountId, _waiting, isEnabled: true);

    internal void RefreshFreshness() => _viewModel.RefreshFreshness();

    internal void Disable() => _viewModel.UpdateQuota(AccountId, _waiting, isEnabled: false);

    internal void Suspend() =>
        _viewModel.UpdateQuota(
            AccountId,
            State(
                QuotaRefreshStatus.Waiting,
                suspended: true,
                isExplicitManual: true,
                accountId: AccountId),
            isEnabled: true);

}
