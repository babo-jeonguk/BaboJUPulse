using System.Text;
using BaboJUPulse.Core.Notifications;
using BaboJUPulse.Core.Preferences;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Startup;

namespace BaboJUPulse.Core.Tests;

public sealed class SettingsApplyCoordinatorTests
{
    [Fact]
    public async Task CleanDraftReturnsNoChangesWithoutWritesOrPublications()
    {
        using var environment = await CoordinatorEnvironment.CreateAsync();
        var draft = environment.CreateDraft();
        var result = await environment.ApplyAsync(draft);

        CoordinatorAssertions.AssertCleanNoChanges(environment, draft, result);
    }

    [Fact]
    public async Task SequentialApplySavesAllSectionsAndAdoptsBaselines()
    {
        using var environment = await CoordinatorEnvironment.CreateAsync();
        var draft = CoordinatorStaging.StageAll(environment);
        var result = await environment.ApplyAsync(draft);

        CoordinatorAssertions.AssertSequentialSuccess(environment, draft, result);
    }

    [Fact]
    public async Task AccountSnapshotFailureStopsBeforeAnyWriteOrConfirmation()
    {
        using var environment = await CoordinatorEnvironment.CreateAsync();
        environment.FailSnapshotLoad();
        var draft = CoordinatorStaging.StageAll(environment);
        var result = await environment.ApplyAsync(draft);

        CoordinatorAssertions.AssertSnapshotFailure(environment, draft, result);
    }

    [Fact]
    public async Task AccountSaveFailureStopsBeforeLaterSectionsAndKeepsDraft()
    {
        using var environment = await CoordinatorEnvironment.CreateAsync();
        environment.FailDisplayWrites();
        var draft = CoordinatorStaging.StageAll(environment);
        var result = await environment.ApplyAsync(draft);

        CoordinatorAssertions.AssertAccountSaveFailure(environment, draft, result);
    }

    [Fact]
    public async Task PartialApplyAdoptsAccountBaselineAndRetryOnlyPendingSections()
    {
        using var environment = await CoordinatorEnvironment.CreateAsync();
        environment.FailNotificationWrites();
        var draft = CoordinatorStaging.StageAll(environment);
        var first = await environment.ApplyAsync(draft);

        CoordinatorAssertions.AssertPartialApply(environment, draft, first);

        environment.AllowNotificationWrites();
        var retry = await environment.ApplyAsync(draft);

        CoordinatorAssertions.AssertPartialRetry(environment, draft, retry);
    }

    [Fact]
    public async Task StartupRepairConfirmationDeclinedBlocksAllWrites()
    {
        using var environment = await CoordinatorStaging.CreateStaleAsync();
        var draft = CoordinatorStaging.StageAllRepair(environment);
        environment.EnqueueConfirmations(false);
        var result = await environment.ApplyAsync(draft);

        CoordinatorAssertions.AssertRepairDeclined(environment, draft, result);
    }

    [Fact]
    public async Task StartupRepairConfirmationApprovedAppliesAllSections()
    {
        using var environment = await CoordinatorStaging.CreateStaleAsync();
        var draft = CoordinatorStaging.StageAllRepair(environment);
        environment.EnqueueConfirmations(true);
        var result = await environment.ApplyAsync(draft);

        CoordinatorAssertions.AssertRepairApproved(environment, draft, result);
    }

    [Fact]
    public async Task GlobalResetStagesDefaultsAndProtectsStaleRemovalWithConfirmation()
    {
        using var environment = await CoordinatorStaging.CreateResetAsync();
        var draft = CoordinatorStaging.StageReset(environment);
        environment.EnqueueConfirmations(false);
        var declined = await environment.ApplyAsync(draft);

        CoordinatorAssertions.AssertResetDeclined(environment, draft, declined);

        environment.EnqueueConfirmations(true);
        var applied = await environment.ApplyAsync(draft);

        CoordinatorAssertions.AssertResetApplied(environment, draft, applied);
    }

    [Fact]
    public async Task StartupRejectedStateChangeAdoptsObservedAndRequiresFreshChoice()
    {
        using var environment = await CoordinatorStaging.CreateStaleAsync();
        var draft = CoordinatorStaging.StageRepair(environment);
        environment.SetStartupValue(CoordinatorEnvironment.CurrentCommand);
        environment.EnqueueConfirmations(true);
        var result = await environment.ApplyAsync(draft);

        CoordinatorAssertions.AssertStartupRejected(environment, draft, result);

        var retry = await environment.ApplyAsync(draft);

        CoordinatorAssertions.AssertStartupRejectedRetry(environment, retry);
    }

    [Fact]
    public async Task StartupUnchangedFailureKeepsIntentAndReconfirmsOnRetry()
    {
        using var environment = await CoordinatorStaging.CreateStaleWriteFailureAsync();
        var draft = CoordinatorStaging.StageRepair(environment);
        environment.EnqueueConfirmations(true, true);
        var first = await environment.ApplyAsync(draft);

        CoordinatorAssertions.AssertStartupUnchangedFailure(environment, draft, first, expectedWriteCount: 1);

        var second = await environment.ApplyAsync(draft);

        CoordinatorAssertions.AssertStartupUnchangedFailure(environment, draft, second, expectedWriteCount: 2);
    }

    [Fact]
    public async Task StartupVerificationFailedRereadsAndDoesNotAutoRetry()
    {
        using var environment = await CoordinatorStaging.CreateVerificationFailureAsync();
        var draft = CoordinatorStaging.StageStartupEnable(environment);
        var result = await environment.ApplyAsync(draft);

        CoordinatorAssertions.AssertStartupVerificationFailed(environment, draft, result);

        var retry = await environment.ApplyAsync(draft);

        CoordinatorAssertions.AssertStartupVerificationRetry(environment, retry);
    }

    [Fact]
    public async Task PrevalidationStopsBeforeSnapshotOrAnyWrite()
    {
        using var environment = await CoordinatorEnvironment.CreateAsync();
        var draft = CoordinatorStaging.StageInvalidNotifications(environment);
        var result = await environment.ApplyAsync(draft);

        CoordinatorAssertions.AssertPrevalidationFailure(environment, draft, result);
    }

    [Fact]
    public async Task CanceledTokenAndStoppedSessionReturnCanceledWithoutWrites()
    {
        using var environment = await CoordinatorEnvironment.CreateAsync();
        var draft = CoordinatorStaging.StageAll(environment);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        var canceled = await environment.ApplyAsync(draft, cancellation.Token);

        CoordinatorAssertions.AssertCanceled(environment, canceled);

        environment.StopNotificationSession();
        var stopped = await environment.ApplyAsync(draft);

        CoordinatorAssertions.AssertCanceled(environment, stopped);
    }

    [Fact]
    public async Task ShutdownDuringStartupWriteReturnsCanceledWithoutLatePublication()
    {
        using var environment = await CoordinatorStaging.CreateShutdownAsync();
        var draft = CoordinatorStaging.StageStartupEnable(environment);
        var apply = environment.ApplyAsync(draft);
        await environment.WaitForStartupWriteAsync();
        environment.StopStartupSession();
        _ = await environment.StopStartupOperationsAsync();
        await environment.WaitForStartupCancellationObservedAsync();
        environment.ReleaseStartupWrite();
        var result = await apply;

        CoordinatorAssertions.AssertShutdownCanceled(environment, draft, result);
    }
}

internal static class CoordinatorStaging
{
    internal static SettingsDraft StageAll(CoordinatorEnvironment environment)
    {
        var draft = environment.CreateDraft();
        Assert.True(draft.MoveAccountUp(CoordinatorEnvironment.Second));
        EnableNotifications(draft);
        Assert.True(draft.Startup.SetEnabled(true));
        return draft;
    }

    internal static SettingsDraft StageAllRepair(CoordinatorEnvironment environment)
    {
        var draft = environment.CreateDraft();
        Assert.True(draft.MoveAccountUp(CoordinatorEnvironment.Second));
        EnableNotifications(draft);
        Assert.True(draft.Startup.RequestRepair());
        return draft;
    }

    internal static SettingsDraft StageRepair(CoordinatorEnvironment environment)
    {
        var draft = environment.CreateDraft();
        Assert.True(draft.Startup.RequestRepair());
        return draft;
    }

    internal static SettingsDraft StageStartupEnable(CoordinatorEnvironment environment)
    {
        var draft = environment.CreateDraft();
        Assert.True(draft.Startup.SetEnabled(true));
        return draft;
    }

    internal static SettingsDraft StageInvalidNotifications(CoordinatorEnvironment environment)
    {
        var draft = environment.CreateDraft();
        Assert.True(draft.MoveAccountUp(CoordinatorEnvironment.Second));
        Assert.True(draft.Notifications.SetNotificationsEnabled(true));
        draft.Notifications.SetThresholdText(NotificationThresholdKind.ResourceHigh, "80");
        draft.Notifications.SetThresholdText(NotificationThresholdKind.ResourceClear, "85");
        return draft;
    }

    internal static SettingsDraft StageReset(CoordinatorEnvironment environment)
    {
        var draft = environment.CreateDraft();
        Assert.False(draft.IsDirty);
        draft.ResetToDefaults();
        Assert.True(draft.AccountResetRequested);
        Assert.True(draft.Notifications.ResetRequested);
        Assert.Equal(StartupDraftIntent.RemoveStale, draft.Startup.Intent);
        return draft;
    }

    internal static Task<CoordinatorEnvironment> CreateStaleAsync() =>
        CoordinatorEnvironment.CreateAsync(
            startupStore: new FakeStartupRegistrationStore
            {
                Value = CoordinatorEnvironment.StaleCommand,
            });

    internal static Task<CoordinatorEnvironment> CreateStaleWriteFailureAsync() =>
        CoordinatorEnvironment.CreateAsync(
            startupStore: new FakeStartupRegistrationStore
            {
                Value = CoordinatorEnvironment.StaleCommand,
                WriteFailure = StartupRegistrationFailure.StorageFailure,
            });

    internal static Task<CoordinatorEnvironment> CreateVerificationFailureAsync() =>
        CoordinatorEnvironment.CreateAsync(
            startupStore: new FakeStartupRegistrationStore
            {
                FailReadsAfterMutation = true,
            });

    internal static Task<CoordinatorEnvironment> CreateResetAsync() =>
        CoordinatorEnvironment.CreateAsync(
            savedDisplay: ReversedDisplayPreferences(),
            savedNotifications: ConfiguredNotifications(),
            startupStore: new FakeStartupRegistrationStore
            {
                Value = CoordinatorEnvironment.StaleCommand,
            });

    internal static Task<CoordinatorEnvironment> CreateShutdownAsync() =>
        CoordinatorEnvironment.CreateAsync(
            startupStore: new FakeStartupRegistrationStore
            {
                BlockWrites = true,
                ObserveCancellation = true,
            });

    private static void EnableNotifications(SettingsDraft draft)
    {
        Assert.True(draft.Notifications.SetNotificationsEnabled(true));
        Assert.True(draft.Notifications.SetResourceAlertsEnabled(true));
        Assert.True(draft.Notifications.SetQuotaAlertsEnabled(true));
        draft.Notifications.SetThresholdText(NotificationThresholdKind.ResourceHigh, "92");
        draft.Notifications.SetThresholdText(NotificationThresholdKind.QuotaLow, "5");
    }

    private static DisplayPreferences ReversedDisplayPreferences() =>
        DisplayPreferences.Default with
        {
            AccountOrder =
            [
                CoordinatorEnvironment.Second,
                CoordinatorEnvironment.First,
            ],
        };

    private static NotificationPreferences ConfiguredNotifications() =>
        new(
            isEnabled: true,
            resourceAlertsEnabled: true,
            quotaAlertsEnabled: true,
            resourceHighPercent: 80,
            resourceClearPercent: 70,
            quotaLowRemainingPercent: 20,
            quotaClearRemainingPercent: 30);
}

internal static class CoordinatorAssertions
{
    internal static void AssertCleanNoChanges(
        CoordinatorEnvironment environment,
        SettingsDraft draft,
        SettingsApplyResult result)
    {
        Assert.False(draft.IsDirty);
        Assert.Equal(SettingsApplyOutcome.NoChanges, result.Outcome);
        Assert.False(result.AccountApplied);
        Assert.False(result.NotificationApplied);
        Assert.False(result.StartupApplied);
        Assert.Equal("No changes to apply.", result.Announcement);
        Assert.Equal(0, environment.SnapshotLoads);
        Assert.Equal(0, environment.AppliedOrderCount);
        Assert.Equal(0, environment.AppliedNotificationCount);
        Assert.Equal(0, environment.DisplayWriteCount);
        Assert.Equal(0, environment.NotificationWriteCount);
        Assert.Equal(0, environment.StartupWriteCount);
        Assert.Equal(0, environment.StartupDeleteCount);
    }

    internal static void AssertSequentialSuccess(
        CoordinatorEnvironment environment,
        SettingsDraft draft,
        SettingsApplyResult result)
    {
        Assert.Equal(SettingsApplyOutcome.Applied, result.Outcome);
        Assert.True(result.AccountApplied);
        Assert.True(result.NotificationApplied);
        Assert.True(result.StartupApplied);
        Assert.Equal("Settings applied.", result.Announcement);
        Assert.Equal(1, environment.SnapshotLoads);
        Assert.Equal(
            [CoordinatorEnvironment.Second, CoordinatorEnvironment.First],
            environment.SingleAppliedOrder);
        var appliedNotification = environment.SingleAppliedNotification;
        Assert.True(appliedNotification.IsEnabled);
        Assert.True(appliedNotification.ResourceAlertsEnabled);
        Assert.True(appliedNotification.QuotaAlertsEnabled);
        Assert.Equal(92, appliedNotification.ResourceHighPercent);
        Assert.Equal(5, appliedNotification.QuotaLowRemainingPercent);
        Assert.Equal(CoordinatorEnvironment.CurrentCommand, environment.StartupValue);
        Assert.Equal(1, environment.StartupWriteCount);
        Assert.Equal(
            [CoordinatorEnvironment.Second, CoordinatorEnvironment.First],
            environment.AppliedDisplay.AccountOrder);
        Assert.Equal(appliedNotification, environment.AppliedNotification);
        Assert.Equal(StartupRegistrationStatus.Registered, draft.Startup.Status);
        Assert.Equal(StartupDraftIntent.None, draft.Startup.Intent);
        Assert.False(draft.IsDirty);
        Assert.False(draft.HasAccountSectionError);
        Assert.False(draft.HasNotificationSectionError);
        Assert.False(draft.HasStartupSectionError);
    }

    internal static void AssertSnapshotFailure(
        CoordinatorEnvironment environment,
        SettingsDraft draft,
        SettingsApplyResult result)
    {
        Assert.Equal(SettingsApplyOutcome.Failed, result.Outcome);
        Assert.Equal(0, environment.DisplayWriteCount);
        Assert.Equal(0, environment.NotificationWriteCount);
        Assert.Equal(0, environment.StartupWriteCount);
        Assert.Equal(0, environment.StartupDeleteCount);
        Assert.Equal(0, environment.AppliedOrderCount);
        Assert.Equal(0, environment.AppliedNotificationCount);
        Assert.True(draft.HasAccountSectionError);
        Assert.False(draft.HasNotificationSectionError);
        Assert.False(draft.HasStartupSectionError);
        Assert.True(draft.IsAccountSectionPending);
        Assert.True(draft.IsNotificationSectionPending);
        Assert.True(draft.IsStartupSectionPending);
        Assert.Contains("Account order not saved.", result.Announcement, StringComparison.Ordinal);
        Assert.Contains("Notification preferences not saved.", result.Announcement, StringComparison.Ordinal);
        Assert.Contains("Startup setting not saved.", result.Announcement, StringComparison.Ordinal);
    }

    internal static void AssertAccountSaveFailure(
        CoordinatorEnvironment environment,
        SettingsDraft draft,
        SettingsApplyResult result)
    {
        Assert.Equal(SettingsApplyOutcome.Failed, result.Outcome);
        Assert.Equal(0, environment.NotificationWriteCount);
        Assert.Equal(0, environment.StartupWriteCount);
        Assert.Equal(0, environment.AppliedOrderCount);
        Assert.Equal(0, environment.AppliedNotificationCount);
        Assert.True(draft.HasAccountSectionError);
        Assert.False(draft.HasNotificationSectionError);
        Assert.False(draft.HasStartupSectionError);
        Assert.True(draft.IsAccountSectionPending);
        Assert.True(draft.IsNotificationSectionPending);
        Assert.True(draft.IsStartupSectionPending);
        Assert.Equal(StartupDraftIntent.Enable, draft.Startup.Intent);
        Assert.Contains("Account order not saved.", result.Announcement, StringComparison.Ordinal);
    }

    internal static void AssertPartialApply(
        CoordinatorEnvironment environment,
        SettingsDraft draft,
        SettingsApplyResult result)
    {
        Assert.Equal(SettingsApplyOutcome.Partial, result.Outcome);
        Assert.True(result.AccountApplied);
        Assert.False(result.NotificationApplied);
        Assert.False(result.StartupApplied);
        Assert.Equal(1, environment.SnapshotLoads);
        Assert.Equal(1, environment.AppliedOrderCount);
        Assert.Equal(0, environment.AppliedNotificationCount);
        Assert.Equal(0, environment.StartupWriteCount);
        Assert.False(draft.HasAccountSectionError);
        Assert.True(draft.HasNotificationSectionError);
        Assert.False(draft.HasStartupSectionError);
        Assert.False(draft.IsAccountSectionPending);
        Assert.True(draft.IsNotificationSectionPending);
        Assert.True(draft.IsStartupSectionPending);
        Assert.Equal(
            "Account order saved. Notification preferences not saved. Startup setting not saved.",
            result.Announcement);
    }

    internal static void AssertPartialRetry(
        CoordinatorEnvironment environment,
        SettingsDraft draft,
        SettingsApplyResult result)
    {
        Assert.Equal(SettingsApplyOutcome.Applied, result.Outcome);
        Assert.False(result.AccountApplied);
        Assert.True(result.NotificationApplied);
        Assert.True(result.StartupApplied);
        Assert.Equal(1, environment.SnapshotLoads);
        Assert.Equal(1, environment.AppliedOrderCount);
        Assert.Equal(1, environment.AppliedNotificationCount);
        Assert.Equal(1, environment.StartupWriteCount);
        Assert.False(draft.IsDirty);
        Assert.False(draft.HasNotificationSectionError);
        Assert.False(draft.HasStartupSectionError);
    }

    internal static void AssertRepairDeclined(
        CoordinatorEnvironment environment,
        SettingsDraft draft,
        SettingsApplyResult result)
    {
        Assert.Equal(SettingsApplyOutcome.Declined, result.Outcome);
        environment.AssertConfirmations(StartupConfirmationRequest.Repair);
        Assert.Equal(1, environment.SnapshotLoads);
        Assert.Equal(0, environment.DisplayWriteCount);
        Assert.Equal(0, environment.NotificationWriteCount);
        Assert.Equal(0, environment.StartupWriteCount);
        Assert.Equal(0, environment.StartupDeleteCount);
        Assert.Equal(0, environment.AppliedOrderCount);
        Assert.Equal(0, environment.AppliedNotificationCount);
        Assert.True(draft.IsAccountSectionPending);
        Assert.True(draft.IsNotificationSectionPending);
        Assert.Equal(StartupDraftIntent.Repair, draft.Startup.Intent);
        Assert.Equal("Changes were not applied.", result.Announcement);
    }

    internal static void AssertRepairApproved(
        CoordinatorEnvironment environment,
        SettingsDraft draft,
        SettingsApplyResult result)
    {
        Assert.Equal(SettingsApplyOutcome.Applied, result.Outcome);
        Assert.True(result.AccountApplied);
        Assert.True(result.NotificationApplied);
        Assert.True(result.StartupApplied);
        environment.AssertConfirmations(StartupConfirmationRequest.Repair);
        Assert.Equal(CoordinatorEnvironment.CurrentCommand, environment.StartupValue);
        Assert.Equal(1, environment.StartupWriteCount);
        Assert.Equal(StartupRegistrationStatus.Registered, draft.Startup.Status);
        Assert.Equal(StartupDraftIntent.None, draft.Startup.Intent);
        Assert.False(draft.IsDirty);
    }

    internal static void AssertResetDeclined(
        CoordinatorEnvironment environment,
        SettingsDraft draft,
        SettingsApplyResult result)
    {
        Assert.Equal(SettingsApplyOutcome.Declined, result.Outcome);
        environment.AssertConfirmations(StartupConfirmationRequest.RemoveStale);
        Assert.Equal(0, environment.DisplayDeleteCount);
        Assert.Equal(0, environment.NotificationDeleteCount);
        Assert.Equal(0, environment.StartupDeleteCount);
        Assert.Equal(CoordinatorEnvironment.StaleCommand, environment.StartupValue);
        Assert.True(draft.IsDirty);
    }

    internal static void AssertResetApplied(
        CoordinatorEnvironment environment,
        SettingsDraft draft,
        SettingsApplyResult result)
    {
        Assert.Equal(SettingsApplyOutcome.Applied, result.Outcome);
        Assert.True(result.AccountApplied);
        Assert.True(result.NotificationApplied);
        Assert.True(result.StartupApplied);
        environment.AssertConfirmations(
            StartupConfirmationRequest.RemoveStale,
            StartupConfirmationRequest.RemoveStale);
        Assert.Equal(1, environment.DisplayDeleteCount);
        Assert.Equal(1, environment.NotificationDeleteCount);
        Assert.Equal(DisplayPreferences.Default, environment.AppliedDisplay);
        Assert.Equal(NotificationPreferences.Default, environment.AppliedNotification);
        Assert.Equal(
            [CoordinatorEnvironment.First, CoordinatorEnvironment.Second],
            environment.SingleAppliedOrder);
        Assert.Equal(NotificationPreferences.Default, environment.SingleAppliedNotification);
        Assert.Null(environment.StartupValue);
        Assert.Equal(1, environment.StartupDeleteCount);
        Assert.Equal(StartupRegistrationStatus.Absent, draft.Startup.Status);
        Assert.Equal(StartupDraftIntent.None, draft.Startup.Intent);
        Assert.False(draft.IsDirty);
    }

    internal static void AssertStartupRejected(
        CoordinatorEnvironment environment,
        SettingsDraft draft,
        SettingsApplyResult result)
    {
        Assert.Equal(SettingsApplyOutcome.Failed, result.Outcome);
        Assert.False(result.StartupApplied);
        Assert.Equal(0, environment.StartupWriteCount);
        Assert.Equal(0, environment.StartupDeleteCount);
        Assert.Equal(StartupRegistrationStatus.Registered, draft.Startup.Status);
        Assert.True(draft.Startup.IsToggleOn);
        Assert.Equal(StartupDraftIntent.None, draft.Startup.Intent);
        Assert.False(draft.IsDirty);
        Assert.Equal(StartupRegistrationMessages.StateChanged, draft.StartupSectionError);
        environment.AssertConfirmations(StartupConfirmationRequest.Repair);
    }

    internal static void AssertStartupRejectedRetry(
        CoordinatorEnvironment environment,
        SettingsApplyResult result)
    {
        Assert.Equal(SettingsApplyOutcome.NoChanges, result.Outcome);
        Assert.Equal(0, environment.StartupWriteCount);
        environment.AssertConfirmations(StartupConfirmationRequest.Repair);
    }

    internal static void AssertStartupUnchangedFailure(
        CoordinatorEnvironment environment,
        SettingsDraft draft,
        SettingsApplyResult result,
        int expectedWriteCount)
    {
        Assert.Equal(SettingsApplyOutcome.Failed, result.Outcome);
        Assert.Equal(StartupDraftIntent.Repair, draft.Startup.Intent);
        Assert.True(draft.IsStartupSectionPending);
        Assert.Equal(StartupRegistrationMessages.MutationUnchanged, draft.StartupSectionError);
        Assert.Equal(expectedWriteCount, environment.StartupWriteCount);
        environment.AssertConfirmationCount(expectedWriteCount);
    }

    internal static void AssertStartupVerificationFailed(
        CoordinatorEnvironment environment,
        SettingsDraft draft,
        SettingsApplyResult result)
    {
        Assert.Equal(SettingsApplyOutcome.Failed, result.Outcome);
        Assert.False(result.StartupApplied);
        Assert.Equal(1, environment.StartupWriteCount);
        Assert.True(environment.StartupReadCount >= 3);
        Assert.Equal(StartupRegistrationStatus.Unavailable, draft.Startup.Status);
        Assert.Equal(StartupDraftIntent.None, draft.Startup.Intent);
        Assert.False(draft.IsDirty);
        Assert.Equal(StartupRegistrationMessages.VerificationUnavailable, draft.StartupSectionError);
        Assert.Equal(CoordinatorEnvironment.CurrentCommand, environment.StartupValue);
    }

    internal static void AssertStartupVerificationRetry(
        CoordinatorEnvironment environment,
        SettingsApplyResult result)
    {
        Assert.Equal(SettingsApplyOutcome.NoChanges, result.Outcome);
        Assert.Equal(1, environment.StartupWriteCount);
    }

    internal static void AssertPrevalidationFailure(
        CoordinatorEnvironment environment,
        SettingsDraft draft,
        SettingsApplyResult result)
    {
        Assert.Equal(SettingsApplyOutcome.Failed, result.Outcome);
        Assert.Equal(0, environment.SnapshotLoads);
        Assert.Equal(0, environment.DisplayWriteCount);
        Assert.Equal(0, environment.NotificationWriteCount);
        Assert.True(draft.HasNotificationSectionError);
        Assert.False(draft.HasAccountSectionError);
        Assert.True(draft.IsAccountSectionPending);
        Assert.True(draft.IsNotificationSectionPending);
        Assert.Contains("Notification preferences not saved.", result.Announcement, StringComparison.Ordinal);
    }

    internal static void AssertCanceled(
        CoordinatorEnvironment environment,
        SettingsApplyResult result)
    {
        Assert.Equal(SettingsApplyOutcome.Canceled, result.Outcome);
        Assert.False(result.AccountApplied);
        Assert.False(result.NotificationApplied);
        Assert.False(result.StartupApplied);
        Assert.Null(result.Announcement);
        Assert.Equal(0, environment.SnapshotLoads);
        Assert.Equal(0, environment.DisplayWriteCount);
        Assert.Equal(0, environment.NotificationWriteCount);
        Assert.Equal(0, environment.AppliedOrderCount);
        Assert.Equal(0, environment.AppliedNotificationCount);
    }

    internal static void AssertShutdownCanceled(
        CoordinatorEnvironment environment,
        SettingsDraft draft,
        SettingsApplyResult result)
    {
        Assert.Equal(SettingsApplyOutcome.Canceled, result.Outcome);
        Assert.False(result.StartupApplied);
        Assert.Null(result.Announcement);
        Assert.Equal(0, environment.StartupWriteCount);
        Assert.Null(environment.StartupValue);
        Assert.Equal(StartupDraftIntent.Enable, draft.Startup.Intent);
    }
}

internal sealed class DisplayTestContext : IDisposable
{
    private const string DisplayPath = "display-preferences.json";
    private readonly DisplayPreferencesStore _store;
    private readonly DisplayPreferencesOperationHost _operations;

    internal DisplayTestContext()
    {
        FileSystem = new TestPreferenceFileSystem();
        _store = new DisplayPreferencesStore(DisplayPath, FileSystem);
        _operations = new DisplayPreferencesOperationHost(_store);
        Session = new DisplayPreferencesSessionController(_operations);
    }

    internal TestPreferenceFileSystem FileSystem { get; }

    internal DisplayPreferencesSessionController Session { get; }

    internal int WriteCount => FileSystem.WriteCount;

    internal int DeleteCount => FileSystem.DeleteCount;

    internal async Task InitializeAsync(DisplayPreferences? savedDisplay)
    {
        if (savedDisplay is not null)
        {
            Assert.True((await _store.SaveAsync(savedDisplay, CancellationToken.None)).IsSuccess);
        }

        _ = await Session.LoadAsync(CancellationToken.None);
    }

    public void Dispose() => _operations.Dispose();
}

internal sealed class NotificationTestContext : IDisposable
{
    private const string NotificationPath = "notification-preferences.json";
    private readonly NotificationPreferencesStore _store;
    private readonly NotificationPreferencesOperationHost _operations;

    internal NotificationTestContext()
    {
        FileSystem = new TestPreferenceFileSystem();
        _store = new NotificationPreferencesStore(NotificationPath, FileSystem);
        _operations = new NotificationPreferencesOperationHost(_store);
        Session = new NotificationPreferencesSession(_operations);
    }

    internal TestPreferenceFileSystem FileSystem { get; }

    internal NotificationPreferencesSession Session { get; }

    internal int WriteCount => FileSystem.WriteCount;

    internal int DeleteCount => FileSystem.DeleteCount;

    internal async Task InitializeAsync(NotificationPreferences? savedNotifications)
    {
        if (savedNotifications is not null)
        {
            Assert.True((await _store.SaveAsync(savedNotifications, CancellationToken.None)).IsSuccess);
        }

        _ = await Session.LoadAsync(CancellationToken.None);
    }

    public void Dispose() => _operations.Dispose();
}

internal sealed class StartupTestContext : IDisposable
{
    private readonly StartupRegistrationOperationHost _operations;

    internal StartupTestContext(FakeStartupRegistrationStore? store)
    {
        Store = store ?? new FakeStartupRegistrationStore();
        _operations = new StartupRegistrationOperationHost(
            Store,
            StartupRegistrationCommand.Create(CoordinatorEnvironment.CurrentExecutable));
        Session = new StartupRegistrationSession(_operations);
        State = new StartupRegistrationSnapshot(StartupRegistrationStatus.Unavailable);
    }

    internal FakeStartupRegistrationStore Store { get; }

    internal StartupRegistrationSession Session { get; }

    internal StartupRegistrationSnapshot State { get; private set; }

    internal string? Value
    {
        get => Store.Value;
        set => Store.Value = value;
    }

    internal int WriteCount => Store.WriteCount;

    internal int DeleteCount => Store.DeleteCount;

    internal int ReadCount => Store.ReadCount;

    internal Task EnteredWrite => Store.EnteredWrite;

    internal Task WriteCancellationObserved => Store.WriteCancellationObserved;

    internal async Task InitializeAsync()
    {
        Assert.True(Session.TryBeginSettings());
        State = await Session.ReadAsync(CancellationToken.None);
    }

    internal Task<bool> StopOperationsAsync() => _operations.StopAsync(TimeSpan.Zero);

    internal void ReleaseWrite() => Store.ReleaseWrite();

    public void Dispose()
    {
        Session.EndSettings();
        _operations.Dispose();
    }
}

internal sealed class CoordinatorEnvironment : IDisposable
{
    internal const string CurrentExecutable = @"C:\Apps\BaboJUPulse\BaboJUPulse.exe";
    internal const string CurrentCommand = "\"C:\\Apps\\BaboJUPulse\\BaboJUPulse.exe\"";
    internal const string StaleCommand = "\"C:\\Old\\BaboJUPulse.exe\"";
    internal static readonly Guid First = Guid.Parse("00000000-0000-0000-0000-000000000001");
    internal static readonly Guid Second = Guid.Parse("00000000-0000-0000-0000-000000000002");

    private readonly DisplayTestContext _display = new();
    private readonly NotificationTestContext _notification = new();
    private readonly StartupTestContext _startup;
    private readonly bool _canRegisterCurrentExecutable;
    private readonly string? _executableFailureMessage;
    private SettingsApplyCoordinator? _coordinator;

    private CoordinatorEnvironment(
        AccountOrderSnapshot? snapshot,
        bool canRegisterCurrentExecutable,
        string? executableFailureMessage,
        FakeStartupRegistrationStore? startupStore)
    {
        _startup = new StartupTestContext(startupStore);
        _canRegisterCurrentExecutable = canRegisterCurrentExecutable;
        _executableFailureMessage = executableFailureMessage;
        Snapshot = snapshot ?? TwoAccountSnapshot();
        StartupState = _startup.State;
    }

    internal AccountOrderSnapshot Snapshot { get; set; }

    internal StartupRegistrationSnapshot StartupState { get; private set; }

    internal int SnapshotLoads { get; private set; }

    internal Exception? SnapshotFailure { get; private set; }

    internal List<IReadOnlyList<Guid>> AppliedOrders { get; } = [];

    internal List<NotificationPreferences> AppliedNotifications { get; } = [];

    internal List<StartupConfirmationRequest> ConfirmRequests { get; } = [];

    private Queue<bool> ConfirmResponses { get; } = new();

    internal int AppliedOrderCount => AppliedOrders.Count;

    internal IReadOnlyList<Guid> SingleAppliedOrder =>
        AppliedOrders.Count == 1
            ? AppliedOrders[0]
            : throw new InvalidOperationException("Expected exactly one applied order.");

    internal int AppliedNotificationCount => AppliedNotifications.Count;

    internal NotificationPreferences SingleAppliedNotification =>
        AppliedNotifications.Count == 1
            ? AppliedNotifications[0]
            : throw new InvalidOperationException("Expected exactly one applied notification preference.");

    internal DisplayPreferences AppliedDisplay => _display.Session.Applied;

    internal NotificationPreferences AppliedNotification => _notification.Session.Applied;

    internal int DisplayWriteCount => _display.WriteCount;

    internal int DisplayDeleteCount => _display.DeleteCount;

    internal int NotificationWriteCount => _notification.WriteCount;

    internal int NotificationDeleteCount => _notification.DeleteCount;

    internal int StartupWriteCount => _startup.WriteCount;

    internal int StartupDeleteCount => _startup.DeleteCount;

    internal int StartupReadCount => _startup.ReadCount;

    internal string? StartupValue => _startup.Value;

    internal static async Task<CoordinatorEnvironment> CreateAsync(
        DisplayPreferences? savedDisplay = null,
        NotificationPreferences? savedNotifications = null,
        FakeStartupRegistrationStore? startupStore = null,
        AccountOrderSnapshot? snapshot = null,
        bool canRegisterCurrentExecutable = true,
        string? executableFailureMessage = null)
    {
        var environment = new CoordinatorEnvironment(
            snapshot,
            canRegisterCurrentExecutable,
            executableFailureMessage,
            startupStore);
        await environment.InitializeAsync(savedDisplay, savedNotifications).ConfigureAwait(false);
        return environment;
    }

    internal SettingsDraft CreateDraft()
    {
        var draft = new SettingsDraft(
            AppliedDisplay,
            Snapshot,
            AppliedNotification,
            StartupState,
            _canRegisterCurrentExecutable,
            _executableFailureMessage);
        Assert.False(draft.IsDirty);
        return draft;
    }

    internal Task<SettingsApplyResult> ApplyAsync(
        SettingsDraft draft,
        CancellationToken cancellationToken = default)
    {
        var coordinator = _coordinator ??
            throw new InvalidOperationException("The coordinator is not initialized.");
        return coordinator.ApplyAsync(draft, cancellationToken);
    }

    internal void EnqueueConfirmations(params bool[] responses)
    {
        foreach (var response in responses)
        {
            ConfirmResponses.Enqueue(response);
        }
    }

    internal void AssertConfirmations(params StartupConfirmationRequest[] expected) =>
        Assert.Equal(expected, ConfirmRequests);

    internal void AssertConfirmationCount(int expected) =>
        Assert.Equal(expected, ConfirmRequests.Count);

    internal void FailSnapshotLoad() =>
        SnapshotFailure = new IOException("Injected snapshot failure.");

    internal void FailDisplayWrites() => _display.FileSystem.FailWrites = true;

    internal void FailNotificationWrites() => _notification.FileSystem.FailWrites = true;

    internal void AllowNotificationWrites() => _notification.FileSystem.FailWrites = false;

    internal void StopNotificationSession() => _notification.Session.Stop();

    internal void StopStartupSession() => _startup.Session.Stop();

    internal Task<bool> StopStartupOperationsAsync() => _startup.StopOperationsAsync();

    internal Task WaitForStartupWriteAsync() => _startup.EnteredWrite;

    internal Task WaitForStartupCancellationObservedAsync() =>
        _startup.WriteCancellationObserved;

    internal void ReleaseStartupWrite() => _startup.ReleaseWrite();

    internal void SetStartupValue(string? value) => _startup.Value = value;

    public void Dispose()
    {
        _startup.Dispose();
        _notification.Dispose();
        _display.Dispose();
    }

    private async Task InitializeAsync(
        DisplayPreferences? savedDisplay,
        NotificationPreferences? savedNotifications)
    {
        await _display.InitializeAsync(savedDisplay).ConfigureAwait(false);
        await _notification.InitializeAsync(savedNotifications).ConfigureAwait(false);
        await _startup.InitializeAsync().ConfigureAwait(false);
        StartupState = _startup.State;
        _coordinator = CreateCoordinator();
    }

    private SettingsApplyCoordinator CreateCoordinator() =>
        new(
            _display.Session,
            _notification.Session,
            _startup.Session,
            LoadSnapshotAsync,
            order => AppliedOrders.Add([.. order]),
            preferences => AppliedNotifications.Add(preferences),
            Confirm);

    private Task<AccountOrderSnapshot> LoadSnapshotAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        SnapshotLoads++;
        if (SnapshotFailure is { } failure)
        {
            return Task.FromException<AccountOrderSnapshot>(failure);
        }

        return Task.FromResult(Snapshot);
    }

    private bool Confirm(StartupConfirmationRequest request)
    {
        ConfirmRequests.Add(request);
        return ConfirmResponses.Count > 0 && ConfirmResponses.Dequeue();
    }

    private static AccountOrderSnapshot TwoAccountSnapshot() =>
        new(
            [
                new AccountOrderEntry(First, "Codex", "first", Enabled: true),
                new AccountOrderEntry(Second, "Codex", "second", Enabled: true),
            ],
            IsAuthoritative: true);
}

internal sealed class TestPreferenceFileSystem : IPreferenceFileSystem
{
    internal Dictionary<string, string> Files { get; } = new(StringComparer.Ordinal);

    internal bool FailReads { get; set; }

    internal bool FailWrites { get; set; }

    internal bool FailDeletes { get; set; }

    internal int WriteCount { get; private set; }

    internal int DeleteCount { get; private set; }

    public Task<PreferenceFileReadResult> ReadAllTextAsync(
        string path,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        if (FailReads)
        {
            return Task.FromResult(PreferenceFileReadResult.Failed);
        }

        if (!Files.TryGetValue(path, out var text))
        {
            return Task.FromResult(PreferenceFileReadResult.Missing);
        }

        if (Encoding.UTF8.GetByteCount(text) > maximumBytes)
        {
            return Task.FromResult(new PreferenceFileReadResult(
                PreferenceFileReadStatus.TooLarge,
                string.Empty));
        }

        return Task.FromResult(new PreferenceFileReadResult(
            PreferenceFileReadStatus.Success,
            text));
    }

    public Task WriteAllTextAsync(
        string path,
        string text,
        CancellationToken cancellationToken)
    {
        if (FailWrites)
        {
            throw new IOException("Injected preference write failure.");
        }

        Files[path] = text;
        WriteCount++;
        return Task.CompletedTask;
    }

    public void MoveReplace(string sourcePath, string destinationPath)
    {
        if (FailWrites)
        {
            throw new IOException("Injected preference replace failure.");
        }

        Files[destinationPath] = Files[sourcePath];
        Files.Remove(sourcePath);
    }

    public void Delete(string path)
    {
        if (FailDeletes)
        {
            throw new IOException("Injected preference delete failure.");
        }

        if (Files.Remove(path))
        {
            DeleteCount++;
        }
    }

    public void CreateDirectory(string path)
    {
    }
}
