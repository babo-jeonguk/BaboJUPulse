using BaboJUPulse.Core.Presentation.Popup;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;
using BaboJUPulse.Core.SharedDomain.Startup;

namespace BaboJUPulse.Core.Presentation.Settings;

/// <summary>
/// Runs one Settings window turn: session admission, snapshot refresh, window
/// presentation, preview callbacks, startup confirmation, and sequential Apply handling.
/// </summary>
internal sealed class SettingsWindowPresenter
{
    private readonly TrayPopupViewModel _viewModel;
    private readonly SettingsWindowSessions _sessions;
    private readonly Func<CancellationToken, Task<AccountOrderSnapshot>> _loadAccountSnapshot;
    private readonly string? _currentExecutableFailureMessage;
    private readonly ISettingsWindowHost _windows;
    private readonly SettingsInitialLoad _initialLoad;
    private readonly CoordinatorWorkGate _workGate;
    private readonly SettingsApplyCoordinator _applyCoordinator;
    private readonly SettingsAccountOrderPreview _preview;
    private readonly object _gate = new();
    private ISettingsWindow? _activeWindow;
    private SettingsDraft? _activeDraft;
    private bool _applyActive;

    internal SettingsWindowPresenter(
        SettingsCoordinatorContext context,
        SettingsInitialLoad initialLoad,
        CoordinatorWorkGate workGate)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(initialLoad);
        ArgumentNullException.ThrowIfNull(workGate);

        _viewModel = context.ViewModel;
        _sessions = context.Sessions;
        _loadAccountSnapshot = context.LoadAccountSnapshot;
        _currentExecutableFailureMessage = context.CurrentExecutableFailureMessage;
        _windows = context.Windows;
        _initialLoad = initialLoad;
        _workGate = workGate;
        _applyCoordinator = CreateApplyCoordinator();
        _preview = new SettingsAccountOrderPreview(
            context.ViewModel.AccountList,
            () => _workGate.IsStopping);
    }

    internal Task RunAsync(CancellationToken cancellationToken) =>
        _sessions.RunIfAdmittedAsync(
            () => _workGate.IsStopping,
            ShowWindowAsync,
            cancellationToken);

    internal void FocusActiveWindow() => GetActiveWindow()?.Focus();

    internal void CloseActiveWindowForShutdown()
    {
        if (GetActiveWindow() is not { } window)
        {
            return;
        }

        _windows.RunOnWindowThread(() =>
        {
            _preview.EndDialog(forShutdown: true);
            window.CloseForShutdown();
        });
    }

    private SettingsApplyCoordinator CreateApplyCoordinator() =>
        new(
            _sessions.Display,
            _sessions.Notifications,
            _sessions.Startup,
            _loadAccountSnapshot,
            _initialLoad.PublishAccountOrder,
            _initialLoad.PublishNotificationPreferences,
            ConfirmStartupChange);

    private async Task<SettingsDraft?> BuildDraftAsync(CancellationToken cancellationToken)
    {
        var (accountSnapshot, accountContinue) =
            await LoadAccountSnapshotForWindowAsync(cancellationToken).ConfigureAwait(true);
        if (!accountContinue)
        {
            return null;
        }

        var (startupState, startupContinue) =
            await LoadStartupForWindowAsync(cancellationToken).ConfigureAwait(true);
        if (!startupContinue || startupState is null)
        {
            return null;
        }

        var recovery = _initialLoad.CaptureRecoveryState();
        return new SettingsDraft(
            _sessions.Display.Applied,
            accountSnapshot,
            _sessions.Notifications.Applied,
            startupState,
            _currentExecutableFailureMessage is null,
            _currentExecutableFailureMessage,
            recovery.DisplayRecoveryPending,
            recovery.NotificationRecoveryPending,
            recovery.DisplayRecoveryMessage,
            recovery.NotificationRecoveryMessage);
    }

    private async Task ShowWindowAsync(CancellationToken cancellationToken)
    {
        var draft = await BuildDraftAsync(cancellationToken).ConfigureAwait(true);
        if (draft is null)
        {
            return;
        }

        var activated = false;
        try
        {
            _windows.Show(
                draft,
                new SettingsWindowActions(
                    _preview.Show,
                    () => ApplyAsync(draft),
                    () => _workGate.IsStopping),
                window =>
                {
                    activated = TryActivate(window, draft);
                    return activated && CanContinue(cancellationToken);
                });
        }
        finally
        {
            if (activated)
            {
                Deactivate(draft);
                _preview.EndDialog(forShutdown: false);
            }
        }
    }

    private bool TryActivate(ISettingsWindow window, SettingsDraft draft)
    {
        lock (_gate)
        {
            if (_workGate.IsStopping)
            {
                return false;
            }

            _activeWindow = window;
            _activeDraft = draft;
            return true;
        }
    }

    private void Deactivate(SettingsDraft draft)
    {
        lock (_gate)
        {
            if (ReferenceEquals(_activeDraft, draft))
            {
                _activeWindow = null;
                _activeDraft = null;
            }
        }
    }

    private async Task<(AccountOrderSnapshot? Snapshot, bool Continue)>
        LoadAccountSnapshotForWindowAsync(CancellationToken cancellationToken)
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
        catch (Exception exception) when (SettingsFailure.IsExpectedStorageFailure(exception))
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
        LoadStartupForWindowAsync(CancellationToken cancellationToken)
    {
        try
        {
            var state = await _sessions.Startup.ReadAsync(cancellationToken).ConfigureAwait(true);
            return (state, CanContinue(cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return (null, false);
        }
        catch (Exception exception) when (SettingsFailure.IsExpectedStorageFailure(exception))
        {
            if (!CanContinue(cancellationToken))
            {
                return (null, false);
            }

            return (
                new StartupRegistrationSnapshot(
                    StartupRegistrationStatus.Unavailable,
                    Failure: StartupRegistrationFailure.StorageFailure),
                true);
        }
    }

    private async Task ApplyAsync(SettingsDraft draft)
    {
        ISettingsWindow window;
        lock (_gate)
        {
            if (_workGate.IsStopping ||
                _applyActive ||
                _activeWindow is null ||
                !ReferenceEquals(_activeDraft, draft) ||
                !draft.CanApply)
            {
                return;
            }

            window = _activeWindow;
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
            if (_workGate.IsStopping || !window.TryBeginBusy())
            {
                return;
            }

            busy = true;
            var result = await _applyCoordinator
                .ApplyAsync(draft, _workGate.Token)
                .ConfigureAwait(true);
            announcement = _preview.CompleteApply(result, () => IsActiveWindow(window));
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
            if (busy && !_workGate.IsStopping && IsActiveWindow(window))
            {
                window.EndBusy(announcement);
            }
        }
    }

    private bool ConfirmStartupChange(StartupConfirmationRequest request)
    {
        var confirmed = GetActiveWindow() is { } window
            ? window.ConfirmStartupChange(request)
            : _windows.ConfirmStartupChange(request);
        return confirmed && !_workGate.IsStopping;
    }

    private ISettingsWindow? GetActiveWindow()
    {
        lock (_gate)
        {
            return _activeWindow;
        }
    }

    private bool IsActiveWindow(ISettingsWindow window)
    {
        lock (_gate)
        {
            return ReferenceEquals(_activeWindow, window);
        }
    }

    private bool CanContinue(CancellationToken cancellationToken) =>
        _sessions.CanContinue(_workGate.IsStopping, cancellationToken);
}
