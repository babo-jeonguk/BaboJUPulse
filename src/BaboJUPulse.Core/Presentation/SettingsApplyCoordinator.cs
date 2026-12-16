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
    private const string StartupStateError =
        "Startup registration state does not allow that action.";

    private readonly DisplayPreferencesSessionController _displaySession;
    private readonly NotificationPreferencesSession _notificationSession;
    private readonly StartupRegistrationSession _startupSession;
    private readonly Func<CancellationToken, Task<AccountOrderSnapshot>> _loadAccountSnapshot;
    private readonly Action<IReadOnlyList<Guid>> _accountOrderApplied;
    private readonly Action<NotificationPreferences> _notificationPreferencesApplied;
    private readonly Func<StartupConfirmationRequest, bool> _confirmStartupChange;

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
        _startupSession = startupSession;
        _loadAccountSnapshot = loadAccountSnapshot;
        _accountOrderApplied = accountOrderApplied;
        _notificationPreferencesApplied = notificationPreferencesApplied;
        _confirmStartupChange = confirmStartupChange;
    }

    public async Task<SettingsApplyResult> ApplyAsync(
        SettingsDraft draft,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);

        if (IsStopped(cancellationToken))
        {
            return CanceledResult(accountApplied: false, notificationApplied: false, startupApplied: false);
        }

        draft.ClearSectionErrors();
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
                out var startupOperation))
        {
            return FailureResult(
                accountPending,
                notificationPending,
                startupPending,
                accountApplied: false,
                notificationApplied: false,
                startupApplied: false);
        }

        AccountOrderSnapshot? freshSnapshot = null;
        if (accountPending)
        {
            var (snapshot, canceled) = await LoadSnapshotAsync(cancellationToken).ConfigureAwait(true);
            if (canceled)
            {
                return CanceledResult(accountApplied: false, notificationApplied: false, startupApplied: false);
            }

            if (snapshot is null)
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

            freshSnapshot = snapshot;
        }

        if (IsStopped(cancellationToken))
        {
            return CanceledResult(accountApplied: false, notificationApplied: false, startupApplied: false);
        }

        if (startupPending &&
            draft.Startup.ConfirmationRequest is { } confirmationRequest)
        {
            if (!_confirmStartupChange(confirmationRequest))
            {
                return new SettingsApplyResult(
                    SettingsApplyOutcome.Declined,
                    AccountApplied: false,
                    NotificationApplied: false,
                    StartupApplied: false,
                    Announcement: "Changes were not applied.");
            }
        }

        if (IsStopped(cancellationToken))
        {
            return CanceledResult(accountApplied: false, notificationApplied: false, startupApplied: false);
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

        if (notificationPending)
        {
            var earlyResult = await ApplyNotificationsAsync(
                draft,
                notificationPreferences,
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

        if (startupPending)
        {
            var earlyResult = await ApplyStartupAsync(
                draft,
                startupOperation,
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

    private static bool TryPrepareSections(
        SettingsDraft draft,
        bool notificationPending,
        bool startupPending,
        out NotificationPreferences? notificationPreferences,
        out StartupRegistrationOperation? startupOperation)
    {
        notificationPreferences = null;
        if (notificationPending &&
            !draft.Notifications.TryBuild(out notificationPreferences, out var notificationError))
        {
            draft.SetSectionError(
                SettingsSection.Notifications,
                notificationError ?? NotificationValidationError);
            startupOperation = null;
            return false;
        }

        startupOperation = draft.Startup.PendingOperation;
        if (startupPending &&
            !ValidateStartup(draft, startupOperation, out var startupValidationError))
        {
            draft.SetSectionError(
                SettingsSection.Startup,
                startupValidationError ?? StartupStateError);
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
        _accountOrderApplied(displayCommit.AccountOrder);
        return null;
    }

    private async Task<SettingsApplyResult?> ApplyNotificationsAsync(
        SettingsDraft draft,
        NotificationPreferences? preferences,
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

        var resetRequested = draft.Notifications.ResetRequested;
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
        _notificationPreferencesApplied(notificationCommit.Preferences);
        return null;
    }

    private async Task<SettingsApplyResult?> ApplyStartupAsync(
        SettingsDraft draft,
        StartupRegistrationOperation? startupOperation,
        bool accountPending,
        bool notificationPending,
        bool accountApplied,
        bool notificationApplied,
        CancellationToken cancellationToken)
    {
        if (startupOperation is not { } operation)
        {
            draft.SetSectionError(SettingsSection.Startup, StartupStateError);
            return FailureResult(
                accountPending,
                notificationPending,
                startupPending: true,
                accountApplied,
                notificationApplied,
                startupApplied: false);
        }

        var expectedState = draft.Startup.ObservedState;
        StartupRegistrationOperationResult startupResult;
        try
        {
            startupResult = await ExecuteStartupAsync(
                operation,
                expectedState,
                cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return CanceledResult(accountApplied, notificationApplied, startupApplied: false);
        }

        if (IsStopped(cancellationToken) ||
            startupResult.Outcome == StartupRegistrationOperationOutcome.Canceled)
        {
            return CanceledResult(accountApplied, notificationApplied, startupApplied: false);
        }

        switch (startupResult.Outcome)
        {
            case StartupRegistrationOperationOutcome.Succeeded:
            case StartupRegistrationOperationOutcome.AlreadySatisfied:
                if (IsStopped(cancellationToken))
                {
                    return CanceledResult(accountApplied, notificationApplied, startupApplied: false);
                }

                draft.AcceptStartupApplied(startupResult.ObservedState);
                return null;
            case StartupRegistrationOperationOutcome.Rejected:
                draft.Startup.AcceptObserved(startupResult.ObservedState);
                draft.SetSectionError(SettingsSection.Startup, StartupRegistrationMessages.StateChanged);
                return FailureResult(
                    accountPending,
                    notificationPending,
                    startupPending: true,
                    accountApplied,
                    notificationApplied,
                    startupApplied: false);
            case StartupRegistrationOperationOutcome.Failed:
                return HandleStartupFailed(
                    draft,
                    startupResult,
                    expectedState,
                    accountPending,
                    notificationPending,
                    accountApplied,
                    notificationApplied);
            case StartupRegistrationOperationOutcome.VerificationFailed:
                return await HandleStartupVerificationFailedAsync(
                    draft,
                    accountPending,
                    notificationPending,
                    accountApplied,
                    notificationApplied,
                    cancellationToken).ConfigureAwait(true);
            default:
                draft.SetSectionError(SettingsSection.Startup, StartupRegistrationMessages.MutationUnchanged);
                return FailureResult(
                    accountPending,
                    notificationPending,
                    startupPending: true,
                    accountApplied,
                    notificationApplied,
                    startupApplied: false);
        }
    }

    private static SettingsApplyResult HandleStartupFailed(
        SettingsDraft draft,
        StartupRegistrationOperationResult startupResult,
        StartupRegistrationSnapshot expectedState,
        bool accountPending,
        bool notificationPending,
        bool accountApplied,
        bool notificationApplied)
    {
        if (!SnapshotsEqual(startupResult.ObservedState, expectedState))
        {
            draft.Startup.AcceptObserved(startupResult.ObservedState);
            draft.SetSectionError(
                SettingsSection.Startup,
                string.IsNullOrWhiteSpace(startupResult.Message)
                    ? StartupRegistrationMessages.StateChanged
                    : startupResult.Message);
        }
        else
        {
            draft.SetSectionError(
                SettingsSection.Startup,
                string.IsNullOrWhiteSpace(startupResult.Message)
                    ? StartupRegistrationMessages.MutationUnchanged
                    : startupResult.Message);
        }

        return FailureResult(
            accountPending,
            notificationPending,
            startupPending: true,
            accountApplied,
            notificationApplied,
            startupApplied: false);
    }

    private async Task<SettingsApplyResult> HandleStartupVerificationFailedAsync(
        SettingsDraft draft,
        bool accountPending,
        bool notificationPending,
        bool accountApplied,
        bool notificationApplied,
        CancellationToken cancellationToken)
    {
        StartupRegistrationSnapshot refreshed;
        try
        {
            refreshed = await _startupSession.ReadAsync(cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return CanceledResult(accountApplied, notificationApplied, startupApplied: false);
        }

        if (IsStopped(cancellationToken))
        {
            return CanceledResult(accountApplied, notificationApplied, startupApplied: false);
        }

        draft.Startup.AcceptObserved(refreshed);
        draft.SetSectionError(SettingsSection.Startup, StartupRegistrationMessages.VerificationUnavailable);
        return FailureResult(
            accountPending,
            notificationPending,
            startupPending: true,
            accountApplied,
            notificationApplied,
            startupApplied: false);
    }

    private Task<StartupRegistrationOperationResult> ExecuteStartupAsync(
        StartupRegistrationOperation operation,
        StartupRegistrationSnapshot expectedState,
        CancellationToken cancellationToken) => operation switch
        {
            StartupRegistrationOperation.Enable =>
                _startupSession.EnableAsync(expectedState, cancellationToken),
            StartupRegistrationOperation.Disable =>
                _startupSession.DisableAsync(expectedState, cancellationToken),
            StartupRegistrationOperation.Repair =>
                _startupSession.RepairAsync(expectedState, cancellationToken),
            StartupRegistrationOperation.RemoveStale =>
                _startupSession.RemoveStaleAsync(expectedState, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(operation)),
        };

    private static bool ValidateStartup(
        SettingsDraft draft,
        StartupRegistrationOperation? operation,
        out string? error)
    {
        if (draft.Startup.Status is StartupRegistrationStatus.Conflicting or
            StartupRegistrationStatus.Unavailable)
        {
            error = draft.Startup.WarningTooltip;
            return false;
        }

        if (operation is not { } pendingOperation)
        {
            error = StartupStateError;
            return false;
        }

        var valid = pendingOperation switch
        {
            StartupRegistrationOperation.Enable =>
                draft.Startup.Status == StartupRegistrationStatus.Absent &&
                draft.Startup.CanRegisterCurrentExecutable,
            StartupRegistrationOperation.Disable =>
                draft.Startup.Status == StartupRegistrationStatus.Registered,
            StartupRegistrationOperation.Repair =>
                draft.Startup.Status == StartupRegistrationStatus.Stale &&
                draft.Startup.CanRegisterCurrentExecutable,
            StartupRegistrationOperation.RemoveStale =>
                draft.Startup.Status == StartupRegistrationStatus.Stale,
            _ => false,
        };
        if (!valid)
        {
            error = pendingOperation is StartupRegistrationOperation.Enable or
                StartupRegistrationOperation.Repair
                ? draft.Startup.ExecutableFailureText
                : StartupStateError;
            return false;
        }

        error = null;
        return true;
    }

    private bool IsStopped(CancellationToken cancellationToken) =>
        cancellationToken.IsCancellationRequested ||
        !_displaySession.IsAccepting ||
        !_notificationSession.IsAccepting ||
        !_startupSession.IsAccepting;

    private static bool SnapshotsEqual(
        StartupRegistrationSnapshot left,
        StartupRegistrationSnapshot right) =>
        left.Status == right.Status &&
        left.Failure == right.Failure &&
        string.Equals(left.ObservedCommand, right.ObservedCommand, StringComparison.Ordinal);

    private static SettingsApplyResult FailureResult(
        bool accountPending,
        bool notificationPending,
        bool startupPending,
        bool accountApplied,
        bool notificationApplied,
        bool startupApplied)
    {
        var outcome = accountApplied || notificationApplied || startupApplied
            ? SettingsApplyOutcome.Partial
            : SettingsApplyOutcome.Failed;
        var parts = new List<string>(3);
        if (accountPending)
        {
            parts.Add(accountApplied ? "Account order saved." : "Account order not saved.");
        }

        if (notificationPending)
        {
            parts.Add(notificationApplied
                ? "Notification preferences saved."
                : "Notification preferences not saved.");
        }

        if (startupPending)
        {
            parts.Add(startupApplied ? "Startup setting saved." : "Startup setting not saved.");
        }

        return new SettingsApplyResult(
            outcome,
            accountApplied,
            notificationApplied,
            startupApplied,
            string.Join(" ", parts));
    }

    private static SettingsApplyResult CanceledResult(
        bool accountApplied,
        bool notificationApplied,
        bool startupApplied) =>
        new(
            SettingsApplyOutcome.Canceled,
            accountApplied,
            notificationApplied,
            startupApplied,
            Announcement: null);

    private static bool IsExpectedStorageFailure(Exception exception) =>
        exception is IOException or
            UnauthorizedAccessException or
            InvalidOperationException or
            NotSupportedException or
            System.Security.SecurityException;
}
