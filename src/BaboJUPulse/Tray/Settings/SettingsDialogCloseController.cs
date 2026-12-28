using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using BaboJUPulse.Core.Presentation.Settings;
using BaboJUPulse.Tray.SharedUi;

namespace BaboJUPulse.Tray.Settings;

/// <summary>
/// Per-window Settings close and discard-prompt UI lifecycle: prompt scheduling, queued
/// edit blocking, one-shot close permission, focus restoration, and terminal shutdown.
/// </summary>
internal sealed class SettingsDialogCloseController
{
    private readonly SettingsDialog _dialog;
    private readonly SettingsDraft _draft;
    private readonly SettingsDiscardPromptHost _promptHost;
    private readonly Func<bool> _isBusy;
    private readonly SettingsCloseWorkflow _workflow;
    private bool _stopping;
    private bool _closeOwnerWhenLoaded;
    private bool _restoreApplyFocus;
    private IInputElement? _prePromptFocus;
    private IInputElement? _pendingDismissFocus;
    private int _inputEpoch;
    private int _promptInputEpoch;

    internal SettingsDialogCloseController(
        SettingsDialog dialog,
        SettingsDraft draft,
        SettingsDiscardPromptHost promptHost,
        Func<bool> isBusy)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(promptHost);
        ArgumentNullException.ThrowIfNull(isBusy);

        _dialog = dialog;
        _draft = draft;
        _promptHost = promptHost;
        _isBusy = isBusy;
        _workflow = new SettingsCloseWorkflow(
            PostPrompt,
            CanShowDiscardPrompt,
            ShowDiscardPrompt,
            _promptHost.DismissWithoutConsent,
            CloseOwnerWindow,
            OnPromptQueued,
            OnPromptEnded);
        dialog.PreviewKeyDown += OnWindowInput;
        dialog.PreviewMouseDown += OnWindowInput;
    }

    internal bool CanBeginBusy => _workflow.CanBeginBusy;

    internal bool IsWindowDismissalPending =>
        _stopping ||
        _workflow.State is SettingsCloseState.PromptQueued or
            SettingsCloseState.PromptOpen or
            SettingsCloseState.AuthorizedClose or
            SettingsCloseState.Stopping or
            SettingsCloseState.Closed;

    internal void CaptureApplyFocus() =>
        _restoreApplyFocus = _dialog.ApplyButton.IsKeyboardFocused;

    internal void RestoreFocusAfterBusy()
    {
        var restore = _restoreApplyFocus;
        _restoreApplyFocus = false;
        if (!restore ||
            _isBusy() ||
            _stopping ||
            _workflow.State != SettingsCloseState.Idle ||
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

    internal void RequestExplicitCancel() =>
        _workflow.RequestExplicitCancel(_draft.IsDirty, _isBusy());

    internal bool RequestWindowDismiss() =>
        !_workflow.ConsumeAuthorizedClose() &&
        !_workflow.IsStoppingOrClosed &&
        _workflow.RequestWindowDismiss(_draft.IsDirty, _isBusy());

    internal void BeginShutdown()
    {
        _stopping = true;
        _workflow.BeginShutdown();
    }

    internal bool CompleteDeferredClose()
    {
        if (!_closeOwnerWhenLoaded)
        {
            return false;
        }

        _closeOwnerWhenLoaded = false;
        CloseOwnerWindow();
        return true;
    }

    internal void OnClosed()
    {
        _workflow.MarkClosed();
        _promptHost.DismissWithoutConsent();
    }

    private bool PostPrompt(Action action)
    {
        if (_dialog.Dispatcher.HasShutdownStarted)
        {
            return false;
        }

        try
        {
            _ = _dialog.Dispatcher.InvokeAsync(action, DispatcherPriority.Normal);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private bool CanShowDiscardPrompt() =>
        !_stopping &&
        !_promptHost.IsStopping &&
        !_isBusy() &&
        _draft.IsDirty &&
        _dialog.IsLoaded &&
        _dialog.IsVisible &&
        _dialog.IsActive &&
        _workflow.State == SettingsCloseState.PromptQueued;

    private bool? ShowDiscardPrompt() => _promptHost.TryShow(_dialog);

    private void OnPromptQueued()
    {
        _prePromptFocus = _pendingDismissFocus ?? Keyboard.FocusedElement;
        _pendingDismissFocus = null;
        _promptInputEpoch = _inputEpoch;
        _dialog.RootGrid.IsEnabled = false;
    }

    private void OnPromptEnded(bool consent)
    {
        _pendingDismissFocus = null;
        if (_stopping || _promptHost.IsStopping || _workflow.IsStoppingOrClosed)
        {
            return;
        }

        if (!_isBusy())
        {
            _dialog.RootGrid.IsEnabled = true;
        }

        if (!consent)
        {
            RestoreFocusAfterPrompt();
        }
    }

    private void RestoreFocusAfterPrompt()
    {
        if (_stopping ||
            _promptHost.IsStopping ||
            _workflow.State != SettingsCloseState.Idle ||
            _isBusy() ||
            _inputEpoch != _promptInputEpoch ||
            !_dialog.IsLoaded ||
            !_dialog.IsVisible ||
            !_dialog.IsActive ||
            _dialog.Dispatcher.HasShutdownStarted)
        {
            return;
        }

        if (_prePromptFocus is UIElement { IsEnabled: true, IsVisible: true } previous &&
            _dialog.RootGrid.IsAncestorOf(previous))
        {
            _ = previous.Focus();
            return;
        }

        if (_dialog.ApplyButton is { IsEnabled: true, IsVisible: true })
        {
            _ = _dialog.ApplyButton.Focus();
            return;
        }

        if (_dialog.CancelButton is { IsEnabled: true, IsVisible: true })
        {
            _ = _dialog.CancelButton.Focus();
            return;
        }

        _ = _dialog.Focus();
    }

    private void CloseOwnerWindow()
    {
        if (!_dialog.IsLoaded)
        {
            _closeOwnerWhenLoaded = true;
            return;
        }

        try
        {
            _dialog.Close();
        }
        catch (InvalidOperationException)
        {
        }
    }

    private void OnWindowInput(object sender, InputEventArgs e)
    {
        _inputEpoch++;
        _pendingDismissFocus = e is MouseButtonEventArgs
        {
            ChangedButton: MouseButton.Left,
        } mouse &&
            IsCloseButtonSource(mouse.OriginalSource)
            ? Keyboard.FocusedElement
            : null;
    }

    private bool IsCloseButtonSource(object? source) =>
        source is DependencyObject dependency &&
        ReferenceEquals(DialogVisualTree.FindAncestor<Button>(dependency), _dialog.CloseButton);
}
