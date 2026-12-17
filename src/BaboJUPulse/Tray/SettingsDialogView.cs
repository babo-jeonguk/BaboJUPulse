using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Tray;

internal sealed class SettingsDialogView
{
    private readonly SettingsDialog _dialog;
    private readonly SettingsAccountOrderController _account;
    private readonly SettingsDialogThresholdController _thresholds;
    private readonly SettingsDialogLayoutController _layout;
    private readonly SettingsDialogToggleController _toggles;
    private bool _initializing = true;
    private bool _busy;
    private bool _shutdownClose;
    private bool _restoreApplyFocus;

    internal SettingsDialogView(
        SettingsDialog dialog,
        SettingsDraft draft,
        Action<IReadOnlyList<Guid>> previewAccountOrder)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(previewAccountOrder);

        _dialog = dialog;
        _thresholds = new SettingsDialogThresholdController(dialog, draft);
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
        if (_busy)
        {
            return false;
        }

        _restoreApplyFocus = _dialog.ApplyButton.IsKeyboardFocused;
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
        RestoreFocusAfterBusy();
        Announce(announcement);
    }

    private void RestoreFocusAfterBusy()
    {
        var restore = _restoreApplyFocus;
        _restoreApplyFocus = false;
        if (!restore ||
            _busy ||
            _shutdownClose ||
            !_dialog.IsLoaded ||
            !_dialog.IsVisible ||
            !_dialog.IsActive ||
            _dialog.Dispatcher.HasShutdownStarted ||
            HasValidKeyboardFocus())
        {
            return;
        }

        var target = _dialog.ApplyButton is { IsEnabled: true, IsVisible: true }
            ? _dialog.ApplyButton
            : _dialog.CancelButton;
        if (target is { IsEnabled: true, IsVisible: true })
        {
            _ = target.Focus();
        }
    }

    private bool HasValidKeyboardFocus()
    {
        if (Keyboard.FocusedElement is not DependencyObject focused ||
            ReferenceEquals(focused, _dialog))
        {
            return false;
        }

        return focused is UIElement { IsEnabled: true, IsVisible: true } &&
            _dialog.RootGrid.IsAncestorOf(focused);
    }

    internal void CloseForShutdown()
    {
        _shutdownClose = true;
        _account.ResetDrag();
        _ = _thresholds.CancelActivePointerGesture();
        if (_dialog.IsLoaded)
        {
            _dialog.Close();
        }
    }

    internal void Announce(string? message) =>
        SettingsDialogAnnouncer.Announce(_dialog.LiveRegion, message);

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
        _layout.Update(_dialog.ActualWidth, _dialog.Width);
        _account.UpdateRows();
        _ = _dialog.Dispatcher.InvokeAsync(
            new Action(ClampWindowHeightToWorkArea),
            DispatcherPriority.Loaded);
        SettingsFocusCues.SuppressForProgrammaticFocus(_dialog);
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
        if (!_shutdownClose && _busy)
        {
            e.Cancel = true;
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _account.Detach();
        _thresholds.Detach();
    }

    private void ScheduleInput(Action action)
    {
        _ = _dialog.Dispatcher.InvokeAsync(action, DispatcherPriority.Loaded);
    }
}
