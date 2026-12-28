using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using BaboJUPulse.Core.Presentation.Settings;
using BaboJUPulse.Tray.SharedUi;

namespace BaboJUPulse.Tray.Settings;

internal sealed class SettingsDialogView
{
    private readonly SettingsDialog _dialog;
    private readonly SettingsDialogCloseController _close;
    private readonly SettingsAccountOrderController _account;
    private readonly SettingsDialogThresholdController _thresholds;
    private readonly SettingsDialogLayoutController _layout;
    private readonly SettingsDialogToggleController _toggles;
    private bool _initializing = true;
    private bool _busy;

    internal SettingsDialogView(
        SettingsDialog dialog,
        SettingsDraft draft,
        Action<IReadOnlyList<Guid>> previewAccountOrder,
        SettingsDiscardPromptHost promptHost)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(previewAccountOrder);
        ArgumentNullException.ThrowIfNull(promptHost);

        _dialog = dialog;
        _close = new SettingsDialogCloseController(
            dialog,
            draft,
            promptHost,
            () => _busy);
        _thresholds = new SettingsDialogThresholdController(
            dialog,
            draft,
            () => _close.IsWindowDismissalPending);
        _account = new SettingsAccountOrderController(
            dialog,
            draft,
            previewAccountOrder,
            Announce,
            ScheduleInput);
        _layout = new SettingsDialogLayoutController(dialog);
        _toggles = new SettingsDialogToggleController(dialog, draft, Announce);
        _ = new SettingsDialogActionController(
            dialog,
            draft,
            _account,
            _thresholds,
            previewAccountOrder,
            Announce);
        SettingsDialogWindowInput.Attach(dialog, _account, _thresholds, () => _busy);
        AttachWindow(dialog);
        draft.AccountOrder.CollectionChanged += (_, _) =>
        {
            if (!_initializing)
            {
                _account.ScheduleUpdate();
            }
        };
    }

    internal bool TryBeginBusy()
    {
        if (_busy || !_close.CanBeginBusy)
        {
            return false;
        }

        _close.CaptureApplyFocus();
        _busy = true;
        _account.IsBusy = true;
        _account.ResetDrag();
        _ = _thresholds.CancelActivePointerGesture();
        _dialog.RootGrid.IsEnabled = false;
        return true;
    }

    internal void EndBusy(string? announcement)
    {
        if (!_busy)
        {
            return;
        }

        _busy = false;
        _account.IsBusy = false;
        _dialog.RootGrid.IsEnabled = true;
        _account.UpdateRows();
        _close.RestoreFocusAfterBusy();
        Announce(announcement);
    }

    internal void RequestExplicitCancel() => _close.RequestExplicitCancel();

    internal void CloseForShutdown()
    {
        _account.ResetDrag();
        _ = _thresholds.CancelActivePointerGesture();
        _close.BeginShutdown();
    }

    internal void Announce(string? message) =>
        DialogAnnouncer.Announce(_dialog.LiveRegion, message);

    private void AttachWindow(SettingsDialog dialog)
    {
        dialog.Loaded += OnLoaded;
        dialog.SizeChanged += OnWindowSizeChanged;
        dialog.Closing += OnClosing;
        dialog.Closed += OnClosed;
        dialog.DpiChanged += OnDpiChanged;
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        _initializing = false;
        _thresholds.IsInitializing = false;
        if (_close.CompleteDeferredClose())
        {
            return;
        }

        _layout.Update(_dialog.ActualWidth, _dialog.Width);
        _account.UpdateRows();
        _ = _dialog.Dispatcher.InvokeAsync(
            new Action(ClampWindowHeightToWorkArea),
            DispatcherPriority.Loaded);
        DialogFocusCues.SuppressForProgrammaticFocus(_dialog);
        if (!_account.FocusInitialControl())
        {
            _ = _toggles.FocusDefaultToggle();
        }
    }

    private void OnWindowSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        _layout.Update(e.NewSize.Width, _dialog.Width);
        _account.ScheduleUpdate();
    }

    private void OnDpiChanged(object? sender, EventArgs e)
    {
        _ = _dialog.Dispatcher.InvokeAsync(
            new Action(ClampWindowHeightToWorkArea),
            DispatcherPriority.Loaded);
    }

    private void ClampWindowHeightToWorkArea()
    {
        if (!double.IsInfinity(_dialog.MaxHeight) &&
            _dialog.MaxHeight > 0 &&
            _dialog.Height > _dialog.MaxHeight)
        {
            _dialog.Height = _dialog.MaxHeight;
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        _account.ResetDrag();
        _ = _thresholds.CancelActivePointerGesture();
        e.Cancel = _close.RequestWindowDismiss();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _close.OnClosed();
        _account.Detach();
        _thresholds.Detach();
    }

    private void ScheduleInput(Action action)
    {
        _ = _dialog.Dispatcher.InvokeAsync(action, DispatcherPriority.Loaded);
    }
}
