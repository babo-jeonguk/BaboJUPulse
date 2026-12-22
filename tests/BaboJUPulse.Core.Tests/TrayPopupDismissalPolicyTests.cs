using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;
using static BaboJUPulse.Core.Tests.QuotaPresentationFixtures;

namespace BaboJUPulse.Core.Tests;

public sealed class TrayPopupDismissalPolicyTests
{
    [Theory]
    [InlineData(false, true, true, true, false, false, false, TrayPopupDeactivationAction.Hide)]
    [InlineData(true, true, true, true, false, false, false, TrayPopupDeactivationAction.Ignore)]
    [InlineData(false, false, true, true, false, false, false, TrayPopupDeactivationAction.Ignore)]
    [InlineData(false, true, false, true, false, false, false, TrayPopupDeactivationAction.Ignore)]
    [InlineData(false, true, true, false, false, true, true, TrayPopupDeactivationAction.Ignore)]
    [InlineData(false, true, true, true, true, true, true, TrayPopupDeactivationAction.HoldForModal)]
    [InlineData(false, true, true, true, false, true, true, TrayPopupDeactivationAction.Hide)]
    [InlineData(false, true, true, true, false, true, false, TrayPopupDeactivationAction.HoldForManualRead)]
    [InlineData(false, true, true, true, true, false, false, TrayPopupDeactivationAction.HoldForModal)]
    public void DeactivationFollowsTheDocumentedRuleOrder(
        bool exitRequested,
        bool popupVisible,
        bool wasActivated,
        bool canDismissOnDeactivate,
        bool ownModalOpen,
        bool explicitManualReadRunning,
        bool pointerButtonDown,
        TrayPopupDeactivationAction expected)
    {
        var input = new TrayPopupDeactivationInput(
            exitRequested,
            popupVisible,
            wasActivated,
            canDismissOnDeactivate,
            ownModalOpen,
            explicitManualReadRunning,
            pointerButtonDown);

        Assert.Equal(expected, TrayPopupDismissalPolicy.DecideDeactivation(input));
    }

    [Theory]
    [InlineData(true, false, true, false, false, true)]
    [InlineData(false, false, true, false, false, false)]
    [InlineData(true, true, true, false, false, false)]
    [InlineData(true, false, false, false, false, false)]
    [InlineData(true, false, true, true, false, false)]
    [InlineData(true, false, true, false, true, false)]
    public void ManualReadHidesOnlyWhenStillInactiveAfterTheRead(
        bool heldForManualRead,
        bool exitRequested,
        bool popupVisible,
        bool popupActive,
        bool ownModalOpen,
        bool expected) =>
        Assert.Equal(
            expected,
            TrayPopupDismissalPolicy.ShouldHideAfterManualRead(
                heldForManualRead,
                exitRequested,
                popupVisible,
                popupActive,
                ownModalOpen));

    [Theory]
    [InlineData(true, false, false, false, false, true)]
    [InlineData(true, true, false, false, false, false)]
    [InlineData(true, false, true, false, false, false)]
    [InlineData(false, false, false, false, false, false)]
    [InlineData(true, false, false, true, false, false)]
    [InlineData(true, false, false, false, true, false)]
    public void GuardTickActivatesOnlyWhenNoModalOrDeferredRestoreOwnsThePopup(
        bool popupVisible,
        bool popupActive,
        bool exitRequested,
        bool ownModalOpen,
        bool pendingModalRestore,
        bool expected) =>
        Assert.Equal(
            expected,
            TrayPopupDismissalPolicy.ShouldActivateOnGuardTick(
                popupVisible,
                popupActive,
                exitRequested,
                ownModalOpen,
                pendingModalRestore));

    [Theory]
    [InlineData(true, false, false, false, false, true, TrayPopupDeactivationAction.Hide)]
    [InlineData(true, false, false, false, true, true, TrayPopupDeactivationAction.HoldForManualRead)]
    [InlineData(true, false, false, false, false, false, TrayPopupDeactivationAction.Ignore)]
    [InlineData(true, true, false, false, false, true, TrayPopupDeactivationAction.Ignore)]
    [InlineData(true, false, false, true, false, true, TrayPopupDeactivationAction.Ignore)]
    [InlineData(true, false, true, false, false, true, TrayPopupDeactivationAction.Ignore)]
    [InlineData(false, false, false, false, false, true, TrayPopupDeactivationAction.Ignore)]
    public void FailedGuardActivationHidesOnlyAnAlreadyActivatedUnheldPopup(
        bool popupVisible,
        bool popupActive,
        bool exitRequested,
        bool ownModalOpen,
        bool explicitManualReadRunning,
        bool wasActivated,
        TrayPopupDeactivationAction expected) =>
        Assert.Equal(
            expected,
            TrayPopupDismissalPolicy.DecideAfterGuardActivationAttempt(
                popupVisible,
                popupActive,
                exitRequested,
                ownModalOpen,
                explicitManualReadRunning,
                wasActivated));

    [Theory]
    [InlineData(false, true, false, true)]
    [InlineData(true, true, false, false)]
    [InlineData(false, false, false, false)]
    [InlineData(false, true, true, false)]
    public void ModalRestoreSchedulesAndAttemptsOnlyForAVisibleNonExitPopup(
        bool exitRequested,
        bool popupVisible,
        bool ownModalOpen,
        bool expected)
    {
        Assert.Equal(
            expected,
            TrayPopupDismissalPolicy.ShouldScheduleModalRestore(exitRequested, popupVisible) &&
            TrayPopupDismissalPolicy.ShouldRestoreAfterModalClose(
                exitRequested,
                popupVisible,
                ownModalOpen));
    }

    [Theory]
    [InlineData(false, true, false, false, true)]
    [InlineData(true, true, false, false, false)]
    [InlineData(false, false, false, false, false)]
    [InlineData(false, true, true, false, false)]
    [InlineData(false, true, false, true, false)]
    public void FailedModalRestoreHidesOnlyWhenStillInactiveAndNoModalOpened(
        bool exitRequested,
        bool popupVisible,
        bool popupActive,
        bool ownModalOpen,
        bool expected) =>
        Assert.Equal(
            expected,
            TrayPopupDismissalPolicy.ShouldHideAfterFailedModalRestore(
                exitRequested,
                popupVisible,
                popupActive,
                ownModalOpen));

    [Fact]
    public void ViewModelTracksAdmittedAndRefreshingExplicitManualRequests()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = new TrayPopupViewModel(time, TimeSpan.FromSeconds(3));
        var accountId = QuotaAccountId.New();
        var changes = new List<string?>();
        viewModel.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        viewModel.UpdateQuota(
            accountId,
            State(QuotaRefreshStatus.NotChecked, isExplicitManual: true, accountId: accountId),
            isEnabled: true);
        Assert.False(viewModel.IsExplicitManualReadRunning);

        viewModel.MarkRefreshAdmitted(accountId);
        Assert.True(viewModel.IsExplicitManualReadRunning);
        Assert.Contains(nameof(TrayPopupViewModel.IsExplicitManualReadRunning), changes);

        viewModel.UpdateQuota(
            accountId,
            State(QuotaRefreshStatus.NotChecked, isExplicitManual: true, accountId: accountId),
            isEnabled: true);
        Assert.True(viewModel.IsExplicitManualReadRunning);

        viewModel.UpdateQuota(
            accountId,
            State(
                QuotaRefreshStatus.Refreshing,
                isExplicitManual: true,
                accountId: accountId,
                lastAttemptAt: Start.AddMinutes(1)),
            isEnabled: true);
        Assert.True(viewModel.IsExplicitManualReadRunning);

        viewModel.UpdateQuota(
            accountId,
            State(
                QuotaRefreshStatus.Ready,
                isExplicitManual: true,
                accountId: accountId,
                lastAttemptAt: Start.AddMinutes(1)),
            isEnabled: true);
        Assert.False(viewModel.IsExplicitManualReadRunning);
    }

    [Fact]
    public void DisablingAnAccountClearsAnAdmittedManualRequest()
    {
        var viewModel = new TrayPopupViewModel(new ManualTimeProvider(Start), TimeSpan.FromSeconds(3));
        var accountId = QuotaAccountId.New();
        viewModel.UpdateQuota(
            accountId,
            State(QuotaRefreshStatus.NotChecked, isExplicitManual: true, accountId: accountId),
            isEnabled: true);
        viewModel.MarkRefreshAdmitted(accountId);
        Assert.True(viewModel.IsExplicitManualReadRunning);
        var changes = new List<string?>();
        viewModel.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        viewModel.UpdateQuota(
            accountId,
            State(QuotaRefreshStatus.NotChecked, isExplicitManual: true, accountId: accountId),
            isEnabled: false);

        Assert.False(viewModel.IsExplicitManualReadRunning);
        Assert.Contains(nameof(TrayPopupViewModel.IsExplicitManualReadRunning), changes);
    }

    [Fact]
    public void SuspendingAnAccountClearsAnAdmittedManualRequest()
    {
        var viewModel = new TrayPopupViewModel(new ManualTimeProvider(Start), TimeSpan.FromSeconds(3));
        var accountId = QuotaAccountId.New();
        viewModel.UpdateQuota(
            accountId,
            State(QuotaRefreshStatus.NotChecked, isExplicitManual: true, accountId: accountId),
            isEnabled: true);
        viewModel.MarkRefreshAdmitted(accountId);
        Assert.True(viewModel.IsExplicitManualReadRunning);
        var changes = new List<string?>();
        viewModel.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        viewModel.UpdateQuota(
            accountId,
            State(
                QuotaRefreshStatus.NotChecked,
                suspended: true,
                isExplicitManual: true,
                accountId: accountId),
            isEnabled: true);

        Assert.False(viewModel.IsExplicitManualReadRunning);
        Assert.Contains(nameof(TrayPopupViewModel.IsExplicitManualReadRunning), changes);
    }

    [Fact]
    public void ViewModelDoesNotTreatAutomaticRefreshAsExplicitManualRunning()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = new TrayPopupViewModel(time, TimeSpan.FromSeconds(3));
        var accountId = QuotaAccountId.New();
        viewModel.UpdateQuota(
            accountId,
            State(QuotaRefreshStatus.NotChecked, accountId: accountId),
            isEnabled: true);

        viewModel.MarkRefreshAdmitted(accountId);

        Assert.False(viewModel.IsExplicitManualReadRunning);
    }
}
