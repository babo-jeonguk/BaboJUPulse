using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

public enum AddAccountFlowPhase
{
    Loading,
    Editing,
    Unavailable,
    Checking,
    Committing,
    ClaudeSetup,
    Closed,
}

/// <summary>
/// Immutable snapshot of one Add account invocation. A monotonically increasing editor
/// epoch identifies the currently mounted editor; selection changes, refreshes that lose
/// the selected provider, submission transitions, and dismissal all invalidate older
/// editor generations.
/// </summary>
public sealed record AddAccountFlowState(
    AddAccountFlowPhase Phase,
    AddAccountAvailability Availability,
    ProviderId? SelectedProviderId,
    long EditorEpoch,
    string? Feedback,
    ClaudeCodeSetupPresentation? ClaudeSetup,
    QuotaAccountId? CommittedAccountId)
{
    public bool IsBusy => Phase is AddAccountFlowPhase.Checking or AddAccountFlowPhase.Committing;

    public bool IsEditable => Phase == AddAccountFlowPhase.Editing;

    public AddAccountProviderOption? SelectedOption =>
        SelectedProviderId is { } selected
            ? Availability.FindOption(selected)
            : null;
}

public enum AddAccountSubmissionOutcome
{
    Committed,
    Failed,
    CleanupIncomplete,
    Cancelled,
    NoEligibleTarget,
}

public sealed record AddAccountSubmissionConfirmation(
    ProviderId ProviderId,
    long EditorEpoch);

/// <summary>
/// Result of one admitted enrollment submission. A committed result carries the exact
/// returned local **QuotaAccountId**; a definite cancellation is distinct from a
/// cleanup-incomplete or indeterminate outcome.
/// </summary>
public sealed record AddAccountSubmissionResult(
    AddAccountSubmissionOutcome Outcome,
    QuotaAccountId? AccountId = null,
    string? FailureMessage = null,
    ClaudeCodeSetupPresentation? ClaudeCodeSetup = null)
{
    public static AddAccountSubmissionResult Committed(
        QuotaAccountId accountId,
        ClaudeCodeSetupPresentation? claudeCodeSetup = null) =>
        new(
            AddAccountSubmissionOutcome.Committed,
            accountId,
            FailureMessage: null,
            claudeCodeSetup);

    public static AddAccountSubmissionResult CommittedWithoutAccountId(
        ClaudeCodeSetupPresentation? claudeCodeSetup = null) =>
        new(
            AddAccountSubmissionOutcome.Committed,
            AccountId: null,
            FailureMessage: null,
            claudeCodeSetup);

    public static AddAccountSubmissionResult Failed(string? message = null) =>
        new(AddAccountSubmissionOutcome.Failed, FailureMessage: message);

    public static AddAccountSubmissionResult CleanupIncomplete(string? message = null) =>
        new(AddAccountSubmissionOutcome.CleanupIncomplete, FailureMessage: message);

    public static AddAccountSubmissionResult Cancelled(string? message = null) =>
        new(AddAccountSubmissionOutcome.Cancelled, FailureMessage: message);

    public static AddAccountSubmissionResult NoEligibleTarget(string? message = null) =>
        new(AddAccountSubmissionOutcome.NoEligibleTarget, FailureMessage: message);
}

/// <summary>
/// Narrow host port for one Add invocation. The coordinator reads availability and asks
/// the host to submit only the explicitly confirmed active editor; it never sees WPF,
/// input controls, credentials, filesystem discovery, or clipboard state.
/// </summary>
public interface IAddAccountFlowHost
{
    Task<AddAccountAvailability> GetAvailabilityAsync(CancellationToken cancellationToken);

    Task<AddAccountSubmissionResult> SubmitAsync(
        AddAccountSubmissionConfirmation confirmation,
        CancellationToken cancellationToken);

    void ApplyState(AddAccountFlowState state);
}

/// <summary>
/// Portable Add account invocation state machine. It owns selection identity, editor
/// generations, duplicate admission, confirmation refresh, and terminal outcomes while
/// the host persists sandboxed input ownership and UI lifetime.
/// </summary>
public sealed class AddAccountFlowCoordinator
{
    public const string BusyMessage = "Adding account…";
    public const string FailedMessage = "The account was not added. Review the details and try again.";
    public const string CleanupIncompleteMessage =
        "The account operation did not clean up all local or protected state. Retry removal before re-enrolling, and follow the provider guidance if retry cannot complete.";
    public const string CancelledMessage =
        "Adding the account was cancelled before it was committed.";
    public const string NoProvidersMessage = "No provider can be added right now.";
    public const string UnavailableProviderMessage = "This provider is no longer available.";

    private static readonly ProviderId ClaudeCodeProviderId = new("claude-code");

    private readonly IAddAccountFlowHost _host;
    private AddAccountAvailability _availability = AddAccountAvailability.Loading;
    private AddAccountFlowPhase _phase = AddAccountFlowPhase.Loading;
    private ProviderId? _selected;
    private long _editorEpoch;
    private string? _feedback;
    private ClaudeCodeSetupPresentation? _claudeSetup;
    private QuotaAccountId? _committedAccountId;
    private int _availabilityRevision;

    public AddAccountFlowCoordinator(IAddAccountFlowHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        _host = host;
        State = BuildState();
    }

    public AddAccountFlowState State { get; private set; }

    public async Task<AddAccountFlowState> InitializeAsync(CancellationToken cancellationToken)
    {
        if (_phase != AddAccountFlowPhase.Loading)
        {
            return State;
        }

        Emit();
        var revision = ++_availabilityRevision;
        AddAccountAvailability availability;
        try
        {
            availability = await _host
                .GetAvailabilityAsync(cancellationToken)
                .ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            if (_phase == AddAccountFlowPhase.Loading)
            {
                CloseWithoutCommit();
            }

            return State;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            if (_phase == AddAccountFlowPhase.Loading)
            {
                CloseWithoutCommit();
            }

            return State;
        }

        if (_phase != AddAccountFlowPhase.Loading || revision != _availabilityRevision)
        {
            return State;
        }

        TransitionToAvailability(availability, extraFeedback: null, preserveFeedbackIfSelectedStays: false);
        return State;
    }

    public async Task<AddAccountFlowState> RefreshAvailabilityAsync(
        CancellationToken cancellationToken)
    {
        if (_phase is not (AddAccountFlowPhase.Editing or AddAccountFlowPhase.Unavailable))
        {
            return State;
        }

        var revision = ++_availabilityRevision;
        AddAccountAvailability availability;
        try
        {
            availability = await _host
                .GetAvailabilityAsync(cancellationToken)
                .ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return State;
        }

        if (cancellationToken.IsCancellationRequested ||
            _phase is not (AddAccountFlowPhase.Editing or AddAccountFlowPhase.Unavailable) ||
            revision != _availabilityRevision)
        {
            return State;
        }

        TransitionToAvailability(
            availability,
            extraFeedback: null,
            preserveFeedbackIfSelectedStays: true);
        return State;
    }

    public bool Select(ProviderId providerId)
    {
        if (_phase != AddAccountFlowPhase.Editing)
        {
            return false;
        }

        if (_availability.FindOption(providerId) is not { CanSelect: true })
        {
            return false;
        }

        if (_selected == providerId)
        {
            return true;
        }

        _selected = providerId;
        _editorEpoch++;
        _feedback = null;
        Emit();
        return true;
    }

    public async Task<AddAccountSubmissionOutcome?> ConfirmAsync(
        long editorEpoch,
        CancellationToken cancellationToken)
    {
        if (_phase != AddAccountFlowPhase.Editing ||
            _selected is not { } selected ||
            editorEpoch != _editorEpoch)
        {
            return null;
        }

        var confirmation = new AddAccountSubmissionConfirmation(selected, editorEpoch);
        var revision = ++_availabilityRevision;
        _phase = AddAccountFlowPhase.Checking;
        _feedback = null;
        Emit();

        AddAccountAvailability availability;
        try
        {
            availability = await _host
                .GetAvailabilityAsync(cancellationToken)
                .ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            if (_phase == AddAccountFlowPhase.Checking)
            {
                CloseWithoutCommit();
            }

            return AddAccountSubmissionOutcome.Cancelled;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            if (_phase == AddAccountFlowPhase.Checking)
            {
                CloseWithoutCommit();
            }

            return AddAccountSubmissionOutcome.Cancelled;
        }

        if (_phase != AddAccountFlowPhase.Checking || revision != _availabilityRevision)
        {
            return FindOutcomeForStaleConfirmation();
        }

        if (availability.FindOption(confirmation.ProviderId) is not { CanSelect: true })
        {
            TransitionToAvailability(
                availability,
                extraFeedback: null,
                preserveFeedbackIfSelectedStays: false);
            return AddAccountSubmissionOutcome.NoEligibleTarget;
        }

        _availability = availability;
        _phase = AddAccountFlowPhase.Committing;
        _feedback = null;
        Emit();

        AddAccountSubmissionResult result;
        try
        {
            result = await _host
                .SubmitAsync(confirmation, cancellationToken)
                .ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            result = AddAccountSubmissionResult.Cancelled();
        }

        return await HandleSubmissionResultAsync(confirmation, result, cancellationToken)
            .ConfigureAwait(true);
    }

    public bool Dismiss()
    {
        if (_phase == AddAccountFlowPhase.Committing ||
            (_phase == AddAccountFlowPhase.Checking &&
                !string.IsNullOrWhiteSpace(_feedback)))
        {
            return false;
        }

        if (_phase == AddAccountFlowPhase.Closed)
        {
            return true;
        }

        CloseWithoutCommit();
        return true;
    }

    private async Task<AddAccountSubmissionOutcome> HandleSubmissionResultAsync(
        AddAccountSubmissionConfirmation confirmation,
        AddAccountSubmissionResult result,
        CancellationToken cancellationToken)
    {
        if (result.Outcome == AddAccountSubmissionOutcome.Committed)
        {
            _availabilityRevision++;
            _committedAccountId = result.AccountId;
            _selected = null;
            _editorEpoch++;
            _feedback = null;
            if (confirmation.ProviderId == ClaudeCodeProviderId)
            {
                _claudeSetup = result.ClaudeCodeSetup ?? ClaudeCodeSetupPresentation.Unavailable;
                _phase = AddAccountFlowPhase.ClaudeSetup;
            }
            else
            {
                _claudeSetup = null;
                _phase = AddAccountFlowPhase.Closed;
            }

            Emit();
            return AddAccountSubmissionOutcome.Committed;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            if (_phase == AddAccountFlowPhase.Committing)
            {
                CloseWithoutCommit();
            }

            return result.Outcome;
        }

        var feedback = DescribeOutcomeFeedback(result);
        if (result.Outcome == AddAccountSubmissionOutcome.CleanupIncomplete)
        {
            _availabilityRevision++;
            _phase = AddAccountFlowPhase.Checking;
            _feedback = feedback;
            Emit();
            var refreshed = await TryRefreshAfterSettlementAsync(cancellationToken).ConfigureAwait(true);
            if (refreshed is null || _phase != AddAccountFlowPhase.Checking)
            {
                return result.Outcome;
            }

            _availability = refreshed;
            _selected = null;
            _editorEpoch++;
            _claudeSetup = null;
            _phase = AddAccountFlowPhase.Unavailable;
            _feedback = CombineFeedback(feedback, refreshed.StatusMessage);
            Emit();
            return result.Outcome;
        }

        _availabilityRevision++;
        _phase = AddAccountFlowPhase.Checking;
        _feedback = feedback;
        Emit();
        var availability = await TryRefreshAfterSettlementAsync(cancellationToken).ConfigureAwait(true);
        if (availability is null || _phase != AddAccountFlowPhase.Checking)
        {
            return result.Outcome;
        }

        TransitionToAvailability(
            availability,
            extraFeedback: feedback,
            preserveFeedbackIfSelectedStays: false);
        return result.Outcome;
    }

    private async Task<AddAccountAvailability?> TryRefreshAfterSettlementAsync(
        CancellationToken cancellationToken)
    {
        var revision = _availabilityRevision;
        try
        {
            var availability = await _host
                .GetAvailabilityAsync(cancellationToken)
                .ConfigureAwait(true);
            if (cancellationToken.IsCancellationRequested ||
                _phase != AddAccountFlowPhase.Checking ||
                revision != _availabilityRevision)
            {
                if (_phase == AddAccountFlowPhase.Checking)
                {
                    CloseWithoutCommit();
                }

                return null;
            }

            return availability;
        }
        catch (OperationCanceledException)
        {
            if (_phase == AddAccountFlowPhase.Checking)
            {
                CloseWithoutCommit();
            }

            return null;
        }
    }

    private AddAccountSubmissionOutcome FindOutcomeForStaleConfirmation() =>
        _phase == AddAccountFlowPhase.Closed
            ? AddAccountSubmissionOutcome.Cancelled
            : AddAccountSubmissionOutcome.NoEligibleTarget;

    private void TransitionToAvailability(
        AddAccountAvailability availability,
        string? extraFeedback,
        bool preserveFeedbackIfSelectedStays)
    {
        ArgumentNullException.ThrowIfNull(availability);
        _availability = availability;
        var previous = _selected;
        if (previous is { } previousId &&
            availability.FindOption(previousId) is { CanSelect: true })
        {
            _selected = previousId;
            _phase = AddAccountFlowPhase.Editing;
            _feedback = preserveFeedbackIfSelectedStays
                ? extraFeedback ?? _feedback
                : extraFeedback;
            Emit();
            return;
        }

        var lossMessage = previous is { } lostId
            ? DescribeUnavailable(availability, lostId)
            : null;
        var fallback = availability.FirstSelectable();
        if (fallback is not null)
        {
            _selected = fallback.ProviderId;
            _phase = AddAccountFlowPhase.Editing;
        }
        else
        {
            _selected = null;
            _phase = AddAccountFlowPhase.Unavailable;
        }

        if (_selected != previous)
        {
            _editorEpoch++;
        }

        _feedback = fallback is not null
            ? CombineFeedback(extraFeedback, lossMessage)
            : CombineFeedback(
                extraFeedback,
                lossMessage ?? availability.StatusMessage ?? FirstDisabledReason(availability));
        Emit();
    }

    private static string DescribeUnavailable(
        AddAccountAvailability availability,
        ProviderId providerId)
    {
        var option = availability.FindOption(providerId);
        var name = option?.Presentation.DisplayName ?? providerId.Value;
        if (option is { } found && !string.IsNullOrWhiteSpace(found.Reason))
        {
            return $"{name}: {found.Reason}";
        }

        if (!string.IsNullOrWhiteSpace(availability.StatusMessage))
        {
            return $"{name}: {availability.StatusMessage}";
        }

        return $"{name}: {UnavailableProviderMessage}";
    }

    private static string FirstDisabledReason(AddAccountAvailability availability)
    {
        for (var index = 0; index < availability.Options.Count; index++)
        {
            var option = availability.Options[index];
            if (!string.IsNullOrWhiteSpace(option.Reason))
            {
                return $"{option.Presentation.DisplayName}: {option.Reason}";
            }
        }

        return NoProvidersMessage;
    }

    private static string? DescribeOutcomeFeedback(AddAccountSubmissionResult result)
    {
        if (!string.IsNullOrWhiteSpace(result.FailureMessage))
        {
            return result.FailureMessage;
        }

        return result.Outcome switch
        {
            AddAccountSubmissionOutcome.CleanupIncomplete => CleanupIncompleteMessage,
            AddAccountSubmissionOutcome.Cancelled => CancelledMessage,
            AddAccountSubmissionOutcome.Failed => FailedMessage,
            AddAccountSubmissionOutcome.NoEligibleTarget => NoProvidersMessage,
            _ => null,
        };
    }

    private static string? CombineFeedback(string? primary, string? secondary)
    {
        if (string.IsNullOrWhiteSpace(primary))
        {
            return string.IsNullOrWhiteSpace(secondary) ? null : secondary;
        }

        if (string.IsNullOrWhiteSpace(secondary))
        {
            return primary;
        }

        return $"{primary} {secondary}";
    }

    private void CloseWithoutCommit()
    {
        _availabilityRevision++;
        _editorEpoch++;
        _selected = null;
        _phase = AddAccountFlowPhase.Closed;
        _feedback = null;
        _claudeSetup = null;
        Emit();
    }

    private void Emit()
    {
        State = BuildState();
        _host.ApplyState(State);
    }

    private AddAccountFlowState BuildState() =>
        new(
            _phase,
            _availability,
            _selected,
            _editorEpoch,
            _feedback,
            _claudeSetup,
            _committedAccountId);
}
