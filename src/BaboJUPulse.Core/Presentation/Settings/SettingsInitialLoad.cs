using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Core.SharedDomain.Notifications;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

namespace BaboJUPulse.Core.Presentation.Settings;

internal sealed record SettingsRecoveryState(
    bool DisplayRecoveryPending,
    string? DisplayRecoveryMessage,
    bool NotificationRecoveryPending,
    string? NotificationRecoveryMessage);

/// <summary>
/// Shares the display and notification initial loads and their one-time UI publication.
/// Invalid or unsupported documents keep their recovery flag and original bytes until an
/// explicit successful Apply changes them.
/// </summary>
internal sealed class SettingsInitialLoad
{
    private readonly AccountListViewModel _accountList;
    private readonly Action<string?> _showPreferencesNotice;
    private readonly DisplayPreferencesSessionController _displaySession;
    private readonly NotificationPreferencesSession _notificationSession;
    private readonly Action<NotificationPreferences> _notificationPreferencesApplied;
    private readonly Action<string> _showMessage;
    private readonly CoordinatorWorkGate _workGate;
    private readonly object _gate = new();
    private Task? _loadTask;
    private bool _displayRecoveryPending;
    private string? _displayRecoveryMessage;
    private bool _notificationRecoveryPending;
    private string? _notificationRecoveryMessage;

    internal SettingsInitialLoad(
        SettingsCoordinatorContext context,
        CoordinatorWorkGate workGate)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(workGate);

        _accountList = context.AccountList;
        _showPreferencesNotice = context.ShowPreferencesNotice;
        _displaySession = context.Sessions.Display;
        _notificationSession = context.Sessions.Notifications;
        _notificationPreferencesApplied = context.NotificationPreferencesApplied;
        _showMessage = context.ShowMessage;
        _workGate = workGate;
    }

    internal async Task EnsureLoadedAsync(CancellationToken cancellationToken)
    {
        Task load;
        lock (_gate)
        {
            if (_workGate.IsStopping)
            {
                throw new OperationCanceledException("Settings have stopped.");
            }

            if (_loadTask is null || _loadTask.IsCanceled || _loadTask.IsFaulted)
            {
                _loadTask = LoadCoreAsync(cancellationToken);
            }

            load = _loadTask;
        }

        var completed = false;
        try
        {
            await load.ConfigureAwait(true);
            completed = true;
        }
        finally
        {
            if (!completed)
            {
                EvictFailedLoad(load);
            }
        }
    }

    private void EvictFailedLoad(Task load)
    {
        lock (_gate)
        {
            if (ReferenceEquals(_loadTask, load) && !_workGate.IsStopping)
            {
                _loadTask = null;
            }
        }
    }

    internal SettingsRecoveryState CaptureRecoveryState()
    {
        lock (_gate)
        {
            return new SettingsRecoveryState(
                _displayRecoveryPending,
                _displayRecoveryMessage,
                _notificationRecoveryPending,
                _notificationRecoveryMessage);
        }
    }

    internal void PublishAccountOrder(IReadOnlyList<Guid> accountOrder)
    {
        ArgumentNullException.ThrowIfNull(accountOrder);
        lock (_gate)
        {
            _displayRecoveryPending = false;
            _displayRecoveryMessage = null;
        }

        _accountList.ApplyAccountOrder(accountOrder);
        _showPreferencesNotice(null);
    }

    internal void PublishNotificationPreferences(NotificationPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        lock (_gate)
        {
            _notificationRecoveryPending = false;
            _notificationRecoveryMessage = null;
        }

        _notificationPreferencesApplied(preferences);
    }

    private async Task LoadCoreAsync(CancellationToken cancellationToken)
    {
        await LoadDisplayAsync(cancellationToken).ConfigureAwait(true);
        await LoadNotificationsAsync(cancellationToken).ConfigureAwait(true);
    }

    private async Task LoadDisplayAsync(CancellationToken cancellationToken)
    {
        DisplayPreferencesLoadResult load;
        try
        {
            load = await _displaySession.LoadAsync(cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (SettingsFailure.IsExpectedStorageFailure(exception))
        {
            load = new DisplayPreferencesLoadResult(
                DisplayPreferences.Default,
                DisplayPreferencesLoadStatus.Invalid);
        }

        if (!_displaySession.IsAccepting || _workGate.IsStopping)
        {
            return;
        }

        _accountList.ApplyAccountOrder(load.Preferences.AccountOrder);
        _showPreferencesNotice(load.RecoveryMessage);
        lock (_gate)
        {
            _displayRecoveryPending = load.RequiresRecovery;
            _displayRecoveryMessage = load.RecoveryMessage;
        }
    }

    private async Task LoadNotificationsAsync(CancellationToken cancellationToken)
    {
        NotificationPreferencesLoadResult load;
        try
        {
            load = await _notificationSession.LoadAsync(cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (SettingsFailure.IsExpectedStorageFailure(exception))
        {
            load = new NotificationPreferencesLoadResult(
                NotificationPreferences.Default,
                NotificationPreferencesLoadStatus.Invalid);
        }

        if (!_notificationSession.IsAccepting || _workGate.IsStopping)
        {
            return;
        }

        _notificationPreferencesApplied(load.Preferences);
        lock (_gate)
        {
            _notificationRecoveryPending = !string.IsNullOrWhiteSpace(load.RecoveryMessage);
            _notificationRecoveryMessage = load.RecoveryMessage;
        }

        if (!string.IsNullOrWhiteSpace(load.RecoveryMessage))
        {
            _showMessage(load.RecoveryMessage);
        }
    }
}
