using BaboJUPulse.Core.Presentation.Settings;
using BaboJUPulse.Core.SharedDomain.Notifications;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;
using BaboJUPulse.Core.SharedDomain.Startup;

namespace BaboJUPulse.Core.Tests;

public sealed class SettingsApplyStartupPlanTests
{
    [Fact]
    public async Task StartupFailureAfterAllDirtyWritesRetainsEarlierBaselinesAndRetriesOnlyStartup()
    {
        using var environment = await CoordinatorStaging.CreateStaleWriteFailureAsync();
        var draft = CoordinatorStaging.StageAllRepair(environment);
        environment.EnqueueConfirmations(true);
        var first = await environment.ApplyAsync(draft);

        Assert.Equal(SettingsApplyOutcome.Partial, first.Outcome);
        Assert.True(first.AccountApplied);
        Assert.True(first.NotificationApplied);
        Assert.False(first.StartupApplied);
        Assert.Equal(1, environment.SnapshotLoads);
        Assert.Equal(1, environment.AppliedOrderCount);
        Assert.Equal(1, environment.AppliedNotificationCount);
        Assert.Equal(
            [CoordinatorEnvironment.Second, CoordinatorEnvironment.First],
            environment.SingleAppliedOrder);
        Assert.True(environment.SingleAppliedNotification.IsEnabled);
        Assert.Equal(["write", "replace"], environment.DisplayOperations);
        Assert.Equal(1, environment.DisplayReplaceCount);
        Assert.Equal(["write", "replace"], environment.NotificationOperations);
        Assert.Equal(1, environment.NotificationReplaceCount);
        Assert.Equal(1, environment.StartupWriteCount);
        Assert.Equal(0, environment.StartupDeleteCount);
        Assert.Equal(CoordinatorEnvironment.StaleCommand, environment.StartupValue);
        environment.AssertConfirmations(StartupConfirmationRequest.Repair);
        Assert.False(draft.IsAccountSectionPending);
        Assert.False(draft.IsNotificationSectionPending);
        Assert.True(draft.IsStartupSectionPending);
        Assert.Equal(StartupDraftIntent.Repair, draft.Startup.Intent);
        Assert.Equal(StartupRegistrationMessages.MutationUnchanged, draft.StartupSectionError);

        environment.AllowStartupWrites();
        environment.EnqueueConfirmations(true);
        var retry = await environment.ApplyAsync(draft);

        Assert.Equal(SettingsApplyOutcome.Applied, retry.Outcome);
        Assert.False(retry.AccountApplied);
        Assert.False(retry.NotificationApplied);
        Assert.True(retry.StartupApplied);
        Assert.Equal(1, environment.SnapshotLoads);
        Assert.Equal(1, environment.AppliedOrderCount);
        Assert.Equal(1, environment.AppliedNotificationCount);
        Assert.Equal(["write", "replace"], environment.DisplayOperations);
        Assert.Equal(["write", "replace"], environment.NotificationOperations);
        Assert.Equal(1, environment.DisplayWriteAttempts);
        Assert.Equal(1, environment.NotificationWriteAttempts);
        Assert.Equal(2, environment.StartupWriteCount);
        Assert.Equal(CoordinatorEnvironment.CurrentCommand, environment.StartupValue);
        environment.AssertConfirmations(
            StartupConfirmationRequest.Repair,
            StartupConfirmationRequest.Repair);
        Assert.False(draft.IsDirty);
        Assert.False(draft.HasStartupSectionError);
    }

    [Fact]
    public async Task StartupIntentChangeWhileSnapshotPendingAbortsBeforeConfirmationOrWrites()
    {
        using var environment = await CoordinatorStaging.CreateStaleAsync();
        var draft = CoordinatorStaging.StageAllRepair(environment);
        environment.BlockSnapshotLoads();
        var apply = environment.ApplyAsync(draft);
        try
        {
            await environment.SnapshotLoadEntered.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.True(draft.Startup.SetEnabled(false));
            Assert.Equal(StartupDraftIntent.RemoveStale, draft.Startup.Intent);
        }
        finally
        {
            environment.ReleaseSnapshotLoad();
        }

        var result = await apply.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(SettingsApplyOutcome.Failed, result.Outcome);
        Assert.False(result.AccountApplied);
        Assert.False(result.NotificationApplied);
        Assert.False(result.StartupApplied);
        Assert.Equal(1, environment.SnapshotLoads);
        Assert.Empty(environment.ConfirmRequests);
        Assert.Equal(0, environment.DisplayWriteAttempts);
        Assert.Equal(0, environment.NotificationWriteAttempts);
        Assert.Equal(0, environment.StartupWriteCount);
        Assert.Equal(0, environment.StartupDeleteCount);
        Assert.Equal(0, environment.AppliedOrderCount);
        Assert.Equal(0, environment.AppliedNotificationCount);
        Assert.True(draft.IsAccountSectionPending);
        Assert.True(draft.IsNotificationSectionPending);
        Assert.Equal(StartupDraftIntent.RemoveStale, draft.Startup.Intent);
        Assert.Contains(
            "changed while applying",
            draft.StartupSectionError ?? string.Empty,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task StartupIntentChangeDuringConfirmationAbortsBeforeAnyWrite()
    {
        using var environment = await CoordinatorStaging.CreateStaleAsync();
        var draft = CoordinatorStaging.StageAllRepair(environment);
        environment.EnqueueConfirmations(true);
        environment.ConfirmationObserved = _ => Assert.True(draft.Startup.SetEnabled(false));
        var result = await environment.ApplyAsync(draft);

        Assert.Equal(SettingsApplyOutcome.Failed, result.Outcome);
        Assert.False(result.AccountApplied);
        Assert.False(result.NotificationApplied);
        Assert.False(result.StartupApplied);
        environment.AssertConfirmations(StartupConfirmationRequest.Repair);
        Assert.Equal(0, environment.DisplayWriteAttempts);
        Assert.Equal(0, environment.NotificationWriteAttempts);
        Assert.Equal(0, environment.StartupWriteCount);
        Assert.Equal(0, environment.StartupDeleteCount);
        Assert.Equal(0, environment.AppliedOrderCount);
        Assert.Equal(0, environment.AppliedNotificationCount);
        Assert.Equal(StartupDraftIntent.RemoveStale, draft.Startup.Intent);
        Assert.Contains(
            "changed while applying",
            draft.StartupSectionError ?? string.Empty,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ConcurrentApplyIsRejectedWhileFirstApplyIsAwaitingSnapshot()
    {
        using var environment = await CoordinatorEnvironment.CreateAsync();
        var draft = CoordinatorStaging.StageAll(environment);
        environment.BlockSnapshotLoads();
        var first = environment.ApplyAsync(draft);
        try
        {
            await environment.SnapshotLoadEntered.WaitAsync(TimeSpan.FromSeconds(5));
            var second = await environment.ApplyAsync(draft).WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(SettingsApplyOutcome.Canceled, second.Outcome);
            Assert.False(second.AccountApplied);
            Assert.False(second.NotificationApplied);
            Assert.False(second.StartupApplied);
            Assert.Null(second.Announcement);
        }
        finally
        {
            environment.ReleaseSnapshotLoad();
        }

        var result = await first.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(SettingsApplyOutcome.Applied, result.Outcome);
        Assert.Equal(1, environment.SnapshotLoads);
        Assert.Equal(["write", "replace"], environment.DisplayOperations);
        Assert.Equal(["write", "replace"], environment.NotificationOperations);
        Assert.Equal(1, environment.StartupWriteCount);
        Assert.Equal(1, environment.AppliedOrderCount);
        Assert.Equal(1, environment.AppliedNotificationCount);
        Assert.False(draft.IsDirty);
    }
}

public sealed class SettingsApplyShutdownTests
{
    [Fact]
    public async Task CanceledDisplayDurableCompletionSuppressesCallbacksBaselineAdoptionAndLaterWrites()
    {
        using var environment = await CoordinatorEnvironment.CreateAsync();
        var draft = CoordinatorStaging.StageAll(environment);
        environment.BlockDisplayReplace();
        using var cancellation = new CancellationTokenSource();
        var apply = Task.Run(() => environment.ApplyAsync(draft, cancellation.Token));
        try
        {
            await environment.EnteredDisplayReplace.WaitAsync(TimeSpan.FromSeconds(5));
            await cancellation.CancelAsync();
        }
        finally
        {
            environment.ReleaseDisplayReplace();
        }

        var result = await apply.WaitAsync(TimeSpan.FromSeconds(5));

        SettingsApplyShutdownAssertions.AssertCanceledDisplayLate(environment, draft, result);
    }

    [Fact]
    public async Task StoppedNotificationDurableCompletionSuppressesPublicationAndStartup()
    {
        using var environment = await CoordinatorEnvironment.CreateAsync();
        var draft = CoordinatorStaging.StageAll(environment);
        environment.BlockNotificationReplace();
        var apply = Task.Run(() => environment.ApplyAsync(draft));
        try
        {
            await environment.EnteredNotificationReplace.WaitAsync(TimeSpan.FromSeconds(5));
            environment.StopNotificationSession();
        }
        finally
        {
            environment.ReleaseNotificationReplace();
        }

        var result = await apply.WaitAsync(TimeSpan.FromSeconds(5));

        SettingsApplyShutdownAssertions.AssertStoppedNotificationLate(environment, draft, result);
    }

    [Fact]
    public async Task OrdinaryTokenCancellationBeforeCommitLeavesAppliedDisplayAndDraftUnchanged()
    {
        using var environment = await CoordinatorEnvironment.CreateAsync();
        var draft = CoordinatorStaging.StageAll(environment);
        environment.BlockSnapshotLoads();
        using var cancellation = new CancellationTokenSource();
        var apply = environment.ApplyAsync(draft, cancellation.Token);
        try
        {
            await environment.SnapshotLoadEntered.WaitAsync(TimeSpan.FromSeconds(5));
            await cancellation.CancelAsync();
        }
        finally
        {
            environment.ReleaseSnapshotLoad();
        }

        var result = await apply.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(SettingsApplyOutcome.Canceled, result.Outcome);
        Assert.False(result.AccountApplied);
        Assert.False(result.NotificationApplied);
        Assert.False(result.StartupApplied);
        Assert.Null(result.Announcement);
        Assert.Equal(DisplayPreferences.Default, environment.AppliedDisplay);
        Assert.Equal(NotificationPreferences.Default, environment.AppliedNotification);
        Assert.Equal(0, environment.DisplayWriteAttempts);
        Assert.Equal(0, environment.NotificationWriteAttempts);
        Assert.Equal(0, environment.StartupWriteCount);
        Assert.Equal(0, environment.StartupDeleteCount);
        Assert.Equal(0, environment.AppliedOrderCount);
        Assert.Equal(0, environment.AppliedNotificationCount);
        Assert.Empty(environment.ConfirmRequests);
        Assert.True(draft.IsAccountSectionPending);
        Assert.True(draft.IsNotificationSectionPending);
        Assert.True(draft.IsStartupSectionPending);
    }

    [Fact]
    public async Task StoppedDisplayDurableCompletionLeavesAppliedDisplayUnchanged()
    {
        using var environment = await CoordinatorEnvironment.CreateAsync();
        var draft = CoordinatorStaging.StageAll(environment);
        environment.BlockDisplayReplace();
        var apply = Task.Run(() => environment.ApplyAsync(draft));
        try
        {
            await environment.EnteredDisplayReplace.WaitAsync(TimeSpan.FromSeconds(5));
            environment.StopDisplaySession();
        }
        finally
        {
            environment.ReleaseDisplayReplace();
        }

        var result = await apply.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(SettingsApplyOutcome.Canceled, result.Outcome);
        Assert.False(result.AccountApplied);
        Assert.False(result.NotificationApplied);
        Assert.False(result.StartupApplied);
        Assert.Null(result.Announcement);
        Assert.Equal(["write", "replace"], environment.DisplayOperations);
        Assert.Equal(1, environment.DisplayReplaceCount);
        Assert.Equal(DisplayPreferences.Default, environment.AppliedDisplay);
        Assert.Equal(NotificationPreferences.Default, environment.AppliedNotification);
        Assert.Equal(0, environment.AppliedOrderCount);
        Assert.Equal(0, environment.AppliedNotificationCount);
        Assert.Equal(0, environment.NotificationWriteAttempts);
        Assert.Equal(0, environment.NotificationWriteCount);
        Assert.Equal(0, environment.StartupWriteCount);
        Assert.Equal(0, environment.StartupDeleteCount);
        Assert.True(draft.IsAccountSectionPending);
        Assert.True(draft.IsNotificationSectionPending);
        Assert.True(draft.IsStartupSectionPending);
    }

    [Fact]
    public async Task SynchronousObserverStopAfterAccountAdoptionSuppressesPublicationAndLaterWrites()
    {
        using var environment = await CoordinatorEnvironment.CreateAsync();
        var draft = CoordinatorStaging.StageAll(environment);
        draft.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(SettingsDraft.IsAccountSectionPending) &&
                !draft.IsAccountSectionPending)
            {
                environment.StopNotificationSession();
            }
        };

        var order = new StagedAccountOrder(environment, draft);

        var result = await environment.ApplyAsync(draft);

        SettingsApplyShutdownAssertions.AssertObserverStop(environment, draft, result);
        Assert.Null(order.Complete(result));
        Assert.True(order.IsPreviewed);
    }

    [Fact]
    public async Task SynchronousObserverCancellationAfterNotificationAdoptionSuppressesPublicationAndStartup()
    {
        using var environment = await CoordinatorEnvironment.CreateAsync();
        var draft = CoordinatorStaging.StageAll(environment);
        using var cancellation = new CancellationTokenSource();
        var cancelled = false;
        draft.PropertyChanged += (_, args) =>
        {
            if (!cancelled &&
                args.PropertyName == nameof(SettingsDraft.IsNotificationSectionPending) &&
                !draft.IsNotificationSectionPending)
            {
                cancelled = true;
                cancellation.Cancel();
            }
        };

        var result = await environment.ApplyAsync(draft, cancellation.Token);

        SettingsApplyShutdownAssertions.AssertObserverCancellation(environment, draft, result);
    }
}

internal static class SettingsApplyShutdownAssertions
{
    internal static void AssertCanceledDisplayLate(
        CoordinatorEnvironment environment,
        SettingsDraft draft,
        SettingsApplyResult result)
    {
        Assert.Equal(SettingsApplyOutcome.Canceled, result.Outcome);
        Assert.False(result.AccountApplied);
        Assert.False(result.NotificationApplied);
        Assert.False(result.StartupApplied);
        Assert.Null(result.Announcement);
        Assert.Equal(["write", "replace"], environment.DisplayOperations);
        Assert.Equal(1, environment.DisplayReplaceCount);
        Assert.Equal(
            [CoordinatorEnvironment.Second, CoordinatorEnvironment.First],
            environment.AppliedDisplay.AccountOrder);
        Assert.Equal(0, environment.AppliedOrderCount);
        Assert.True(draft.IsAccountSectionPending);
        Assert.True(draft.IsNotificationSectionPending);
        Assert.True(draft.IsStartupSectionPending);
        Assert.Equal(StartupDraftIntent.Enable, draft.Startup.Intent);
        Assert.Equal(0, environment.NotificationWriteAttempts);
        Assert.Equal(0, environment.NotificationWriteCount);
        Assert.Equal(0, environment.NotificationReplaceCount);
        Assert.Equal(0, environment.NotificationDeleteCount);
        Assert.Equal(0, environment.StartupWriteCount);
        Assert.Equal(0, environment.StartupDeleteCount);
        Assert.Empty(environment.ConfirmRequests);
    }

    internal static void AssertStoppedNotificationLate(
        CoordinatorEnvironment environment,
        SettingsDraft draft,
        SettingsApplyResult result)
    {
        Assert.Equal(SettingsApplyOutcome.Canceled, result.Outcome);
        Assert.True(result.AccountApplied);
        Assert.False(result.NotificationApplied);
        Assert.False(result.StartupApplied);
        Assert.Null(result.Announcement);
        Assert.Equal(1, environment.AppliedOrderCount);
        Assert.Equal(0, environment.AppliedNotificationCount);
        Assert.Equal(["write", "replace"], environment.DisplayOperations);
        Assert.Equal(["write", "replace"], environment.NotificationOperations);
        Assert.Equal(1, environment.NotificationReplaceCount);
        Assert.False(draft.IsAccountSectionPending);
        Assert.True(draft.IsNotificationSectionPending);
        Assert.True(draft.IsStartupSectionPending);
        Assert.Equal(0, environment.StartupWriteCount);
        Assert.Equal(0, environment.StartupDeleteCount);
        Assert.Equal(NotificationPreferences.Default, environment.AppliedNotification);
    }

    internal static void AssertObserverStop(
        CoordinatorEnvironment environment,
        SettingsDraft draft,
        SettingsApplyResult result)
    {
        Assert.Equal(SettingsApplyOutcome.Canceled, result.Outcome);
        Assert.True(result.AccountApplied);
        Assert.False(result.NotificationApplied);
        Assert.False(result.StartupApplied);
        Assert.Null(result.Announcement);
        Assert.Equal(1, environment.DisplayWriteCount);
        Assert.Equal(0, environment.AppliedOrderCount);
        Assert.Equal(0, environment.NotificationWriteAttempts);
        Assert.Equal(0, environment.StartupWriteCount);
        Assert.False(draft.IsAccountSectionPending);
        Assert.True(draft.IsNotificationSectionPending);
        Assert.True(draft.IsStartupSectionPending);
        Assert.Equal(NotificationPreferences.Default, environment.AppliedNotification);
    }

    internal static void AssertObserverCancellation(
        CoordinatorEnvironment environment,
        SettingsDraft draft,
        SettingsApplyResult result)
    {
        Assert.Equal(SettingsApplyOutcome.Canceled, result.Outcome);
        Assert.True(result.AccountApplied);
        Assert.True(result.NotificationApplied);
        Assert.False(result.StartupApplied);
        Assert.Null(result.Announcement);
        Assert.Equal(1, environment.AppliedOrderCount);
        Assert.Equal(0, environment.AppliedNotificationCount);
        Assert.Equal(1, environment.DisplayWriteCount);
        Assert.Equal(1, environment.NotificationWriteCount);
        Assert.Equal(0, environment.StartupWriteCount);
        Assert.False(draft.IsAccountSectionPending);
        Assert.False(draft.IsNotificationSectionPending);
        Assert.True(draft.IsStartupSectionPending);
    }
}

public sealed class SettingsApplyRecoveryTests
{
    [Fact]
    public async Task NoOpApplyOnRecoveringFilesReportsNoChangesAndPreservesOriginalContent()
    {
        using var environment = await CoordinatorEnvironment.CreateAsync(
            rawDisplayJson: InvalidDisplayJson,
            rawNotificationJson: InvalidNotificationJson);
        var beforeDisplay = environment.PersistedDisplayText;
        var beforeNotification = environment.PersistedNotificationText;
        var draft = environment.CreateDraft();

        Assert.False(draft.IsDirty);
        Assert.True(draft.DisplayRecoveryPending);
        Assert.True(draft.NotificationRecoveryPending);
        var result = await environment.ApplyAsync(draft);

        Assert.Equal(SettingsApplyOutcome.NoChanges, result.Outcome);
        Assert.Equal(0, environment.DisplayWriteAttempts);
        Assert.Equal(0, environment.NotificationWriteAttempts);
        Assert.Equal(0, environment.DisplayDeleteCount);
        Assert.Equal(0, environment.NotificationDeleteCount);
        Assert.Equal(0, environment.AppliedOrderCount);
        Assert.Equal(0, environment.AppliedNotificationCount);
        Assert.Equal(beforeDisplay, environment.PersistedDisplayText);
        Assert.Equal(beforeNotification, environment.PersistedNotificationText);
        Assert.True(draft.DisplayRecoveryPending);
        Assert.True(draft.NotificationRecoveryPending);
    }

    [Theory]
    [InlineData(InvalidDisplayJson, InvalidNotificationJson)]
    [InlineData(UnsupportedDisplayJson, UnsupportedNotificationJson)]
    public async Task StartupOnlyApplyLeavesRecoveringFilesUntouchedAndKeepsWarnings(
        string rawDisplayJson,
        string rawNotificationJson)
    {
        using var environment = await CoordinatorEnvironment.CreateAsync(
            rawDisplayJson: rawDisplayJson,
            rawNotificationJson: rawNotificationJson);
        var beforeDisplay = environment.PersistedDisplayText;
        var beforeNotification = environment.PersistedNotificationText;
        var draft = environment.CreateDraft();
        Assert.True(draft.Startup.SetEnabled(true));

        var result = await environment.ApplyAsync(draft);

        Assert.Equal(SettingsApplyOutcome.Applied, result.Outcome);
        Assert.False(result.AccountApplied);
        Assert.False(result.NotificationApplied);
        Assert.True(result.StartupApplied);
        Assert.Equal(0, environment.DisplayWriteAttempts);
        Assert.Equal(0, environment.DisplayDeleteCount);
        Assert.Equal(0, environment.NotificationWriteAttempts);
        Assert.Equal(0, environment.NotificationDeleteCount);
        Assert.Equal(1, environment.StartupWriteCount);
        Assert.Equal(0, environment.AppliedOrderCount);
        Assert.Equal(0, environment.AppliedNotificationCount);
        Assert.Equal(beforeDisplay, environment.PersistedDisplayText);
        Assert.Equal(beforeNotification, environment.PersistedNotificationText);
        Assert.True(draft.DisplayRecoveryPending);
        Assert.True(draft.NotificationRecoveryPending);
        Assert.False(draft.IsDirty);
    }

    [Theory]
    [InlineData(InvalidDisplayJson, InvalidNotificationJson)]
    [InlineData(UnsupportedDisplayJson, UnsupportedNotificationJson)]
    public async Task ExplicitResetRemovesRecoveringFilesAndClearsWarnings(
        string rawDisplayJson,
        string rawNotificationJson)
    {
        using var environment = await CoordinatorEnvironment.CreateAsync(
            rawDisplayJson: rawDisplayJson,
            rawNotificationJson: rawNotificationJson);
        var draft = environment.CreateDraft();
        draft.ResetToDefaults();
        Assert.True(draft.IsDirty);
        Assert.True(draft.AccountResetRequested);
        Assert.True(draft.Notifications.ResetRequested);

        var result = await environment.ApplyAsync(draft);

        Assert.Equal(SettingsApplyOutcome.Applied, result.Outcome);
        Assert.True(result.AccountApplied);
        Assert.True(result.NotificationApplied);
        Assert.False(result.StartupApplied);
        Assert.Equal(["delete"], environment.DisplayOperations);
        Assert.Equal(["delete"], environment.NotificationOperations);
        Assert.Equal(1, environment.DisplayDeleteCount);
        Assert.Equal(1, environment.NotificationDeleteCount);
        Assert.Null(environment.PersistedDisplayText);
        Assert.Null(environment.PersistedNotificationText);
        Assert.Equal(DisplayPreferences.Default, environment.AppliedDisplay);
        Assert.Equal(NotificationPreferences.Default, environment.AppliedNotification);
        Assert.Equal(1, environment.AppliedOrderCount);
        Assert.Equal(1, environment.AppliedNotificationCount);
        Assert.False(draft.DisplayRecoveryPending);
        Assert.False(draft.NotificationRecoveryPending);
        Assert.False(draft.IsDirty);
    }

    [Fact]
    public async Task ResetThenCancelLeavesRecoveringFilesUnchangedAndApplyIsNoOp()
    {
        using var environment = await CoordinatorEnvironment.CreateAsync(
            rawDisplayJson: InvalidDisplayJson,
            rawNotificationJson: InvalidNotificationJson);
        var beforeDisplay = environment.PersistedDisplayText;
        var beforeNotification = environment.PersistedNotificationText;
        var draft = environment.CreateDraft();

        draft.ResetToDefaults();
        Assert.True(draft.IsDirty);
        draft.RevertToApplied();
        Assert.False(draft.IsDirty);
        Assert.True(draft.DisplayRecoveryPending);
        Assert.True(draft.NotificationRecoveryPending);
        var result = await environment.ApplyAsync(draft);

        Assert.Equal(SettingsApplyOutcome.NoChanges, result.Outcome);
        Assert.Equal(0, environment.DisplayWriteAttempts);
        Assert.Equal(0, environment.NotificationWriteAttempts);
        Assert.Equal(0, environment.DisplayDeleteCount);
        Assert.Equal(0, environment.NotificationDeleteCount);
        Assert.Equal(beforeDisplay, environment.PersistedDisplayText);
        Assert.Equal(beforeNotification, environment.PersistedNotificationText);
        Assert.True(draft.DisplayRecoveryPending);
        Assert.True(draft.NotificationRecoveryPending);
    }

    [Fact]
    public async Task NotificationEditReplacesOnlyNotificationRecoveryFile()
    {
        using var environment = await CoordinatorEnvironment.CreateAsync(
            rawDisplayJson: InvalidDisplayJson,
            rawNotificationJson: InvalidNotificationJson);
        var beforeDisplay = environment.PersistedDisplayText;
        var draft = environment.CreateDraft();
        Assert.True(draft.Notifications.SetNotificationsEnabled(true));

        var result = await environment.ApplyAsync(draft);

        Assert.Equal(SettingsApplyOutcome.Applied, result.Outcome);
        Assert.False(result.AccountApplied);
        Assert.True(result.NotificationApplied);
        Assert.False(result.StartupApplied);
        Assert.Equal(0, environment.DisplayWriteAttempts);
        Assert.Equal(0, environment.DisplayDeleteCount);
        Assert.Equal(beforeDisplay, environment.PersistedDisplayText);
        Assert.Equal(["write", "replace"], environment.NotificationOperations);
        Assert.Equal(1, environment.NotificationReplaceCount);
        Assert.NotEqual(
            InvalidNotificationJson,
            environment.PersistedNotificationText);
        Assert.True(draft.DisplayRecoveryPending);
        Assert.False(draft.NotificationRecoveryPending);
        Assert.True(environment.AppliedNotification.IsEnabled);
        Assert.Equal(0, environment.AppliedOrderCount);
        Assert.Equal(1, environment.AppliedNotificationCount);
    }

    private const string InvalidDisplayJson =
        """{"version":1,"metrics":[],"accountOrder":[]}""";

    private const string UnsupportedDisplayJson =
        """{"version":2,"metrics":[{"id":"cpuUtilization","visible":true},{"id":"ramUsage","visible":true},{"id":"gpuUtilization","visible":true},{"id":"gpuDedicatedMemory","visible":true}],"accountOrder":[]}""";

    private const string InvalidNotificationJson =
        """{"version":"1","enabled":false,"resourceAlertsEnabled":false,"quotaAlertsEnabled":false,"resourceHighPercent":90,"resourceClearPercent":85,"quotaLowRemainingPercent":10,"quotaClearRemainingPercent":15}""";

    private const string UnsupportedNotificationJson =
        """{"version":2,"enabled":false,"resourceAlertsEnabled":false,"quotaAlertsEnabled":false,"resourceHighPercent":90,"resourceClearPercent":85,"quotaLowRemainingPercent":10,"quotaClearRemainingPercent":15}""";
}
