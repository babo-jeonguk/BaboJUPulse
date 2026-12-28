using System.Windows;
using System.Windows.Controls.Primitives;
using BaboJUPulse.Core.Presentation.Settings;

namespace BaboJUPulse.Tray.Settings;

internal sealed class SettingsDialogToggleController
{
    private readonly SettingsDialog _dialog;
    private readonly SettingsDraft _draft;
    private readonly Action<string> _announce;
    private bool _syncing;

    internal SettingsDialogToggleController(
        SettingsDialog dialog,
        SettingsDraft draft,
        Action<string> announce)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(announce);

        _dialog = dialog;
        _draft = draft;
        _announce = announce;
        dialog.NotificationsMasterToggle.Checked += OnNotificationsToggleChanged;
        dialog.NotificationsMasterToggle.Unchecked += OnNotificationsToggleChanged;
        dialog.ResourceAlertsToggle.Checked += OnResourceAlertsToggleChanged;
        dialog.ResourceAlertsToggle.Unchecked += OnResourceAlertsToggleChanged;
        dialog.QuotaAlertsToggle.Checked += OnQuotaAlertsToggleChanged;
        dialog.QuotaAlertsToggle.Unchecked += OnQuotaAlertsToggleChanged;
        dialog.StartupToggle.Checked += OnStartupToggleChanged;
        dialog.StartupToggle.Unchecked += OnStartupToggleChanged;
        dialog.StartupRepairButton.Click += OnStartupRepairClick;
        _draft.PropertyChanged += OnDraftPropertyChanged;
        SyncAll();
    }

    internal bool FocusDefaultToggle() => _dialog.NotificationsMasterToggle.Focus();

    internal void SyncAll()
    {
        _syncing = true;
        try
        {
            SyncToggle(_dialog.NotificationsMasterToggle, _draft.Notifications.IsEnabled);
            SyncToggle(_dialog.ResourceAlertsToggle, _draft.Notifications.ResourceAlertsEnabled);
            SyncToggle(_dialog.QuotaAlertsToggle, _draft.Notifications.QuotaAlertsEnabled);
            SyncToggle(_dialog.StartupToggle, _draft.Startup.IsToggleOn);
        }
        finally
        {
            _syncing = false;
        }
    }

    private void OnDraftPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) =>
        SyncAll();

    private void OnNotificationsToggleChanged(object? sender, RoutedEventArgs e)
    {
        if (_syncing || sender is not ToggleButton toggle)
        {
            return;
        }

        var restored = _draft.Notifications.SetNotificationsEnabled(toggle.IsChecked == true);
        SyncAll();
        if (restored)
        {
            _announce("Invalid thresholds were restored to the last valid values.");
        }
    }

    private void OnResourceAlertsToggleChanged(object? sender, RoutedEventArgs e)
    {
        if (_syncing || sender is not ToggleButton toggle)
        {
            return;
        }

        var restored = _draft.Notifications.SetResourceAlertsEnabled(toggle.IsChecked == true);
        SyncAll();
        if (restored)
        {
            _announce("Invalid resource thresholds were restored to the last valid values.");
        }
    }

    private void OnQuotaAlertsToggleChanged(object? sender, RoutedEventArgs e)
    {
        if (_syncing || sender is not ToggleButton toggle)
        {
            return;
        }

        var restored = _draft.Notifications.SetQuotaAlertsEnabled(toggle.IsChecked == true);
        SyncAll();
        if (restored)
        {
            _announce("Invalid quota thresholds were restored to the last valid values.");
        }
    }

    private void OnStartupToggleChanged(object? sender, RoutedEventArgs e)
    {
        if (_syncing || sender is not ToggleButton toggle)
        {
            return;
        }

        var wasRemovalStaged = _draft.Startup.IsRemovalStaged;
        var changed = _draft.Startup.SetEnabled(toggle.IsChecked == true);
        SyncAll();
        if (!changed)
        {
            return;
        }

        var announcement = _draft.Startup.IsRemovalStaged
            ? "Removal pending. Apply to confirm."
            : wasRemovalStaged
                ? "Removal canceled."
                : null;
        if (announcement is not null)
        {
            _announce(announcement);
        }
    }

    private void OnStartupRepairClick(object? sender, RoutedEventArgs e)
    {
        var moveFocus = _dialog.StartupRepairButton.IsKeyboardFocused;
        if (_draft.Startup.RequestRepair())
        {
            if (moveFocus)
            {
                _ = _dialog.StartupToggle.Focus();
            }

            _announce("Repair pending. Apply to confirm.");
        }
    }

    private static void SyncToggle(ToggleButton toggle, bool value)
    {
        if (toggle.IsChecked != value)
        {
            toggle.SetCurrentValue(ToggleButton.IsCheckedProperty, value);
        }
    }
}
