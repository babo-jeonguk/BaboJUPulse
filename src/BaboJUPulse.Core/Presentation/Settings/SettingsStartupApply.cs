using BaboJUPulse.Core.SharedDomain.Startup;

namespace BaboJUPulse.Core.Presentation.Settings;

internal sealed record StartupApplyPlan(
    StartupRegistrationOperation Operation,
    StartupConfirmationRequest? ConfirmationRequest,
    StartupRegistrationSnapshot ExpectedState,
    long Revision);

internal static class SettingsApplyResults
{
    internal static SettingsApplyResult FailureResult(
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

    internal static SettingsApplyResult CanceledResult(
        bool accountApplied,
        bool notificationApplied,
        bool startupApplied) =>
        new(
            SettingsApplyOutcome.Canceled,
            accountApplied,
            notificationApplied,
            startupApplied,
            Announcement: null);
}

internal sealed class SettingsStartupApply
{
    private const string StartupStateError =
        "Startup registration state does not allow that action.";
    private const string StartupChangedError =
        "Startup setting changed while applying. Review the choice and try again.";

    private readonly StartupRegistrationSession _session;
    private readonly Func<StartupConfirmationRequest, bool> _confirm;
    private readonly Func<CancellationToken, bool> _isStopped;

    internal SettingsStartupApply(
        StartupRegistrationSession session,
        Func<StartupConfirmationRequest, bool> confirm,
        Func<CancellationToken, bool> isStopped)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(confirm);
        ArgumentNullException.ThrowIfNull(isStopped);

        _session = session;
        _confirm = confirm;
        _isStopped = isStopped;
    }

    internal bool IsAccepting => _session.IsAccepting;

    internal static bool TryCreatePlan(
        SettingsDraft draft,
        out StartupApplyPlan? plan,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(draft);
        plan = null;
        var expectedState = draft.Startup.ObservedState;
        var operation = draft.Startup.PendingOperation;
        var confirmation = draft.Startup.ConfirmationRequest;
        if (!ValidateStartup(draft, operation, expectedState.Status, out error))
        {
            return false;
        }

        if (operation is not { } pendingOperation)
        {
            error = StartupStateError;
            return false;
        }

        plan = new StartupApplyPlan(
            pendingOperation,
            confirmation,
            expectedState,
            draft.Startup.Revision);
        return true;
    }

    internal static bool IsPlanCurrent(
        SettingsDraft draft,
        StartupApplyPlan? plan)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (plan is null)
        {
            return true;
        }

        return draft.Startup.Revision == plan.Revision &&
            draft.Startup.PendingOperation == plan.Operation &&
            draft.Startup.ConfirmationRequest == plan.ConfirmationRequest &&
            SnapshotsEqual(draft.Startup.ObservedState, plan.ExpectedState);
    }

    internal bool Confirm(StartupApplyPlan? plan)
    {
        if (plan?.ConfirmationRequest is not { } confirmationRequest)
        {
            return true;
        }

        return _confirm(confirmationRequest);
    }

    internal static void SetChangedError(SettingsDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        draft.SetSectionError(SettingsSection.Startup, StartupChangedError);
    }

    internal async Task<SettingsApplyResult?> ApplyAsync(
        SettingsDraft draft,
        StartupApplyPlan? startupPlan,
        bool accountPending,
        bool notificationPending,
        bool accountApplied,
        bool notificationApplied,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (startupPlan is null)
        {
            draft.SetSectionError(SettingsSection.Startup, StartupStateError);
            return SettingsApplyResults.FailureResult(
                accountPending,
                notificationPending,
                startupPending: true,
                accountApplied,
                notificationApplied,
                startupApplied: false);
        }

        if (_isStopped(cancellationToken))
        {
            return SettingsApplyResults.CanceledResult(
                accountApplied,
                notificationApplied,
                startupApplied: false);
        }

        if (!IsPlanCurrent(draft, startupPlan))
        {
            SetChangedError(draft);
            return SettingsApplyResults.FailureResult(
                accountPending,
                notificationPending,
                startupPending: true,
                accountApplied,
                notificationApplied,
                startupApplied: false);
        }

        var operation = startupPlan.Operation;
        var expectedState = startupPlan.ExpectedState;
        StartupRegistrationOperationResult startupResult;
        try
        {
            startupResult = await ExecuteAsync(
                operation,
                expectedState,
                cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return SettingsApplyResults.CanceledResult(
                accountApplied,
                notificationApplied,
                startupApplied: false);
        }

        if (_isStopped(cancellationToken) ||
            startupResult.Outcome == StartupRegistrationOperationOutcome.Canceled)
        {
            return SettingsApplyResults.CanceledResult(
                accountApplied,
                notificationApplied,
                startupApplied: false);
        }

        switch (startupResult.Outcome)
        {
            case StartupRegistrationOperationOutcome.Succeeded:
            case StartupRegistrationOperationOutcome.AlreadySatisfied:
                if (_isStopped(cancellationToken))
                {
                    return SettingsApplyResults.CanceledResult(
                        accountApplied,
                        notificationApplied,
                        startupApplied: false);
                }

                draft.AcceptStartupApplied(startupResult.ObservedState);
                if (_isStopped(cancellationToken))
                {
                    return SettingsApplyResults.CanceledResult(
                        accountApplied,
                        notificationApplied,
                        startupApplied: true);
                }

                return null;
            case StartupRegistrationOperationOutcome.Rejected:
                draft.Startup.AcceptObserved(startupResult.ObservedState);
                draft.SetSectionError(SettingsSection.Startup, StartupRegistrationMessages.StateChanged);
                return SettingsApplyResults.FailureResult(
                    accountPending,
                    notificationPending,
                    startupPending: true,
                    accountApplied,
                    notificationApplied,
                    startupApplied: false);
            case StartupRegistrationOperationOutcome.Failed:
                return HandleFailed(
                    draft,
                    startupResult,
                    expectedState,
                    accountPending,
                    notificationPending,
                    accountApplied,
                    notificationApplied);
            case StartupRegistrationOperationOutcome.VerificationFailed:
                return await HandleVerificationFailedAsync(
                    draft,
                    accountPending,
                    notificationPending,
                    accountApplied,
                    notificationApplied,
                    cancellationToken).ConfigureAwait(true);
            default:
                draft.SetSectionError(SettingsSection.Startup, StartupRegistrationMessages.MutationUnchanged);
                return SettingsApplyResults.FailureResult(
                    accountPending,
                    notificationPending,
                    startupPending: true,
                    accountApplied,
                    notificationApplied,
                    startupApplied: false);
        }
    }

    private static SettingsApplyResult HandleFailed(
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

        return SettingsApplyResults.FailureResult(
            accountPending,
            notificationPending,
            startupPending: true,
            accountApplied,
            notificationApplied,
            startupApplied: false);
    }

    private async Task<SettingsApplyResult> HandleVerificationFailedAsync(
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
            refreshed = await _session.ReadAsync(cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return SettingsApplyResults.CanceledResult(
                accountApplied,
                notificationApplied,
                startupApplied: false);
        }

        if (_isStopped(cancellationToken))
        {
            return SettingsApplyResults.CanceledResult(
                accountApplied,
                notificationApplied,
                startupApplied: false);
        }

        draft.Startup.AcceptObserved(refreshed);
        draft.SetSectionError(SettingsSection.Startup, StartupRegistrationMessages.VerificationUnavailable);
        return SettingsApplyResults.FailureResult(
            accountPending,
            notificationPending,
            startupPending: true,
            accountApplied,
            notificationApplied,
            startupApplied: false);
    }

    private Task<StartupRegistrationOperationResult> ExecuteAsync(
        StartupRegistrationOperation operation,
        StartupRegistrationSnapshot expectedState,
        CancellationToken cancellationToken) => operation switch
        {
            StartupRegistrationOperation.Enable =>
                _session.EnableAsync(expectedState, cancellationToken),
            StartupRegistrationOperation.Disable =>
                _session.DisableAsync(expectedState, cancellationToken),
            StartupRegistrationOperation.Repair =>
                _session.RepairAsync(expectedState, cancellationToken),
            StartupRegistrationOperation.RemoveStale =>
                _session.RemoveStaleAsync(expectedState, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(operation)),
        };

    private static bool ValidateStartup(
        SettingsDraft draft,
        StartupRegistrationOperation? operation,
        StartupRegistrationStatus status,
        out string? error)
    {
        if (status is StartupRegistrationStatus.Conflicting or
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
                status == StartupRegistrationStatus.Absent &&
                draft.Startup.CanRegisterCurrentExecutable,
            StartupRegistrationOperation.Disable =>
                status == StartupRegistrationStatus.Registered,
            StartupRegistrationOperation.Repair =>
                status == StartupRegistrationStatus.Stale &&
                draft.Startup.CanRegisterCurrentExecutable,
            StartupRegistrationOperation.RemoveStale =>
                status == StartupRegistrationStatus.Stale,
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

    private static bool SnapshotsEqual(
        StartupRegistrationSnapshot left,
        StartupRegistrationSnapshot right) =>
        left.Status == right.Status &&
        left.Failure == right.Failure &&
        string.Equals(left.ObservedCommand, right.ObservedCommand, StringComparison.Ordinal);
}
