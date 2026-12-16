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
        dialog.NotificationsMasterToggle.Click += OnNotificationsToggleClick;
        dialog.ResourceAlertsToggle.Click += OnResourceAlertsToggleClick;
        dialog.QuotaAlertsToggle.Click += OnQuotaAlertsToggleClick;
        dialog.StartupToggle.Click += OnStartupToggleClick;
        dialog.StartupRepairButton.Click += OnStartupRepairClick;
    }

    internal bool FocusDefaultToggle() => _dialog.NotificationsMasterToggle.Focus();

    private void OnNotificationsToggleClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton toggle)
        {
            return;
        }

        var restored = _draft.Notifications.SetNotificationsEnabled(toggle.IsChecked == true);
        SyncToggle(toggle, _draft.Notifications.IsEnabled);
        if (restored)
        {
            _announce("Invalid thresholds were restored to the last valid values.");
        }
    }

    private void OnResourceAlertsToggleClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton toggle)
        {
            return;
        }

        var restored = _draft.Notifications.SetResourceAlertsEnabled(toggle.IsChecked == true);
        SyncToggle(toggle, _draft.Notifications.ResourceAlertsEnabled);
        if (restored)
        {
            _announce("Invalid resource thresholds were restored to the last valid values.");
        }
    }

    private void OnQuotaAlertsToggleClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton toggle)
        {
            return;
        }

        var restored = _draft.Notifications.SetQuotaAlertsEnabled(toggle.IsChecked == true);
        SyncToggle(toggle, _draft.Notifications.QuotaAlertsEnabled);
        if (restored)
        {
            _announce("Invalid quota thresholds were restored to the last valid values.");
        }
    }

    private void OnStartupToggleClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton toggle)
        {
            return;
        }

        _ = _draft.Startup.SetEnabled(toggle.IsChecked == true);
        SyncToggle(toggle, _draft.Startup.IsToggleOn);
    }

    private void OnStartupRepairClick(object? sender, RoutedEventArgs e)
    {
        if (_draft.Startup.RequestRepair())
        {
            _announce("Repair staged. Apply to confirm.");
        }
    }

    private static void SyncToggle(ToggleButton toggle, bool value)
    {
        if (toggle.IsChecked != value)
        {
            toggle.IsChecked = value;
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
    private readonly Action _restoreAccountOrderPreview;
    private readonly Action<string> _announce;

    internal SettingsDialogActionController(
        SettingsDialog dialog,
        SettingsDraft draft,
        SettingsAccountOrderController account,
        SettingsDialogThresholdController thresholds,
        Action<IReadOnlyList<Guid>> previewAccountOrder,
        Action restoreAccountOrderPreview,
        Action<string> announce)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(thresholds);
        ArgumentNullException.ThrowIfNull(previewAccountOrder);
        ArgumentNullException.ThrowIfNull(restoreAccountOrderPreview);
        ArgumentNullException.ThrowIfNull(announce);

        _dialog = dialog;
        _draft = draft;
        _account = account;
        _thresholds = thresholds;
        _previewAccountOrder = previewAccountOrder;
        _restoreAccountOrderPreview = restoreAccountOrderPreview;
        _announce = announce;
        dialog.CloseButton.Click += OnCloseClick;
        dialog.ResetButton.Click += OnResetClick;
        dialog.CancelButton.Click += OnCancelClick;
        dialog.ApplyButton.Click += OnApplyClick;
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => _dialog.Close();

    private void OnResetClick(object? sender, RoutedEventArgs e)
    {
        _account.ResetDrag();
        _thresholds.RunWithoutSync(_draft.ResetToDefaults);
        if (_draft.AccountSectionAvailable)
        {
            _previewAccountOrder(_draft.AccountOrderIds);
        }

        _account.ScheduleUpdate();
        _announce("Defaults restored. Apply to save.");
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        _account.ResetDrag();
        _thresholds.RunWithoutSync(_draft.RevertToApplied);
        _restoreAccountOrderPreview();
        _account.ScheduleUpdate();
        _announce("Changes discarded.");
    }

    private void OnApplyClick(object? sender, RoutedEventArgs e) =>
        _dialog.RaiseApplyRequested();
}
