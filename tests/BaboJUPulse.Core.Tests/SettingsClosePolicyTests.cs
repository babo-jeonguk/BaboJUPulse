using BaboJUPulse.Core.Presentation.Settings;
using BaboJUPulse.Core.SharedDomain.Notifications;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;
using BaboJUPulse.Core.SharedDomain.Startup;

namespace BaboJUPulse.Core.Tests;

public sealed class SettingsClosePolicyTests
{
    private static readonly Guid First = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Second = Guid.Parse("00000000-0000-0000-0000-000000000002");

    [Fact]
    public void ExplicitCancelClosesImmediatelyWhenIdleAndBlocksWhileBusyOrConfirming()
    {
        Assert.Equal(
            SettingsCloseDecision.Close,
            SettingsClosePolicy.Decide(SettingsCloseIntent.ExplicitCancel, isDirty: true, isBusy: false, isConfirming: false));
        Assert.Equal(
            SettingsCloseDecision.Block,
            SettingsClosePolicy.Decide(SettingsCloseIntent.ExplicitCancel, isDirty: true, isBusy: true, isConfirming: false));
        Assert.Equal(
            SettingsCloseDecision.Block,
            SettingsClosePolicy.Decide(SettingsCloseIntent.ExplicitCancel, isDirty: false, isBusy: false, isConfirming: true));
    }

    [Fact]
    public void WindowDismissClosesCleanBlocksGuardsAndConfirmsOnlyDirty()
    {
        Assert.Equal(
            SettingsCloseDecision.Close,
            SettingsClosePolicy.Decide(SettingsCloseIntent.WindowDismiss, isDirty: false, isBusy: false, isConfirming: false));
        Assert.Equal(
            SettingsCloseDecision.ConfirmDiscard,
            SettingsClosePolicy.Decide(SettingsCloseIntent.WindowDismiss, isDirty: true, isBusy: false, isConfirming: false));
        Assert.Equal(
            SettingsCloseDecision.Block,
            SettingsClosePolicy.Decide(SettingsCloseIntent.WindowDismiss, isDirty: true, isBusy: true, isConfirming: false));
        Assert.Equal(
            SettingsCloseDecision.Block,
            SettingsClosePolicy.Decide(SettingsCloseIntent.WindowDismiss, isDirty: false, isBusy: false, isConfirming: true));
        Assert.Equal(
            SettingsCloseDecision.Block,
            SettingsClosePolicy.Decide(SettingsCloseIntent.WindowDismiss, isDirty: true, isBusy: false, isConfirming: true));
    }

    [Fact]
    public void ShutdownAlwaysClosesWithoutGuardOrPrompt()
    {
        foreach (var isDirty in new[] { false, true })
        {
            foreach (var isBusy in new[] { false, true })
            {
                foreach (var isConfirming in new[] { false, true })
                {
                    Assert.Equal(
                        SettingsCloseDecision.Close,
                        SettingsClosePolicy.Decide(
                            SettingsCloseIntent.Shutdown,
                            isDirty,
                            isBusy,
                            isConfirming));
                }
            }
        }
    }

    [Fact]
    public void DraftDirtyFactsMapCleanRecoveryInvalidStagedAndPartialStates()
    {
        var clean = CreateDraft();
        Assert.False(clean.IsDirty);
        Assert.Equal(
            SettingsCloseDecision.Close,
            SettingsClosePolicy.Decide(SettingsCloseIntent.WindowDismiss, clean.IsDirty, isBusy: false, isConfirming: false));

        var recovery = CreateDraft(displayRecoveryPending: true, notificationRecoveryPending: true);
        Assert.True(recovery.DisplayRecoveryPending);
        Assert.True(recovery.NotificationRecoveryPending);
        Assert.False(recovery.IsDirty);
        Assert.Equal(
            SettingsCloseDecision.Close,
            SettingsClosePolicy.Decide(SettingsCloseIntent.WindowDismiss, recovery.IsDirty, isBusy: false, isConfirming: false));

        var invalid = CreateDraft(notifications: EnabledNotifications());
        invalid.Notifications.SetThresholdText(NotificationThresholdKind.ResourceHigh, "70");
        invalid.Notifications.SetThresholdText(NotificationThresholdKind.ResourceClear, "70");
        Assert.False(invalid.IsValid);
        Assert.True(invalid.IsDirty);
        Assert.Equal(
            SettingsCloseDecision.ConfirmDiscard,
            SettingsClosePolicy.Decide(SettingsCloseIntent.WindowDismiss, invalid.IsDirty, isBusy: false, isConfirming: false));

        var stagedDefaults = CreateDraft(
            startup: new StartupRegistrationSnapshot(
                StartupRegistrationStatus.Stale,
                "\"C:\\Old\\BaboJUPulse.exe\""));
        stagedDefaults.ResetToDefaults();
        Assert.True(stagedDefaults.IsDirty);
        Assert.True(stagedDefaults.Startup.IsRemovalStaged);
        Assert.Equal(
            SettingsCloseDecision.ConfirmDiscard,
            SettingsClosePolicy.Decide(
                SettingsCloseIntent.WindowDismiss,
                stagedDefaults.IsDirty,
                isBusy: false,
                isConfirming: false));

        var stagedRepair = CreateDraft(
            startup: new StartupRegistrationSnapshot(
                StartupRegistrationStatus.Stale,
                "\"C:\\Old\\BaboJUPulse.exe\""));
        Assert.True(stagedRepair.Startup.RequestRepair());
        Assert.Equal(
            SettingsCloseDecision.ConfirmDiscard,
            SettingsClosePolicy.Decide(
                SettingsCloseIntent.WindowDismiss,
                stagedRepair.IsDirty,
                isBusy: false,
                isConfirming: false));

        var partial = CreateStagedPartial();
        Assert.False(partial.IsAccountSectionPending);
        Assert.True(partial.IsNotificationSectionPending);
        Assert.True(partial.IsDirty);
        Assert.Equal(
            SettingsCloseDecision.ConfirmDiscard,
            SettingsClosePolicy.Decide(SettingsCloseIntent.WindowDismiss, partial.IsDirty, isBusy: false, isConfirming: false));

        Assert.Equal(
            SettingsCloseDecision.Block,
            SettingsClosePolicy.Decide(SettingsCloseIntent.WindowDismiss, partial.IsDirty, isBusy: true, isConfirming: false));
    }

    [Fact]
    public void TransientInvalidThresholdDraftChangesOnlyUnderExplicitNormalization()
    {
        var preserved = new NotificationPreferencesDraft(EnabledNotifications());
        preserved.SetThresholdText(NotificationThresholdKind.ResourceHigh, "0");
        Assert.Equal("0", preserved.ResourceHigh.RawText);
        Assert.True(preserved.IsDirty);
        Assert.False(preserved.IsValid);
        Assert.True(preserved.ResourceHigh.IsInvalid);

        var blank = new NotificationPreferencesDraft(EnabledNotifications());
        blank.SetThresholdText(NotificationThresholdKind.ResourceHigh, string.Empty);
        Assert.Equal(string.Empty, blank.ResourceHigh.RawText);
        Assert.True(blank.IsDirty);
        Assert.False(blank.IsValid);

        var normalized = new NotificationPreferencesDraft(EnabledNotifications());
        normalized.SetThresholdText(NotificationThresholdKind.ResourceHigh, "0");
        Assert.True(normalized.NormalizeThreshold(NotificationThresholdKind.ResourceHigh));
        Assert.Equal("1", normalized.ResourceHigh.RawText);
        Assert.True(normalized.IsDirty);
        Assert.False(normalized.IsValid);

        Assert.True(blank.NormalizeThreshold(NotificationThresholdKind.ResourceHigh));
        Assert.Equal("71", blank.ResourceHigh.RawText);
        Assert.True(blank.IsValid);
    }

    [Fact]
    public void DismissalPreservesRawTransientDraftWhileExplicitFocusLossNormalizes()
    {
        var keepEditing = new NotificationPreferencesDraft(EnabledNotifications());
        keepEditing.SetThresholdText(NotificationThresholdKind.ResourceHigh, "0");
        Assert.Equal("0", keepEditing.ResourceHigh.RawText);
        Assert.True(keepEditing.IsDirty);
        Assert.False(keepEditing.IsValid);

        var blankKeepEditing = new NotificationPreferencesDraft(EnabledNotifications());
        blankKeepEditing.SetThresholdText(NotificationThresholdKind.ResourceHigh, string.Empty);
        Assert.Equal(string.Empty, blankKeepEditing.ResourceHigh.RawText);
        Assert.True(blankKeepEditing.IsDirty);
        Assert.False(blankKeepEditing.IsValid);

        var explicitFocusLoss = new NotificationPreferencesDraft(EnabledNotifications());
        explicitFocusLoss.SetThresholdText(NotificationThresholdKind.ResourceHigh, "0");
        Assert.True(explicitFocusLoss.NormalizeThreshold(NotificationThresholdKind.ResourceHigh));
        Assert.Equal("1", explicitFocusLoss.ResourceHigh.RawText);

        var noncanonicalValid = new NotificationPreferencesDraft(EnabledNotifications());
        noncanonicalValid.ResourceHigh.SetRawText("080", 80);
        Assert.Equal("080", noncanonicalValid.ResourceHigh.RawText);
        Assert.True(noncanonicalValid.IsValid);
        Assert.True(noncanonicalValid.IsDirty);
        Assert.True(noncanonicalValid.NormalizeThreshold(NotificationThresholdKind.ResourceHigh));
        Assert.Equal("80", noncanonicalValid.ResourceHigh.RawText);
        Assert.False(noncanonicalValid.IsDirty);
    }

    private static SettingsDraft CreateStagedPartial()
    {
        var display = DisplayPreferences.Default with
        {
            AccountOrder = [First, Second],
        };
        var snapshot = new AccountOrderSnapshot(
            [
                new AccountOrderEntry(First, "Codex", "first", Enabled: true),
                new AccountOrderEntry(Second, "Codex", "second", Enabled: true),
            ],
            IsAuthoritative: true);
        var draft = new SettingsDraft(
            display,
            snapshot,
            NotificationPreferences.Default,
            new StartupRegistrationSnapshot(StartupRegistrationStatus.Absent),
            canRegisterCurrentExecutable: true);
        draft.ResetToDefaults();
        Assert.True(draft.Notifications.SetNotificationsEnabled(true));
        Assert.True(draft.IsAccountSectionPending);
        Assert.True(draft.IsNotificationSectionPending);
        draft.AcceptDisplayApplied(display, [First, Second], snapshot);
        return draft;
    }

    private static SettingsDraft CreateDraft(
        bool displayRecoveryPending = false,
        bool notificationRecoveryPending = false,
        NotificationPreferences? notifications = null,
        StartupRegistrationSnapshot? startup = null) =>
        new(
            DisplayPreferences.Default,
            new AccountOrderSnapshot([], IsAuthoritative: true),
            notifications ?? NotificationPreferences.Default,
            startup ?? new StartupRegistrationSnapshot(StartupRegistrationStatus.Absent),
            canRegisterCurrentExecutable: true,
            currentExecutableFailureMessage: null,
            displayRecoveryPending: displayRecoveryPending,
            notificationRecoveryPending: notificationRecoveryPending,
            displayRecoveryMessage: displayRecoveryPending ? "Saved Account order preferences could not be read." : null,
            notificationRecoveryMessage: notificationRecoveryPending ? "Saved notification preferences could not be read." : null);

    private static NotificationPreferences EnabledNotifications() =>
        new(
            isEnabled: true,
            resourceAlertsEnabled: true,
            quotaAlertsEnabled: true,
            resourceHighPercent: 80,
            resourceClearPercent: 70,
            quotaLowRemainingPercent: 20,
            quotaClearRemainingPercent: 30);
}
