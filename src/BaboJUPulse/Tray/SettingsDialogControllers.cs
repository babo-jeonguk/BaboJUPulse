using System.Windows;
using System.Windows.Controls.Primitives;
using BaboJUPulse.Core.Notifications;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Tray;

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

internal sealed class SettingsDialogActionController
{
    private readonly SettingsDialog _dialog;
    private readonly SettingsDraft _draft;
    private readonly SettingsAccountOrderController _account;
    private readonly SettingsDialogThresholdController _thresholds;
    private readonly Action<IReadOnlyList<Guid>> _previewAccountOrder;
    private readonly Action<string> _announce;

    internal SettingsDialogActionController(
        SettingsDialog dialog,
        SettingsDraft draft,
        SettingsAccountOrderController account,
        SettingsDialogThresholdController thresholds,
        Action<IReadOnlyList<Guid>> previewAccountOrder,
        Action<string> announce)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(thresholds);
        ArgumentNullException.ThrowIfNull(previewAccountOrder);
        ArgumentNullException.ThrowIfNull(announce);

        _dialog = dialog;
        _draft = draft;
        _account = account;
        _thresholds = thresholds;
        _previewAccountOrder = previewAccountOrder;
        _announce = announce;
        dialog.CloseButton.Click += OnCloseClick;
        dialog.ResetButton.Click += OnResetClick;
        dialog.CancelButton.Click += OnCancelClick;
        dialog.ApplyButton.Click += OnApplyClick;
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => CloseDialog();

    private void OnResetClick(object? sender, RoutedEventArgs e)
    {
        _account.ResetDrag();
        _ = _thresholds.CancelActivePointerGesture();
        _thresholds.RunWithoutSync(_draft.ResetToDefaults);
        if (_draft.AccountSectionAvailable)
        {
            _previewAccountOrder(_draft.AccountOrderIds);
        }

        _account.ScheduleUpdate();
        _announce("Defaults staged. Apply to save.");
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => CloseDialog();

    private void CloseDialog() => _dialog.Close();

    private void OnApplyClick(object? sender, RoutedEventArgs e) =>
        _dialog.RaiseApplyRequested();
}
