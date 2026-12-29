using System.Collections.ObjectModel;
using System.ComponentModel;
using BaboJUPulse.Core.SharedDomain.Notifications;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;
using BaboJUPulse.Core.SharedDomain.Startup;

namespace BaboJUPulse.Core.Presentation.Settings;

public enum SettingsSection
{
    Account,
    Notifications,
    Startup,
}

/// <summary>
/// The single staged draft behind the unified Settings window. It composes the
/// account-order, notification, and startup drafts, tracks dirty/valid state and
/// per-section errors, and resets or reverts each section without touching durable state.
/// </summary>
public sealed class SettingsDraft : INotifyPropertyChanged
{
    private readonly DisplayPreferencesDraft _accountDraft;
    private readonly List<AccountOrderEntry> _accountSnapshotAccounts;
    private DisplayPreferences _appliedDisplay;
    private NotificationPreferences _appliedNotifications;
    private bool _displayRecoveryPending;
    private string? _displayRecoveryMessage;
    private string? _notificationRecoveryMessage;
    private string? _accountSectionError;
    private string? _notificationSectionError;
    private string? _startupSectionError;
    private long _startupErrorRevision = -1;
    private StartupDraftIntent _startupErrorIntent;

    public SettingsDraft(
        DisplayPreferences appliedDisplay,
        AccountOrderSnapshot? accountSnapshot,
        NotificationPreferences appliedNotifications,
        StartupRegistrationSnapshot startupState,
        bool canRegisterCurrentExecutable,
        string? currentExecutableFailureMessage = null,
        bool displayRecoveryPending = false,
        bool notificationRecoveryPending = false,
        string? displayRecoveryMessage = null,
        string? notificationRecoveryMessage = null)
    {
        ArgumentNullException.ThrowIfNull(appliedDisplay);
        ArgumentNullException.ThrowIfNull(appliedNotifications);
        ArgumentNullException.ThrowIfNull(startupState);

        _appliedDisplay = appliedDisplay;
        _appliedNotifications = appliedNotifications;
        AccountSectionAvailable = accountSnapshot is not null;
        _accountSnapshotAccounts = accountSnapshot is null
            ? []
            : [.. accountSnapshot.Accounts];
        _accountDraft = new DisplayPreferencesDraft(appliedDisplay, _accountSnapshotAccounts);
        Notifications = new NotificationPreferencesDraft(appliedNotifications, notificationRecoveryPending);
        Startup = new StartupRegistrationDraft(
            startupState,
            canRegisterCurrentExecutable,
            currentExecutableFailureMessage);
        _displayRecoveryPending = displayRecoveryPending;
        _displayRecoveryMessage = displayRecoveryMessage;
        _notificationRecoveryMessage = notificationRecoveryMessage;
        Notifications.PropertyChanged += OnChildPropertyChanged;
        Startup.PropertyChanged += OnChildPropertyChanged;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool AccountSectionAvailable { get; }

    public DisplayPreferencesDraft AccountDraft => _accountDraft;

    public ObservableCollection<AccountOrderEntry> AccountOrder => _accountDraft.AccountOrder;

    public IReadOnlyList<Guid> AccountOrderIds => _accountDraft.AccountOrderIds;

    public bool AccountResetRequested => _accountDraft.ResetRequested;

    public NotificationPreferencesDraft Notifications { get; }

    public StartupRegistrationDraft Startup { get; }

    public bool DisplayRecoveryPending => _displayRecoveryPending;

    public bool NotificationRecoveryPending => Notifications.RecoveryPending;

    public string? DisplayRecoveryMessage =>
        _displayRecoveryPending ? _displayRecoveryMessage : null;

    public string? NotificationRecoveryMessage =>
        Notifications.RecoveryPending ? _notificationRecoveryMessage : null;

    public bool IsAccountSectionPending =>
        AccountSectionAvailable && _accountDraft.IsDirty;

    public bool IsNotificationSectionPending => Notifications.IsDirty;

    public bool IsStartupSectionPending => Startup.HasPendingIntent;

    public bool HasPendingChanges =>
        IsAccountSectionPending ||
        IsNotificationSectionPending ||
        IsStartupSectionPending;

    public bool IsDirty => HasPendingChanges;

    public bool IsValid => Notifications.IsValid;

    public bool CanApply => IsDirty && IsValid;

    public string ApplyTooltip => !IsValid
        ? "Fix invalid thresholds to apply."
        : !IsDirty
            ? "No changes to apply."
            : "Apply changes.";

    public string? AccountSectionError => _accountSectionError;

    public string? NotificationSectionError => _notificationSectionError;

    public string? StartupSectionError => _startupSectionError;

    public bool HasAccountSectionError => !string.IsNullOrEmpty(_accountSectionError);

    public bool HasNotificationSectionError => !string.IsNullOrEmpty(_notificationSectionError);

    public bool HasStartupSectionError => !string.IsNullOrEmpty(_startupSectionError);

    public bool HasStartupStatus => StartupStatusText.Length > 0;

    public string StartupStatusText
    {
        get
        {
            if (IsStartupErrorCurrent)
            {
                return Startup.IsRepairStaged
                    ? "Repair not applied"
                    : "Check startup setting";
            }

            if (Startup.HasPendingIntent)
            {
                return string.Empty;
            }

            return HasStartupSectionError ? "Check startup setting" : string.Empty;
        }
    }

    private bool IsStartupErrorCurrent =>
        HasStartupSectionError &&
        Startup.Revision == _startupErrorRevision &&
        Startup.Intent == _startupErrorIntent;

    public string AccountSectionHelpText => AccountSectionAvailable
        ? "Account order applies to the Tray Popup only; it does not change monitoring, quota access, or reset behavior."
        : "Configured accounts could not be read for the account order. Other settings can still be applied.";

    private readonly string _accountOrderHelpText =
        "Drag a grip, use the arrow buttons, or press Alt+Up or Alt+Down on a focused row. Changes apply with Apply. Account order uses only the local account identifier.";

    public string AccountOrderHelpText => _accountOrderHelpText;

    public NotificationThresholdDraft this[NotificationThresholdKind kind] =>
        Notifications[kind];

    public bool MoveAccount(Guid accountId, int slot)
    {
        if (!AccountSectionAvailable || !_accountDraft.MoveAccount(accountId, slot))
        {
            return false;
        }

        ClearSectionError(SettingsSection.Account);
        RaiseDerived();
        return true;
    }

    public bool MoveAccountUp(Guid accountId)
    {
        if (!AccountSectionAvailable || !_accountDraft.MoveAccountUp(accountId))
        {
            return false;
        }

        ClearSectionError(SettingsSection.Account);
        RaiseDerived();
        return true;
    }

    public bool MoveAccountDown(Guid accountId)
    {
        if (!AccountSectionAvailable || !_accountDraft.MoveAccountDown(accountId))
        {
            return false;
        }

        ClearSectionError(SettingsSection.Account);
        RaiseDerived();
        return true;
    }

    public void ResetToDefaults()
    {
        if (AccountSectionAvailable)
        {
            _accountDraft.ResetToDefaults(_accountSnapshotAccounts);
        }

        Notifications.ResetToDefaults();
        Startup.ResetToDefaults();
        ClearSectionErrors();
        RaiseDerived();
    }

    public void RevertToApplied()
    {
        if (AccountSectionAvailable)
        {
            _accountDraft.ResetToApplied(_appliedDisplay, _accountSnapshotAccounts);
        }

        Notifications.ResetToApplied(_appliedNotifications);
        Startup.ResetToApplied();
        ClearSectionErrors();
        RaiseDerived();
    }

    public void AcceptDisplayApplied(
        DisplayPreferences preferences,
        IReadOnlyList<Guid> accountOrder,
        AccountOrderSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentNullException.ThrowIfNull(accountOrder);
        ArgumentNullException.ThrowIfNull(snapshot);

        _appliedDisplay = preferences;
        _accountSnapshotAccounts.Clear();
        _accountSnapshotAccounts.AddRange(snapshot.Accounts);
        _accountDraft.AcceptApplied(preferences, accountOrder, snapshot.Accounts);
        _displayRecoveryPending = false;
        _displayRecoveryMessage = null;
        ClearSectionError(SettingsSection.Account);
        RaiseDerived();
    }

    public void AcceptNotificationApplied(NotificationPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);

        _appliedNotifications = preferences;
        Notifications.AcceptApplied(preferences);
        _notificationRecoveryMessage = null;
        ClearSectionError(SettingsSection.Notifications);
        RaiseDerived();
    }

    public void AcceptStartupApplied(StartupRegistrationSnapshot observedState)
    {
        ArgumentNullException.ThrowIfNull(observedState);

        Startup.AcceptObserved(observedState);
        ClearSectionError(SettingsSection.Startup);
        RaiseDerived();
    }

    public void SetSectionError(SettingsSection section, string? message)
    {
        switch (section)
        {
            case SettingsSection.Account:
                if (string.Equals(_accountSectionError, message, StringComparison.Ordinal))
                {
                    return;
                }

                _accountSectionError = message;
                Raise(nameof(AccountSectionError));
                Raise(nameof(HasAccountSectionError));
                break;
            case SettingsSection.Notifications:
                if (string.Equals(_notificationSectionError, message, StringComparison.Ordinal))
                {
                    return;
                }

                _notificationSectionError = message;
                Raise(nameof(NotificationSectionError));
                Raise(nameof(HasNotificationSectionError));
                break;
            case SettingsSection.Startup:
                var hasError = !string.IsNullOrEmpty(message);
                var messageSame = string.Equals(_startupSectionError, message, StringComparison.Ordinal);
                var attemptChanged = hasError &&
                    (Startup.Revision != _startupErrorRevision || Startup.Intent != _startupErrorIntent);
                if (messageSame && !attemptChanged)
                {
                    return;
                }

                var previousStatus = StartupStatusText;
                _startupSectionError = message;
                _startupErrorRevision = hasError ? Startup.Revision : -1;
                _startupErrorIntent = hasError ? Startup.Intent : StartupDraftIntent.None;
                if (!messageSame)
                {
                    Raise(nameof(StartupSectionError));
                    Raise(nameof(HasStartupSectionError));
                }

                if (!messageSame ||
                    !string.Equals(previousStatus, StartupStatusText, StringComparison.Ordinal))
                {
                    Raise(nameof(HasStartupStatus));
                    Raise(nameof(StartupStatusText));
                }

                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(section));
        }
    }

    public void ClearSectionError(SettingsSection section) => SetSectionError(section, null);

    public void ClearSectionErrors()
    {
        SetSectionError(SettingsSection.Account, null);
        SetSectionError(SettingsSection.Notifications, null);
        SetSectionError(SettingsSection.Startup, null);
    }

    private void OnChildPropertyChanged(object? sender, PropertyChangedEventArgs e) => RaiseDerived();

    private void RaiseDerived()
    {
        Raise(nameof(IsAccountSectionPending));
        Raise(nameof(IsNotificationSectionPending));
        Raise(nameof(IsStartupSectionPending));
        Raise(nameof(HasPendingChanges));
        Raise(nameof(IsDirty));
        Raise(nameof(IsValid));
        Raise(nameof(CanApply));
        Raise(nameof(ApplyTooltip));
        Raise(nameof(AccountResetRequested));
        Raise(nameof(HasStartupStatus));
        Raise(nameof(StartupStatusText));
        Raise(nameof(DisplayRecoveryPending));
        Raise(nameof(DisplayRecoveryMessage));
        Raise(nameof(NotificationRecoveryPending));
        Raise(nameof(NotificationRecoveryMessage));
    }

    private void Raise(string propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
