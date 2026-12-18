using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using BaboJUPulse.Core.Preferences;

namespace BaboJUPulse.Tray;

internal static class SettingsDialogWindowInput
{
    internal static void Attach(
        SettingsDialog dialog,
        SettingsAccountOrderController account,
        SettingsDialogThresholdController thresholds,
        Func<bool> isBusy)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(thresholds);
        ArgumentNullException.ThrowIfNull(isBusy);

        var handler = new Handler(dialog, account, thresholds, isBusy);
        dialog.PreviewKeyDown += handler.OnWindowPreviewKeyDown;
        dialog.HeaderBar.MouseLeftButtonDown += handler.OnHeaderMouseLeftButtonDown;
    }

    internal static void Focus(SettingsDialog? dialog)
    {
        if (dialog is null || !dialog.IsVisible)
        {
            return;
        }

        if (dialog.WindowState == WindowState.Minimized)
        {
            dialog.WindowState = WindowState.Normal;
        }

        dialog.Activate();
    }

    internal static void CloseOnDispatcher(
        TrayPopup popup,
        SettingsDialog? dialog,
        Action<SettingsDialog> close)
    {
        ArgumentNullException.ThrowIfNull(popup);
        ArgumentNullException.ThrowIfNull(close);
        if (dialog is null)
        {
            return;
        }

        var dispatcher = popup.Dispatcher;
        if (dispatcher.HasShutdownStarted)
        {
            return;
        }

        if (dispatcher.CheckAccess())
        {
            close(dialog);
        }
        else
        {
            _ = dispatcher.InvokeAsync(new Action(() => close(dialog)));
        }
    }

    private sealed class Handler
    {
        private readonly SettingsDialog _dialog;
        private readonly SettingsAccountOrderController _account;
        private readonly SettingsDialogThresholdController _thresholds;
        private readonly Func<bool> _isBusy;

        internal Handler(
            SettingsDialog dialog,
            SettingsAccountOrderController account,
            SettingsDialogThresholdController thresholds,
            Func<bool> isBusy)
        {
            _dialog = dialog;
            _account = account;
            _thresholds = thresholds;
            _isBusy = isBusy;
        }

        internal void OnHeaderMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_isBusy() || e.ChangedButton != MouseButton.Left || e.ClickCount != 1)
            {
                return;
            }

            if (SettingsVisualTree.FindAncestor<Button>(e.OriginalSource as DependencyObject) is not null)
            {
                return;
            }

            try
            {
                _dialog.DragMove();
            }
            catch (InvalidOperationException)
            {
            }
        }

        internal void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Handled)
            {
                return;
            }

            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                if (_thresholds.CancelActivePointerGesture())
                {
                    return;
                }

                if (_account.CancelActiveGesture())
                {
                    return;
                }

                if (e.IsRepeat)
                {
                    return;
                }

                _dialog.Close();
                return;
            }

            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt) &&
                key is Key.Up or Key.Down &&
                Keyboard.FocusedElement is DependencyObject focused &&
                SettingsVisualTree.FindAncestor<Border>(focused) is { DataContext: AccountOrderEntry entry })
            {
                _account.HandleKeyboardMove(entry, key == Key.Up ? -1 : 1);
                e.Handled = true;
                return;
            }

            if (key == Key.Enter && _thresholds.TryNormalizeFocused(Keyboard.FocusedElement))
            {
                e.Handled = true;
            }
        }
    }
}
