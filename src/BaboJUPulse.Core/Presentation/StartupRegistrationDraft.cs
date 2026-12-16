using System.ComponentModel;
using BaboJUPulse.Core.Startup;

namespace BaboJUPulse.Core.Presentation;

public enum StartupDraftIntent
{
    None,
    Enable,
    Disable,
    Repair,
    RemoveStale,
}

public enum StartupConfirmationRequest
{
    Repair,
    RemoveStale,
}

public static class StartupConfirmationMessages
{
    public const string Repair =
        "Repair will replace the app-owned BaboJUPulse startup entry with the current executable path. Windows may still delay or disable startup apps. Continue?";

    public const string RemoveStale =
        "Remove will delete the app-owned BaboJUPulse startup entry that points to a different executable path. It will not remove another application's entry. Continue?";

    public static string For(StartupConfirmationRequest request) => request switch
    {
        StartupConfirmationRequest.Repair => Repair,
        StartupConfirmationRequest.RemoveStale => RemoveStale,
        _ => throw new ArgumentOutOfRangeException(nameof(request)),
    };
}

/// <summary>
/// The staged Start with Windows state. It records a sanitized observed registration
/// snapshot and a pending explicit intent; no registry write occurs until the caller
/// commits, confirms, and executes it against the exact original observation.
/// </summary>
public sealed class StartupRegistrationDraft : INotifyPropertyChanged
{
    private const string GeneralCaveat =
        "Launch BaboJUPulse automatically when this Windows user signs in. A registered entry does not guarantee launch: Windows or policy may delay or disable startup apps in Settings > Apps > Startup.";

    private readonly bool _canRegisterCurrentExecutable;
    private readonly string? _currentExecutableFailureMessage;
    private StartupRegistrationSnapshot _observedState;
    private bool _isToggleOn;
    private StartupDraftIntent _intent;

    public StartupRegistrationDraft(
        StartupRegistrationSnapshot observedState,
        bool canRegisterCurrentExecutable,
        string? currentExecutableFailureMessage = null)
    {
        ArgumentNullException.ThrowIfNull(observedState);

        _observedState = observedState;
        _canRegisterCurrentExecutable = canRegisterCurrentExecutable;
        _currentExecutableFailureMessage = currentExecutableFailureMessage;
        ResetToggleToObserved();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public StartupRegistrationSnapshot ObservedState => _observedState;

    public long Revision { get; private set; }

    public StartupRegistrationStatus Status => _observedState.Status;

    public bool CanRegisterCurrentExecutable => _canRegisterCurrentExecutable;

    public bool IsToggleOn => _isToggleOn;

    public bool IsToggleEnabled => Status switch
    {
        StartupRegistrationStatus.Absent => _canRegisterCurrentExecutable,
        StartupRegistrationStatus.Registered => true,
        StartupRegistrationStatus.Stale => true,
        _ => false,
    };

    public bool ShowRepairButton => Status == StartupRegistrationStatus.Stale && _isToggleOn;

    public bool CanRepair =>
        ShowRepairButton && _canRegisterCurrentExecutable;

    public bool IsRepairStaged => _intent == StartupDraftIntent.Repair;

    public bool ShowWarningIcon =>
        (Status == StartupRegistrationStatus.Stale && _isToggleOn) ||
        Status is StartupRegistrationStatus.Conflicting or StartupRegistrationStatus.Unavailable;

    public StartupDraftIntent Intent => _intent;

    public bool HasPendingIntent => _intent != StartupDraftIntent.None;

    public bool IsDirty => HasPendingIntent;

    public StartupRegistrationOperation? PendingOperation => _intent switch
    {
        StartupDraftIntent.Enable => StartupRegistrationOperation.Enable,
        StartupDraftIntent.Disable => StartupRegistrationOperation.Disable,
        StartupDraftIntent.Repair => StartupRegistrationOperation.Repair,
        StartupDraftIntent.RemoveStale => StartupRegistrationOperation.RemoveStale,
        _ => null,
    };

    public StartupConfirmationRequest? ConfirmationRequest => _intent switch
    {
        StartupDraftIntent.Repair => StartupConfirmationRequest.Repair,
        StartupDraftIntent.RemoveStale => StartupConfirmationRequest.RemoveStale,
        _ => null,
    };

    public string TooltipText => Status switch
    {
        StartupRegistrationStatus.Absent => _canRegisterCurrentExecutable
            ? $"{GeneralCaveat} Off by default; enabling writes only the current-user Run entry on Apply."
            : FailureMessage,
        StartupRegistrationStatus.Registered => $"{GeneralCaveat} Registered for this executable.",
        StartupRegistrationStatus.Stale when _isToggleOn => _canRegisterCurrentExecutable
            ? $"{GeneralCaveat} The app-owned entry points to a different BaboJUPulse executable path. Select Repair to use this executable, or turn off to remove the stale app-owned entry."
            : $"{FailureMessage} Turn off to remove the stale app-owned entry.",
        StartupRegistrationStatus.Stale =>
            "Removal of the stale app-owned BaboJUPulse startup entry is staged. Apply confirms before deleting it. Turning the toggle back on cancels removal without automatically repairing.",
        StartupRegistrationStatus.Conflicting => StartupRegistrationMessages.ConflictingEntry,
        StartupRegistrationStatus.Unavailable =>
            StartupRegistrationMessages.DescribeUnavailable(_observedState.Failure),
        _ => "Startup registration is unavailable.",
    };

    public string HelpText => TooltipText;

    public string WarningTooltip => Status switch
    {
        StartupRegistrationStatus.Stale when _isToggleOn => _canRegisterCurrentExecutable
            ? _intent == StartupDraftIntent.Repair
                ? "Repair is staged. Apply to confirm replacing the app-owned startup entry with the current executable."
                : "Startup registration needs repair. Select Repair to fix the app-owned startup entry for this Windows user."
            : FailureMessage,
        StartupRegistrationStatus.Conflicting => StartupRegistrationMessages.ConflictingEntry,
        StartupRegistrationStatus.Unavailable =>
            StartupRegistrationMessages.DescribeUnavailable(_observedState.Failure),
        _ => string.Empty,
    };

    public string RepairTooltip => !_canRegisterCurrentExecutable
        ? FailureMessage
        : _intent == StartupDraftIntent.Repair
            ? "Repair is staged. Apply to confirm."
            : "Repair the app-owned startup registration for this Windows user.";

    public string ExecutableFailureText => FailureMessage;

    public bool SetEnabled(bool enabled)
    {
        if (!IsToggleEnabled)
        {
            return false;
        }

        if (Status == StartupRegistrationStatus.Absent && enabled && !_canRegisterCurrentExecutable)
        {
            return false;
        }

        if (_isToggleOn == enabled)
        {
            return false;
        }

        _isToggleOn = enabled;
        _intent = Status switch
        {
            StartupRegistrationStatus.Absent => enabled
                ? StartupDraftIntent.Enable
                : StartupDraftIntent.None,
            StartupRegistrationStatus.Registered => enabled
                ? StartupDraftIntent.None
                : StartupDraftIntent.Disable,
            StartupRegistrationStatus.Stale => enabled
                ? StartupDraftIntent.None
                : StartupDraftIntent.RemoveStale,
            _ => _intent,
        };
        RaiseAll();
        return true;
    }

    public bool RequestRepair()
    {
        if (!CanRepair || _intent == StartupDraftIntent.Repair)
        {
            return false;
        }

        _intent = StartupDraftIntent.Repair;
        RaiseAll();
        return true;
    }

    public void ResetToDefaults()
    {
        if (Status is StartupRegistrationStatus.Conflicting or StartupRegistrationStatus.Unavailable)
        {
            return;
        }

        _isToggleOn = false;
        _intent = Status switch
        {
            StartupRegistrationStatus.Registered => StartupDraftIntent.Disable,
            StartupRegistrationStatus.Stale => StartupDraftIntent.RemoveStale,
            _ => StartupDraftIntent.None,
        };
        RaiseAll();
    }

    public void ResetToApplied()
    {
        ResetToggleToObserved();
        RaiseAll();
    }

    public void AcceptObserved(StartupRegistrationSnapshot observedState)
    {
        ArgumentNullException.ThrowIfNull(observedState);

        _observedState = observedState;
        ResetToggleToObserved();
        RaiseAll();
    }

    private void ResetToggleToObserved()
    {
        _intent = StartupDraftIntent.None;
        _isToggleOn = Status is StartupRegistrationStatus.Registered or StartupRegistrationStatus.Stale;
    }

    private string FailureMessage =>
        _currentExecutableFailureMessage ??
        StartupRegistrationMessages.DescribeCommandFailure(null);

    private void RaiseAll()
    {
        Revision++;
        Raise(nameof(ObservedState));
        Raise(nameof(Status));
        Raise(nameof(IsToggleOn));
        Raise(nameof(IsToggleEnabled));
        Raise(nameof(ShowRepairButton));
        Raise(nameof(CanRepair));
        Raise(nameof(IsRepairStaged));
        Raise(nameof(ShowWarningIcon));
        Raise(nameof(Intent));
        Raise(nameof(HasPendingIntent));
        Raise(nameof(IsDirty));
        Raise(nameof(PendingOperation));
        Raise(nameof(ConfirmationRequest));
        Raise(nameof(TooltipText));
        Raise(nameof(HelpText));
        Raise(nameof(WarningTooltip));
        Raise(nameof(RepairTooltip));
        Raise(nameof(ExecutableFailureText));
    }

    private void Raise(string propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
