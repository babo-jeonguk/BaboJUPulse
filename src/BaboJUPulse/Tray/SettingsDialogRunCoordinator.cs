using System.Windows;
using BaboJUPulse.Core.Notifications;
using BaboJUPulse.Core.Preferences;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Startup;

namespace BaboJUPulse.Tray;

/// <summary>
/// Runs one unified Settings dialog turn: session admission, snapshot refresh, dialog
/// presentation, preview callbacks, startup confirmation, and sequential Apply handling.
/// </summary>
internal sealed class SettingsDialogRunCoordinator
{
    private readonly TrayPopup _popup;
    private readonly TrayPopupViewModel _viewModel;
    private readonly DisplayPreferencesSessionController _displaySession;
    private readonly NotificationPreferencesSession _notificationSession;
    private readonly StartupRegistrationSession _startupSession;
    private readonly Func<CancellationToken, Task<AccountOrderSnapshot>> _loadAccountSnapshot;
    private readonly string? _currentExecutableFailureMessage;
    private readonly Action<Window> _attachDialogTheme;
    private readonly SettingsCoordinatorContext _context;
    private readonly SettingsInitialLoadCoordinator _initialLoad;
    private readonly CoordinatorWorkGate _workGate;
    private readonly SettingsApplyCoordinator _applyCoordinator;
    private readonly object _gate = new();
    private SettingsDialog? _activeDialog;
    private SettingsDraft? _activeDraft;
    private SettingsDiscardPromptHost? _activePromptHost;
    private bool _applyActive;

    internal SettingsDialogRunCoordinator(
        SettingsCoordinatorContext context,
        SettingsInitialLoadCoordinator initialLoad,
        CoordinatorWorkGate workGate)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(initialLoad);
        ArgumentNullException.ThrowIfNull(workGate);

        _popup = context.Popup;
        _viewModel = context.ViewModel;
        _displaySession = context.DisplaySession;
        _notificationSession = context.NotificationSession;
        _startupSession = context.StartupSession;
        _loadAccountSnapshot = context.LoadAccountSnapshot;
        _currentExecutableFailureMessage = context.CurrentExecutableFailureMessage;
        _attachDialogTheme = context.AttachDialogTheme;
        _context = context;
        _initialLoad = initialLoad;
        _workGate = workGate;
        _applyCoordinator = new SettingsApplyCoordinator(
            _displaySession,
            _notificationSession,
            _startupSession,
            _loadAccountSnapshot,
            _initialLoad.PublishAccountOrder,
            _initialLoad.PublishNotificationPreferences,
            ConfirmStartupChange);
    }

    internal async Task RunAsync(CancellationToken cancellationToken)
    {
        if (!CanContinue(cancellationToken))
        {
            return;
        }

        if (!await _displaySession.TryBeginSettingsAsync(cancellationToken).ConfigureAwait(true))
        {
            return;
        }

        try
        {
            if (!CanContinue(cancellationToken))
            {
                return;
            }

            if (!await _notificationSession.TryBeginSettingsAsync(cancellationToken).ConfigureAwait(true))
            {
                return;
            }

            try
            {
                if (!CanContinue(cancellationToken))
                {
                    return;
                }

                if (!_startupSession.TryBeginSettings())
                {
                    return;
                }

                try
                {
                    await ShowDialogAsync(cancellationToken).ConfigureAwait(true);
                }
                finally
                {
                    _startupSession.EndSettings();
                }
            }
            finally
            {
                _notificationSession.EndSettings();
            }
        }
        finally
        {
            _displaySession.EndSettings();
        }
    }

    internal void FocusActiveDialog()
    {
        SettingsDialog? dialog;
        SettingsDiscardPromptHost? promptHost;
        lock (_gate)
        {
            dialog = _activeDialog;
            promptHost = _activePromptHost;
        }

        if (promptHost is not null && promptHost.FocusActivePrompt())
        {
            return;
        }

        SettingsDialogWindowInput.Focus(dialog);
    }

    internal void CloseActiveDialogForShutdown()
    {
        var dialog = GetActiveDialog();
        SettingsDialogWindowInput.CloseOnDispatcher(
            _popup,
            dialog,
            CloseDialogForShutdown);
    }

    private async Task<SettingsDraft?> BuildDraftAsync(CancellationToken cancellationToken)
    {
        var (accountSnapshot, accountContinue) =
            await LoadAccountSnapshotForDialogAsync(cancellationToken).ConfigureAwait(true);
        if (!accountContinue)
        {
            return null;
        }

        var (startupState, startupContinue) =
            await LoadStartupForDialogAsync(cancellationToken).ConfigureAwait(true);
        if (!startupContinue || startupState is null)
        {
            return null;
        }

        var recovery = _initialLoad.CaptureRecoveryState();
        return new SettingsDraft(
            _displaySession.Applied,
            accountSnapshot,
            _notificationSession.Applied,
            startupState,
            _currentExecutableFailureMessage is null,
            _currentExecutableFailureMessage,
            recovery.DisplayRecoveryPending,
            recovery.NotificationRecoveryPending,
            recovery.DisplayRecoveryMessage,
            recovery.NotificationRecoveryMessage);
    }

    private async Task ShowDialogAsync(CancellationToken cancellationToken)
    {
        var draft = await BuildDraftAsync(cancellationToken).ConfigureAwait(true);
        if (draft is null)
        {
            return;
        }

        var promptHost = new SettingsDiscardPromptHost(
            _attachDialogTheme,
            () => _workGate.IsStopping);
        var dialog = new SettingsDialog(
            draft,
            PreviewAccountOrder,
            promptHost)
        {
            Owner = _popup,
        };
        dialog.ApplyRequested += OnApplyRequested;
        _attachDialogTheme(dialog);
        lock (_gate)
        {
            if (_workGate.IsStopping)
            {
                dialog.ApplyRequested -= OnApplyRequested;
                return;
            }

            _activeDialog = dialog;
            _activeDraft = draft;
            _activePromptHost = promptHost;
        }

        try
        {
            if (!CanContinue(cancellationToken))
            {
                return;
            }

            _ = dialog.ShowDialog();
        }
        finally
        {
            dialog.ApplyRequested -= OnApplyRequested;
            lock (_gate)
            {
                if (ReferenceEquals(_activeDialog, dialog))
                {
                    _activeDialog = null;
                    _activeDraft = null;
                    _activePromptHost = null;
                }
            }

            if (!_workGate.IsStopping)
            {
                _viewModel.AccountList.ClearAccountOrderPreview();
            }
        }
    }

    private async Task<(AccountOrderSnapshot? Snapshot, bool Continue)>
        LoadAccountSnapshotForDialogAsync(CancellationToken cancellationToken)
    {
        try
        {
            var snapshot = await _loadAccountSnapshot(cancellationToken).ConfigureAwait(true);
            return (snapshot, CanContinue(cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return (null, false);
        }
        catch (Exception exception) when (TrayFailure.IsExpectedStorageFailure(exception))
        {
            if (!CanContinue(cancellationToken))
            {
                return (null, false);
            }

            _viewModel.ShowQuotaNotice(
                "Configured accounts could not be read for the settings order list.");
            return (null, true);
        }
    }

    private async Task<(StartupRegistrationSnapshot? State, bool Continue)>
        LoadStartupForDialogAsync(CancellationToken cancellationToken)
    {
        try
        {
            var state = await _startupSession.ReadAsync(cancellationToken).ConfigureAwait(true);
            return (state, CanContinue(cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return (null, false);
        }
        catch (Exception exception) when (TrayFailure.IsExpectedStorageFailure(exception))
        {
            if (!CanContinue(cancellationToken))
            {
                return (null, false);
            }

            return (TrayFailure.UnavailableStartupState(), true);
        }
    }

    private async void OnApplyRequested(object? sender, EventArgs e)
    {
        SettingsDialog? dialog;
        SettingsDraft? draft;
        lock (_gate)
        {
            if (_workGate.IsStopping ||
                _applyActive ||
                _activeDialog is null ||
                _activeDraft is null ||
                !ReferenceEquals(sender, _activeDialog))
            {
                return;
            }

            draft = _activeDraft;
            if (!draft.CanApply)
            {
                return;
            }

            dialog = _activeDialog;
            _applyActive = true;
        }

        if (!_workGate.TryEnter())
        {
            lock (_gate)
            {
                _applyActive = false;
            }

            return;
        }

        var busy = false;
        string? announcement = null;
        try
        {
            if (_workGate.IsStopping || !dialog.TryBeginBusy())
            {
                return;
            }

            busy = true;
            var result = await _applyCoordinator
                .ApplyAsync(draft, _workGate.Token)
                .ConfigureAwait(true);
            if (!_workGate.IsStopping && IsActiveDialog(dialog))
            {
                if (!result.AccountApplied)
                {
                    _viewModel.AccountList.ClearAccountOrderPreview();
                }

                announcement = result.Announcement;
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            lock (_gate)
            {
                _applyActive = false;
            }

            _workGate.Exit();
            if (busy && !_workGate.IsStopping && IsActiveDialog(dialog))
            {
                dialog.EndBusy(announcement);
            }
        }
    }

    private void PreviewAccountOrder(IReadOnlyList<Guid> accountOrder)
    {
        if (!_workGate.IsStopping)
        {
            _viewModel.AccountList.PreviewAccountOrder(accountOrder);
        }
    }

    private bool ConfirmStartupChange(StartupConfirmationRequest request)
    {
        SettingsDialog? dialog;
        lock (_gate)
        {
            dialog = _activeDialog;
        }

        var confirmed = _context.ConfirmStartupChange(dialog, _popup, request);
        return confirmed && !_workGate.IsStopping;
    }

    private void CloseDialogForShutdown(SettingsDialog dialog)
    {
        _viewModel.AccountList.ClearAccountOrderPreview();
        dialog.CloseForShutdown();
    }

    private SettingsDialog? GetActiveDialog()
    {
        lock (_gate)
        {
            return _activeDialog;
        }
    }

    private bool IsActiveDialog(SettingsDialog dialog)
    {
        lock (_gate)
        {
            return ReferenceEquals(_activeDialog, dialog);
        }
    }

    private bool CanContinue(CancellationToken cancellationToken) =>
        !_workGate.IsStopping &&
        !cancellationToken.IsCancellationRequested &&
        _displaySession.IsAccepting &&
        _notificationSession.IsAccepting &&
        _startupSession.IsAccepting;
}
