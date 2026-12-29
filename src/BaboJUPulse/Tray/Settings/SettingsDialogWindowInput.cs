using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;
using BaboJUPulse.Tray.SharedUi;

namespace BaboJUPulse.Tray.Settings;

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

    internal static void Focus(SettingsDialog dialog)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        if (!dialog.IsVisible)
        {
            return;
        }

        if (dialog.WindowState == WindowState.Minimized)
        {
            dialog.WindowState = WindowState.Normal;
        }

        dialog.Activate();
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

            if (DialogVisualTree.FindAncestor<Button>(e.OriginalSource as DependencyObject) is not null)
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
                DialogVisualTree.FindAncestor<Border>(focused) is { DataContext: AccountOrderEntry entry })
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
