using BaboJUPulse.Core.Presentation.Settings;
using BaboJUPulse.Core.SharedDomain.Notifications;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;
using BaboJUPulse.Core.SharedDomain.Startup;

namespace BaboJUPulse.Core.Tests;

public sealed class SettingsDraftTests
{
    private static readonly Guid First = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Second = Guid.Parse("00000000-0000-0000-0000-000000000002");

    private static readonly DisplayPreferences Display = DisplayPreferences.Default with
    {
        AccountOrder = [First, Second],
    };

    private static readonly NotificationPreferences Notifications = new(
        isEnabled: true,
        resourceAlertsEnabled: true,
        quotaAlertsEnabled: true,
        resourceHighPercent: 80,
        resourceClearPercent: 70,
        quotaLowRemainingPercent: 20,
        quotaClearRemainingPercent: 30);

    [Fact]
    public void AccountLoadFailureDisablesOnlyTheAccountSection()
    {
        var draft = CreateDraft(accountSnapshot: null, accountSnapshotSpecified: true);

        Assert.False(draft.AccountSectionAvailable);
        Assert.Empty(draft.AccountOrder);
        Assert.False(draft.MoveAccountUp(First));
        Assert.False(draft.IsAccountSectionPending);
        Assert.False(draft.IsDirty);
        Assert.True(draft.IsValid);
        Assert.Contains("could not be read", draft.AccountSectionHelpText, StringComparison.OrdinalIgnoreCase);

        Assert.True(draft.Notifications.SetNotificationsEnabled(false));
        Assert.True(draft.IsDirty);
        Assert.True(draft.IsNotificationSectionPending);
        draft.ResetToDefaults();
        Assert.True(draft.Notifications.ResetRequested);
        Assert.True(draft.IsDirty);
        draft.RevertToApplied();
        Assert.False(draft.IsDirty);
    }

    [Fact]
    public void RecoveryWarningsAreSeparateFromDirtyAndClearedByExplicitAppliedState()
    {
        var draft = CreateDraft(
            displayRecoveryPending: true,
            notificationRecoveryPending: true,
            startupState: new StartupRegistrationSnapshot(StartupRegistrationStatus.Absent));
        Assert.False(draft.Startup.IsToggleOn);

        Assert.False(draft.IsDirty);
        Assert.False(draft.IsAccountSectionPending);
        Assert.False(draft.IsNotificationSectionPending);
        Assert.False(draft.IsStartupSectionPending);
        Assert.True(draft.DisplayRecoveryPending);
        Assert.True(draft.NotificationRecoveryPending);

        draft.RevertToApplied();
        Assert.False(draft.IsDirty);
        Assert.False(draft.IsAccountSectionPending);
        Assert.False(draft.IsNotificationSectionPending);
        Assert.True(draft.DisplayRecoveryPending);
        Assert.True(draft.NotificationRecoveryPending);

        draft.ResetToDefaults();
        Assert.True(draft.IsDirty);
        Assert.True(draft.IsAccountSectionPending);
        Assert.True(draft.IsNotificationSectionPending);
        Assert.True(draft.AccountResetRequested);
        Assert.True(draft.Notifications.ResetRequested);
        Assert.True(draft.DisplayRecoveryPending);
        Assert.True(draft.NotificationRecoveryPending);

        draft.AcceptDisplayApplied(
            Display,
            [Second, First],
            new AccountOrderSnapshot(Accounts(), IsAuthoritative: true));
        draft.Notifications.AcceptApplied(Notifications);
        Assert.False(draft.IsDirty);
        Assert.False(draft.DisplayRecoveryPending);
        Assert.False(draft.NotificationRecoveryPending);
        Assert.Equal([Second, First], draft.AccountOrderIds);

        Assert.True(draft.MoveAccountUp(First));
        Assert.True(draft.IsDirty);
        Assert.False(draft.MoveAccountUp(First));
        Assert.True(draft.IsDirty);
        draft.RevertToApplied();
        Assert.False(draft.IsDirty);

        draft.Notifications.SetThresholdText(NotificationThresholdKind.ResourceHigh, "70");
        draft.Notifications.SetThresholdText(NotificationThresholdKind.ResourceClear, "70");
        Assert.False(draft.IsValid);
        Assert.False(draft.CanApply);
        Assert.Equal("Fix invalid thresholds to apply.", draft.ApplyTooltip);
        Assert.True(draft.IsDirty);
        draft.RevertToApplied();
        Assert.True(draft.IsValid);
        Assert.False(draft.IsDirty);
        Assert.False(draft.CanApply);
        Assert.Equal("No changes to apply.", draft.ApplyTooltip);

        Assert.True(draft.Startup.SetEnabled(true));
        Assert.True(draft.IsStartupSectionPending);
        Assert.True(draft.IsDirty);
        Assert.Equal(StartupDraftIntent.Enable, draft.Startup.Intent);
        draft.RevertToApplied();
        Assert.False(draft.IsStartupSectionPending);
        Assert.False(draft.IsDirty);
    }

    [Fact]
    public void AnAccountMovesOneStepAndStopsAtBothEnds()
    {
        var draft = CreateDraft();
        Assert.Equal([First, Second], draft.AccountOrderIds);

        Assert.False(draft.MoveAccountUp(First));
        Assert.False(draft.MoveAccountDown(Second));
        Assert.Equal([First, Second], draft.AccountOrderIds);

        Assert.True(draft.MoveAccountDown(First));
        Assert.Equal([Second, First], draft.AccountOrderIds);
        Assert.True(draft.MoveAccountUp(First));
        Assert.Equal([First, Second], draft.AccountOrderIds);
    }

    [Fact]
    public void ResetStagesDefaultsForEverySectionAndEligibleStartupOff()
    {
        var registered = CreateDraft(
            startupState: new StartupRegistrationSnapshot(
                StartupRegistrationStatus.Registered,
                "\"C:\\Apps\\BaboJUPulse\\BaboJUPulse.exe\""));
        registered.Notifications.SetNotificationsEnabled(true);
        registered.Notifications.SetThresholdText(NotificationThresholdKind.ResourceHigh, "75");
        registered.MoveAccountUp(Second);

        registered.ResetToDefaults();

        Assert.True(registered.AccountResetRequested);
        Assert.Equal([First, Second], registered.AccountOrderIds);
        Assert.True(registered.Notifications.ResetRequested);
        Assert.False(registered.Notifications.IsEnabled);
        Assert.False(registered.Notifications.ResourceAlertsEnabled);
        Assert.False(registered.Notifications.QuotaAlertsEnabled);
        Assert.Equal("90", registered.Notifications.ResourceHigh.RawText);
        Assert.Equal("85", registered.Notifications.ResourceClear.RawText);
        Assert.Equal("90", registered.Notifications.QuotaLow.RawText);
        Assert.Equal("85", registered.Notifications.QuotaClear.RawText);
        Assert.Equal(StartupDraftIntent.Disable, registered.Startup.Intent);
        Assert.False(registered.Startup.IsToggleOn);
        Assert.True(registered.IsDirty);

        var stale = CreateDraft(
            startupState: new StartupRegistrationSnapshot(
                StartupRegistrationStatus.Stale,
                "\"C:\\Old\\BaboJUPulse.exe\""));
        stale.ResetToDefaults();
        Assert.Equal(StartupDraftIntent.RemoveStale, stale.Startup.Intent);
        Assert.Equal(StartupConfirmationRequest.RemoveStale, stale.Startup.ConfirmationRequest);

        var absent = CreateDraft(
            startupState: new StartupRegistrationSnapshot(StartupRegistrationStatus.Absent));
        absent.ResetToDefaults();
        Assert.Equal(StartupDraftIntent.None, absent.Startup.Intent);
        Assert.False(absent.Startup.IsToggleOn);

        var conflicting = CreateDraft(
            startupState: new StartupRegistrationSnapshot(
                StartupRegistrationStatus.Conflicting,
                "\"C:\\Old\\BaboJUPulse.exe\""));
        conflicting.ResetToDefaults();
        Assert.Equal(StartupDraftIntent.None, conflicting.Startup.Intent);
        Assert.False(conflicting.Startup.IsToggleOn);
        Assert.Equal(StartupRegistrationStatus.Conflicting, conflicting.Startup.Status);

        var unavailable = CreateDraft(
            startupState: new StartupRegistrationSnapshot(
                StartupRegistrationStatus.Unavailable,
                Failure: StartupRegistrationFailure.AccessDenied));
        unavailable.ResetToDefaults();
        Assert.Equal(StartupDraftIntent.None, unavailable.Startup.Intent);
        Assert.Equal(StartupRegistrationStatus.Unavailable, unavailable.Startup.Status);
    }

    [Fact]
    public void RevertRestoresLastAppliedBaselinesAndClearsSectionErrors()
    {
        var draft = CreateDraft();
        draft.MoveAccountUp(Second);
        Assert.True(draft.Notifications.SetNotificationsEnabled(false));
        draft.Notifications.SetThresholdText(NotificationThresholdKind.QuotaLow, "75");
        Assert.True(draft.Startup.SetEnabled(false));
        Assert.Equal(StartupDraftIntent.Disable, draft.Startup.Intent);
        draft.SetSectionError(SettingsSection.Account, "Account error.");
        draft.SetSectionError(SettingsSection.Notifications, "Notification error.");
        draft.SetSectionError(SettingsSection.Startup, "Startup error.");
        Assert.True(draft.HasAccountSectionError);
        Assert.True(draft.HasNotificationSectionError);
        Assert.True(draft.HasStartupSectionError);

        draft.RevertToApplied();

        Assert.Equal([First, Second], draft.AccountOrderIds);
        Assert.False(draft.AccountResetRequested);
        Assert.True(draft.Notifications.IsEnabled);
        Assert.False(draft.Notifications.ResetRequested);
        Assert.Equal("80", draft.Notifications.QuotaLow.RawText);
        Assert.Equal(StartupDraftIntent.None, draft.Startup.Intent);
        Assert.True(draft.Startup.IsToggleOn);
        Assert.False(draft.HasAccountSectionError);
        Assert.False(draft.HasNotificationSectionError);
        Assert.False(draft.HasStartupSectionError);
        Assert.False(draft.IsDirty);
    }

    [Fact]
    public void NotificationsPropertyChangesRaiseDraftDirtyAndValidationNotifications()
    {
        var draft = CreateDraft();
        var changed = new HashSet<string>(StringComparer.Ordinal);
        draft.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is not null)
            {
                changed.Add(args.PropertyName);
            }
        };

        draft.Notifications.SetThresholdText(NotificationThresholdKind.ResourceHigh, "120");
        draft.Notifications.SetThresholdText(NotificationThresholdKind.ResourceHigh, "70");

        Assert.Contains(nameof(SettingsDraft.IsDirty), changed);
        Assert.Contains(nameof(SettingsDraft.IsValid), changed);
        Assert.Contains(nameof(SettingsDraft.CanApply), changed);
        Assert.Contains(nameof(SettingsDraft.ApplyTooltip), changed);
    }

    [Fact]
    public void ApplyActionabilityCombinesDirtyAndValidityAndUsesPrecedenceTooltip()
    {
        var clean = CreateDraft();
        Assert.False(clean.IsDirty);
        Assert.True(clean.IsValid);
        Assert.False(clean.CanApply);
        Assert.Equal("No changes to apply.", clean.ApplyTooltip);

        var recovery = CreateDraft(
            displayRecoveryPending: true,
            notificationRecoveryPending: true);
        Assert.True(recovery.DisplayRecoveryPending);
        Assert.True(recovery.NotificationRecoveryPending);
        Assert.False(recovery.IsDirty);
        Assert.True(recovery.IsValid);
        Assert.False(recovery.CanApply);
        Assert.Equal("No changes to apply.", recovery.ApplyTooltip);

        var cleanDefaults = CreateDraft(
            accountSnapshot: null,
            accountSnapshotSpecified: true,
            notifications: NotificationPreferences.Default,
            startupState: new StartupRegistrationSnapshot(StartupRegistrationStatus.Absent));
        Assert.False(cleanDefaults.IsDirty);
        Assert.False(cleanDefaults.CanApply);
        Assert.Equal("No changes to apply.", cleanDefaults.ApplyTooltip);
        cleanDefaults.ResetToDefaults();
        Assert.True(cleanDefaults.Notifications.ResetRequested);
        Assert.True(cleanDefaults.IsDirty);
        Assert.True(cleanDefaults.IsValid);
        Assert.True(cleanDefaults.CanApply);
        Assert.Equal("Apply changes.", cleanDefaults.ApplyTooltip);

        Assert.True(clean.Notifications.SetNotificationsEnabled(false));
        Assert.True(clean.IsDirty);
        Assert.True(clean.IsValid);
        Assert.True(clean.CanApply);
        Assert.Equal("Apply changes.", clean.ApplyTooltip);

        clean.Notifications.SetThresholdText(NotificationThresholdKind.ResourceHigh, "70");
        clean.Notifications.SetThresholdText(NotificationThresholdKind.ResourceClear, "70");
        Assert.True(clean.IsDirty);
        Assert.False(clean.IsValid);
        Assert.False(clean.CanApply);
        Assert.Equal("Fix invalid thresholds to apply.", clean.ApplyTooltip);

        clean.Notifications.SetThresholdText(NotificationThresholdKind.ResourceHigh, "80");
        clean.Notifications.SetThresholdText(NotificationThresholdKind.ResourceClear, "70");
        Assert.True(clean.IsDirty);
        Assert.True(clean.IsValid);
        Assert.True(clean.CanApply);
        Assert.Equal("Apply changes.", clean.ApplyTooltip);

        clean.RevertToApplied();
        Assert.False(clean.IsDirty);
        Assert.True(clean.IsValid);
        Assert.False(clean.CanApply);
        Assert.Equal("No changes to apply.", clean.ApplyTooltip);

        var changed = new HashSet<string>(StringComparer.Ordinal);
        clean.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is not null)
            {
                changed.Add(args.PropertyName);
            }
        };
        Assert.True(clean.Notifications.SetNotificationsEnabled(false));
        Assert.Contains(nameof(SettingsDraft.IsDirty), changed);
        Assert.Contains(nameof(SettingsDraft.CanApply), changed);
        Assert.Contains(nameof(SettingsDraft.ApplyTooltip), changed);
    }

    [Fact]
    public void StartupStatusShowsOnlyAttemptErrorCaptionsAndKeepsIndependentErrorState()
    {
        var draft = CreateDraft(
            startupState: new StartupRegistrationSnapshot(
                StartupRegistrationStatus.Stale,
                "\"C:\\Old\\BaboJUPulse.exe\""));
        Assert.False(draft.HasStartupStatus);
        Assert.Equal(string.Empty, draft.StartupStatusText);
        Assert.False(draft.Startup.IsRepairStaged);
        Assert.False(draft.Startup.IsRemovalStaged);

        var changed = new HashSet<string>(StringComparer.Ordinal);
        draft.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is not null)
            {
                changed.Add(args.PropertyName);
            }
        };
        draft.SetSectionError(SettingsSection.Startup, StartupRegistrationMessages.StateChanged);
        Assert.False(draft.IsDirty);
        Assert.True(draft.HasStartupSectionError);
        Assert.True(draft.HasStartupStatus);
        Assert.Equal("Check startup setting", draft.StartupStatusText);
        Assert.Contains(nameof(SettingsDraft.StartupStatusText), changed);
        Assert.Contains(nameof(SettingsDraft.HasStartupStatus), changed);
        draft.ClearSectionError(SettingsSection.Startup);
        Assert.False(draft.HasStartupStatus);
        Assert.Equal(string.Empty, draft.StartupStatusText);

        Assert.True(draft.Startup.RequestRepair());
        Assert.True(draft.IsDirty);
        Assert.True(draft.Startup.IsRepairStaged);
        Assert.False(draft.Startup.IsRemovalStaged);
        Assert.False(draft.HasStartupStatus);
        Assert.Equal(string.Empty, draft.StartupStatusText);
        draft.SetSectionError(SettingsSection.Startup, StartupRegistrationMessages.MutationUnchanged);
        Assert.True(draft.HasStartupSectionError);
        Assert.True(draft.HasStartupStatus);
        Assert.Equal("Repair not applied", draft.StartupStatusText);
        draft.ClearSectionError(SettingsSection.Startup);
        Assert.Equal(string.Empty, draft.StartupStatusText);
        Assert.False(draft.HasStartupStatus);
        Assert.True(draft.Startup.IsRepairStaged);
        Assert.True(draft.IsDirty);

        Assert.True(draft.Startup.SetEnabled(false));
        Assert.True(draft.Startup.IsRemovalStaged);
        Assert.False(draft.Startup.IsRepairStaged);
        Assert.False(draft.HasStartupStatus);
        Assert.Equal(string.Empty, draft.StartupStatusText);
        draft.SetSectionError(SettingsSection.Startup, StartupRegistrationMessages.VerificationUnavailable);
        Assert.True(draft.HasStartupSectionError);
        Assert.True(draft.HasStartupStatus);
        Assert.Equal("Check startup setting", draft.StartupStatusText);

        Assert.True(draft.Startup.SetEnabled(true));
        Assert.Equal(StartupDraftIntent.None, draft.Startup.Intent);
        Assert.False(draft.Startup.IsRemovalStaged);
        Assert.True(draft.HasStartupSectionError);
        Assert.True(draft.HasStartupStatus);
        Assert.Equal("Check startup setting", draft.StartupStatusText);
    }

    [Fact]
    public void StartupFreshActionCaptionOverridesStaleSectionErrorWithoutClearingError()
    {
        const string rawCommand = "\"C:\\Old\\BaboJUPulse.exe\"";
        var rejected = CreateDraft(
            startupState: new StartupRegistrationSnapshot(
                StartupRegistrationStatus.Stale,
                rawCommand));
        rejected.Startup.AcceptObserved(new StartupRegistrationSnapshot(
            StartupRegistrationStatus.Stale,
            "\"C:\\Other\\BaboJUPulse.exe\""));
        rejected.SetSectionError(SettingsSection.Startup, StartupRegistrationMessages.StateChanged);
        Assert.Equal("Check startup setting", rejected.StartupStatusText);
        Assert.True(rejected.HasStartupStatus);
        Assert.True(rejected.HasStartupSectionError);

        Assert.True(rejected.Startup.RequestRepair());
        Assert.True(rejected.Startup.IsRepairStaged);
        Assert.False(rejected.HasStartupStatus);
        Assert.Equal(string.Empty, rejected.StartupStatusText);
        Assert.NotEqual("Repair not applied", rejected.StartupStatusText);
        Assert.True(rejected.HasStartupSectionError);
        Assert.Equal(StartupRegistrationMessages.StateChanged, rejected.StartupSectionError);

        var failedRepair = CreateDraft(
            startupState: new StartupRegistrationSnapshot(
                StartupRegistrationStatus.Stale,
                rawCommand));
        Assert.True(failedRepair.Startup.RequestRepair());
        failedRepair.SetSectionError(SettingsSection.Startup, StartupRegistrationMessages.MutationUnchanged);
        Assert.Equal("Repair not applied", failedRepair.StartupStatusText);
        Assert.True(failedRepair.HasStartupStatus);
        Assert.True(failedRepair.HasStartupSectionError);

        Assert.True(failedRepair.Startup.SetEnabled(false));
        Assert.True(failedRepair.Startup.IsRemovalStaged);
        Assert.False(failedRepair.HasStartupStatus);
        Assert.Equal(string.Empty, failedRepair.StartupStatusText);
        Assert.NotEqual("Check startup setting", failedRepair.StartupStatusText);
        Assert.True(failedRepair.HasStartupSectionError);
        Assert.Equal(StartupRegistrationMessages.MutationUnchanged, failedRepair.StartupSectionError);

        failedRepair.SetSectionError(SettingsSection.Startup, StartupRegistrationMessages.MutationUnchanged);
        Assert.Equal("Check startup setting", failedRepair.StartupStatusText);
        Assert.True(failedRepair.HasStartupStatus);
        Assert.True(failedRepair.HasStartupSectionError);
        Assert.Equal(StartupRegistrationMessages.MutationUnchanged, failedRepair.StartupSectionError);
    }

    [Fact]
    public void AcceptDisplayAppliedDeduplicatesSnapshotAccountsWithoutThrowing()
    {
        var draft = CreateDraft();
        var duplicateFirst = new AccountOrderEntry(First, "Codex", "first-again", Enabled: false);

        draft.AcceptDisplayApplied(
            Display,
            [Second, First],
            new AccountOrderSnapshot(
                [Accounts()[0], duplicateFirst, Accounts()[1]],
                IsAuthoritative: true));

        Assert.Equal([Second, First], draft.AccountOrderIds);
        Assert.Equal("first", draft.AccountOrder.Single(entry => entry.AccountId == First).Alias);
    }

    [Fact]
    public void StartupRegistrationMessagesDoNotLeakRawRegistryContent()
    {
        const string raw = "\"C:\\Old\\BaboJUPulse.exe\"";
        var draft = CreateDraft(
            startupState: new StartupRegistrationSnapshot(StartupRegistrationStatus.Stale, raw));

        Assert.DoesNotContain("C:\\Old", draft.Startup.TooltipText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("C:\\Old", draft.Startup.WarningTooltip, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("C:\\Old", draft.Startup.HelpText, StringComparison.OrdinalIgnoreCase);
    }

    private static SettingsDraft CreateDraft(
        AccountOrderSnapshot? accountSnapshot = null,
        bool accountSnapshotSpecified = false,
        DisplayPreferences? display = null,
        NotificationPreferences? notifications = null,
        StartupRegistrationSnapshot? startupState = null,
        bool canRegisterCurrentExecutable = true,
        bool displayRecoveryPending = false,
        bool notificationRecoveryPending = false)
    {
        var snapshot = accountSnapshotSpecified
            ? accountSnapshot
            : new AccountOrderSnapshot(Accounts(), IsAuthoritative: true);
        return new SettingsDraft(
            display ?? Display,
            snapshot,
            notifications ?? Notifications,
            startupState ?? new StartupRegistrationSnapshot(
                StartupRegistrationStatus.Registered,
                "\"C:\\Apps\\BaboJUPulse\\BaboJUPulse.exe\""),
            canRegisterCurrentExecutable,
            currentExecutableFailureMessage: null,
            displayRecoveryPending,
            notificationRecoveryPending,
            displayRecoveryPending ? "Saved account order preferences could not be read." : null,
            notificationRecoveryPending ? "Saved notification preferences could not be read." : null);
    }

    private static AccountOrderEntry[] Accounts() =>
    [
        new AccountOrderEntry(First, "Codex", "first", Enabled: true),
        new AccountOrderEntry(Second, "Codex", "second", Enabled: true),
    ];
}
