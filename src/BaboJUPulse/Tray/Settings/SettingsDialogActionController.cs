using System.Windows;
using BaboJUPulse.Core.Presentation.Settings;

namespace BaboJUPulse.Tray.Settings;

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

    private void OnCloseClick(object? sender, RoutedEventArgs e) => _dialog.Close();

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

    private void OnCancelClick(object? sender, RoutedEventArgs e) =>
        _dialog.RequestExplicitCancel();

    private void OnApplyClick(object? sender, RoutedEventArgs e) =>
        _dialog.RaiseApplyRequested();
}
