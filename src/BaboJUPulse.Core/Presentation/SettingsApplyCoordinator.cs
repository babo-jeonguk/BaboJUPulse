using BaboJUPulse.Core.Notifications;
using BaboJUPulse.Core.Preferences;
using BaboJUPulse.Core.Startup;

namespace BaboJUPulse.Core.Presentation;

public enum SettingsApplyOutcome
{
    NoChanges,
    Applied,
    Partial,
    Failed,
    Declined,
    Canceled,
}

public sealed record SettingsApplyResult(
    SettingsApplyOutcome Outcome,
    bool AccountApplied,
    bool NotificationApplied,
    bool StartupApplied,
    string? Announcement);

/// <summary>
/// Applies one unified Settings draft in a fixed sequence: account order, notifications,
/// then startup registration. Confirmations and validation happen before any write.
/// Successful section baselines are adopted immediately, the sequence stops at the first
/// failure or cancellation, and no publication occurs after teardown or cancellation.
/// </summary>
public sealed class SettingsApplyCoordinator
{
    private const string AccountLoadError =
        "Configured accounts could not be read for the account order. Try again.";
    private const string AccountSaveError =
        "Account order could not be saved. The previous order and current display are unchanged. Try again.";
    private const string NotificationSaveError =
        "Notification preferences could not be saved. The previous preferences and current notification behavior are unchanged. Try again.";
    private const string NotificationValidationError =
        "The notification thresholds are not valid.";

    private readonly DisplayPreferencesSessionController _displaySession;
    private readonly NotificationPreferencesSession _notificationSession;
    private readonly SettingsStartupApply _startupApply;
    private readonly Func<CancellationToken, Task<AccountOrderSnapshot>> _loadAccountSnapshot;
    private readonly Action<IReadOnlyList<Guid>> _accountOrderApplied;
    private readonly Action<NotificationPreferences> _notificationPreferencesApplied;
    private int _applyActive;

    public SettingsApplyCoordinator(
        DisplayPreferencesSessionController displaySession,
        NotificationPreferencesSession notificationSession,
        StartupRegistrationSession startupSession,
        Func<CancellationToken, Task<AccountOrderSnapshot>> loadAccountSnapshot,
        Action<IReadOnlyList<Guid>> accountOrderApplied,
        Action<NotificationPreferences> notificationPreferencesApplied,
        Func<StartupConfirmationRequest, bool> confirmStartupChange)
    {
        ArgumentNullException.ThrowIfNull(displaySession);
        ArgumentNullException.ThrowIfNull(notificationSession);
        ArgumentNullException.ThrowIfNull(startupSession);
        ArgumentNullException.ThrowIfNull(loadAccountSnapshot);
        ArgumentNullException.ThrowIfNull(accountOrderApplied);
        ArgumentNullException.ThrowIfNull(notificationPreferencesApplied);
        ArgumentNullException.ThrowIfNull(confirmStartupChange);

        _displaySession = displaySession;
        _notificationSession = notificationSession;
        _startupApply = new SettingsStartupApply(
            startupSession,
            confirmStartupChange,
            IsStopped);
        _loadAccountSnapshot = loadAccountSnapshot;
        _accountOrderApplied = accountOrderApplied;
        _notificationPreferencesApplied = notificationPreferencesApplied;
    }

    public Task<SettingsApplyResult> ApplyAsync(
        SettingsDraft draft,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (Interlocked.CompareExchange(ref _applyActive, 1, 0) != 0)
        {
            return Task.FromResult(CanceledResult(
                accountApplied: false,
                notificationApplied: false,
                startupApplied: false));
        }

        return ApplyExclusiveAsync(draft, cancellationToken);
    }

    private async Task<SettingsApplyResult> ApplyExclusiveAsync(
        SettingsDraft draft,
        CancellationToken cancellationToken)
    {
        try
        {
            return await ApplyCoreAsync(draft, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            Volatile.Write(ref _applyActive, 0);
        }
    }

    private async Task<SettingsApplyResult> ApplyCoreAsync(
        SettingsDraft draft,
        CancellationToken cancellationToken)
    {
        if (IsStopped(cancellationToken))
        {
            return CanceledResult(accountApplied: false, notificationApplied: false, startupApplied: false);
        }

        draft.ClearSectionErrors();
        if (IsStopped(cancellationToken))
        {
            return CanceledResult(accountApplied: false, notificationApplied: false, startupApplied: false);
        }

        var accountPending = draft.IsAccountSectionPending;
        var notificationPending = draft.IsNotificationSectionPending;
        var startupPending = draft.IsStartupSectionPending;
        if (!accountPending && !notificationPending && !startupPending)
        {
            return new SettingsApplyResult(
                SettingsApplyOutcome.NoChanges,
                AccountApplied: false,
                NotificationApplied: false,
                StartupApplied: false,
                Announcement: "No changes to apply.");
        }

        if (!TryPrepareSections(
                draft,
                notificationPending,
                startupPending,
                out var notificationPreferences,
                out var notificationResetRequested,
                out var startupPlan))
        {
            return FailureResult(
                accountPending,
                notificationPending,
                startupPending,
                accountApplied: false,
                notificationApplied: false,
                startupApplied: false);
        }

        var (snapshotFailure, freshSnapshot) = await LoadSnapshotForApplyAsync(
            draft,
            accountPending,
            notificationPending,
            startupPending,
            cancellationToken).ConfigureAwait(true);
        if (snapshotFailure is not null)
        {
            return snapshotFailure;
        }

        var preflight = ConfirmStartupIfReady(
            draft,
            startupPlan,
            accountPending,
            notificationPending,
            startupPending,
            cancellationToken);
        if (preflight is not null)
        {
            return preflight;
        }

        var accountApplied = false;
        var notificationApplied = false;
        if (accountPending)
        {
            var earlyResult = await ApplyAccountAsync(
                draft,
                freshSnapshot,
                accountPending,
                notificationPending,
                startupPending,
                cancellationToken).ConfigureAwait(true);
            if (earlyResult is not null)
            {
                return earlyResult;
            }

            accountApplied = true;
        }

        if (IsStopped(cancellationToken))
        {
            return CanceledResult(accountApplied, notificationApplied, startupApplied: false);
        }

        if (notificationPending)
        {
            var earlyResult = await ApplyNotificationsAsync(
                draft,
                notificationPreferences,
                notificationResetRequested,
                accountPending,
                notificationPending,
                startupPending,
                accountApplied,
                cancellationToken).ConfigureAwait(true);
            if (earlyResult is not null)
            {
                return earlyResult;
            }

            notificationApplied = true;
        }

        if (IsStopped(cancellationToken))
        {
            return CanceledResult(accountApplied, notificationApplied, startupApplied: false);
        }

        if (startupPending)
        {
            if (!SettingsStartupApply.IsPlanCurrent(draft, startupPlan))
            {
                SettingsStartupApply.SetChangedError(draft);
                return FailureResult(
                    accountPending,
                    notificationPending,
                    startupPending: true,
                    accountApplied,
                    notificationApplied,
                    startupApplied: false);
            }

            var earlyResult = await _startupApply.ApplyAsync(
                draft,
                startupPlan,
                accountPending,
                notificationPending,
                accountApplied,
                notificationApplied,
                cancellationToken).ConfigureAwait(true);
            if (earlyResult is not null)
            {
                return earlyResult;
            }
        }

        return new SettingsApplyResult(
            SettingsApplyOutcome.Applied,
            accountApplied,
            notificationApplied,
            StartupApplied: startupPending,
            Announcement: "Settings applied.");
    }

    private async Task<(SettingsApplyResult? Failure, AccountOrderSnapshot? Snapshot)>
        LoadSnapshotForApplyAsync(
            SettingsDraft draft,
            bool accountPending,
            bool notificationPending,
            bool startupPending,
            CancellationToken cancellationToken)
    {
        if (!accountPending)
        {
            return (null, null);
        }

        var (snapshot, canceled) = await LoadSnapshotAsync(cancellationToken).ConfigureAwait(true);
        if (canceled)
        {
            return (CanceledResult(false, false, false), null);
        }

        if (snapshot is null)
        {
            draft.SetSectionError(SettingsSection.Account, AccountLoadError);
            return (FailureResult(
                accountPending,
                notificationPending,
                startupPending,
                accountApplied: false,
                notificationApplied: false,
                startupApplied: false), null);
        }

        return (null, snapshot);
    }

    private SettingsApplyResult? ConfirmStartupIfReady(
        SettingsDraft draft,
        StartupApplyPlan? startupPlan,
        bool accountPending,
        bool notificationPending,
        bool startupPending,
        CancellationToken cancellationToken)
    {
        if (IsStopped(cancellationToken))
        {
            return CanceledResult(false, false, false);
        }

        if (!SettingsStartupApply.IsPlanCurrent(draft, startupPlan))
        {
            SettingsStartupApply.SetChangedError(draft);
            return FailureResult(
                accountPending,
                notificationPending,
                startupPending,
                accountApplied: false,
                notificationApplied: false,
                startupApplied: false);
        }

        if (!_startupApply.Confirm(startupPlan))
        {
            return new SettingsApplyResult(
                SettingsApplyOutcome.Declined,
                AccountApplied: false,
                NotificationApplied: false,
                StartupApplied: false,
                Announcement: "Changes were not applied.");
        }

        if (IsStopped(cancellationToken))
        {
            return CanceledResult(false, false, false);
        }

        if (!SettingsStartupApply.IsPlanCurrent(draft, startupPlan))
        {
            SettingsStartupApply.SetChangedError(draft);
            return FailureResult(
                accountPending,
                notificationPending,
                startupPending,
                accountApplied: false,
                notificationApplied: false,
                startupApplied: false);
        }

        return null;
    }

    private static bool TryPrepareSections(
        SettingsDraft draft,
        bool notificationPending,
        bool startupPending,
        out NotificationPreferences? notificationPreferences,
        out bool notificationResetRequested,
        out StartupApplyPlan? startupPlan)
    {
        notificationPreferences = null;
        notificationResetRequested = false;
        startupPlan = null;
        if (notificationPending)
        {
            notificationResetRequested = draft.Notifications.ResetRequested;
            if (!draft.Notifications.TryBuild(out notificationPreferences, out var notificationError))
            {
                draft.SetSectionError(
                    SettingsSection.Notifications,
                    notificationError ?? NotificationValidationError);
                return false;
            }
        }

        if (!startupPending)
        {
            return true;
        }

        if (!SettingsStartupApply.TryCreatePlan(draft, out startupPlan, out var startupError))
        {
            draft.SetSectionError(
                SettingsSection.Startup,
                startupError ?? "Startup registration state does not allow that action.");
            return false;
        }

        return true;
    }

    private async Task<(AccountOrderSnapshot? Snapshot, bool Canceled)> LoadSnapshotAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            var snapshot = await _loadAccountSnapshot(cancellationToken).ConfigureAwait(true);
            return IsStopped(cancellationToken) ? (null, true) : (snapshot, false);
        }
        catch (OperationCanceledException)
        {
            return (null, true);
        }
        catch (Exception exception) when (IsExpectedStorageFailure(exception))
        {
            return IsStopped(cancellationToken) ? (null, true) : (null, false);
        }
    }

    private async Task<SettingsApplyResult?> ApplyAccountAsync(
        SettingsDraft draft,
        AccountOrderSnapshot? snapshot,
        bool accountPending,
        bool notificationPending,
        bool startupPending,
        CancellationToken cancellationToken)
    {
        if (IsStopped(cancellationToken))
        {
            return CanceledResult(accountApplied: false, notificationApplied: false, startupApplied: false);
        }

        if (snapshot is not { } currentSnapshot)
        {
            draft.SetSectionError(SettingsSection.Account, AccountLoadError);
            return FailureResult(
                accountPending,
                notificationPending,
                startupPending,
                accountApplied: false,
                notificationApplied: false,
                startupApplied: false);
        }

        var displayCommit = await _displaySession
            .CommitAsync(draft.AccountDraft, currentSnapshot, cancellationToken)
            .ConfigureAwait(true);
        if (displayCommit.Outcome == DisplayPreferencesCommitOutcome.Canceled ||
            IsStopped(cancellationToken))
        {
            return CanceledResult(accountApplied: false, notificationApplied: false, startupApplied: false);
        }

        if (displayCommit.Outcome == DisplayPreferencesCommitOutcome.Retry)
        {
            draft.SetSectionError(SettingsSection.Account, AccountSaveError);
            return FailureResult(
                accountPending,
                notificationPending,
                startupPending,
                accountApplied: false,
                notificationApplied: false,
                startupApplied: false);
        }

        draft.AcceptDisplayApplied(
            displayCommit.Preferences,
            displayCommit.AccountOrder,
            currentSnapshot);
        if (IsStopped(cancellationToken))
        {
            return CanceledResult(accountApplied: true, notificationApplied: false, startupApplied: false);
        }

        _accountOrderApplied(displayCommit.AccountOrder);
        if (IsStopped(cancellationToken))
        {
            return CanceledResult(accountApplied: true, notificationApplied: false, startupApplied: false);
        }

        return null;
    }

    private async Task<SettingsApplyResult?> ApplyNotificationsAsync(
        SettingsDraft draft,
        NotificationPreferences? preferences,
        bool resetRequested,
        bool accountPending,
        bool notificationPending,
        bool startupPending,
        bool accountApplied,
        CancellationToken cancellationToken)
    {
        if (preferences is not { } currentPreferences)
        {
            draft.SetSectionError(SettingsSection.Notifications, NotificationValidationError);
            return FailureResult(
                accountPending,
                notificationPending,
                startupPending,
                accountApplied,
                notificationApplied: false,
                startupApplied: false);
        }

        if (IsStopped(cancellationToken))
        {
            return CanceledResult(accountApplied, notificationApplied: false, startupApplied: false);
        }

        var notificationCommit = await _notificationSession
            .CommitAsync(currentPreferences, resetRequested, cancellationToken)
            .ConfigureAwait(true);
        if (notificationCommit.Outcome == NotificationPreferencesCommitOutcome.Canceled ||
            IsStopped(cancellationToken))
        {
            return CanceledResult(accountApplied, notificationApplied: false, startupApplied: false);
        }

        if (notificationCommit.Outcome == NotificationPreferencesCommitOutcome.Retry)
        {
            draft.SetSectionError(SettingsSection.Notifications, NotificationSaveError);
            return FailureResult(
                accountPending,
                notificationPending,
                startupPending,
                accountApplied,
                notificationApplied: false,
                startupApplied: false);
        }

        draft.AcceptNotificationApplied(notificationCommit.Preferences);
        if (IsStopped(cancellationToken))
        {
            return CanceledResult(accountApplied, notificationApplied: true, startupApplied: false);
        }

        _notificationPreferencesApplied(notificationCommit.Preferences);
        if (IsStopped(cancellationToken))
        {
            return CanceledResult(accountApplied, notificationApplied: true, startupApplied: false);
        }

        return null;
    }

    private bool IsStopped(CancellationToken cancellationToken) =>
        cancellationToken.IsCancellationRequested ||
        !_displaySession.IsAccepting ||
        !_notificationSession.IsAccepting ||
        !_startupApply.IsAccepting;

    private static bool IsExpectedStorageFailure(Exception exception) =>
        exception is IOException or
            UnauthorizedAccessException or
            InvalidOperationException or
            NotSupportedException or
            System.Security.SecurityException;

    private static SettingsApplyResult FailureResult(
        bool accountPending,
        bool notificationPending,
        bool startupPending,
        bool accountApplied,
        bool notificationApplied,
        bool startupApplied) =>
        SettingsApplyResults.FailureResult(
            accountPending,
            notificationPending,
            startupPending,
            accountApplied,
            notificationApplied,
            startupApplied);

    private static SettingsApplyResult CanceledResult(
        bool accountApplied,
        bool notificationApplied,
        bool startupApplied) =>
        SettingsApplyResults.CanceledResult(
            accountApplied,
            notificationApplied,
            startupApplied);
}
