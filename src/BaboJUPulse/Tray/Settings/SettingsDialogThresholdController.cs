using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using BaboJUPulse.Core.Presentation.Settings;
using BaboJUPulse.Core.SharedDomain.Notifications;
using BaboJUPulse.Tray.SharedUi;

namespace BaboJUPulse.Tray.Settings;

internal sealed class SettingsDialogThresholdController
{
    private readonly SettingsDialog _dialog;
    private readonly SettingsDraft _draft;
    private readonly TextBox _resourceHigh;
    private readonly TextBox _resourceClear;
    private readonly TextBox _quotaLow;
    private readonly TextBox _quotaClear;
    private readonly Func<bool> _isWindowDismissalPending;
    private readonly List<SettingsSliderPointerDragBehavior> _sliderDrags = [];
    private bool _syncing;

    internal SettingsDialogThresholdController(
        SettingsDialog dialog,
        SettingsDraft draft,
        Func<bool> isWindowDismissalPending)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(isWindowDismissalPending);

        _dialog = dialog;
        _draft = draft;
        _isWindowDismissalPending = isWindowDismissalPending;
        _resourceHigh = dialog.ResourceHighTextBox;
        _resourceClear = dialog.ResourceClearTextBox;
        _quotaLow = dialog.QuotaLowTextBox;
        _quotaClear = dialog.QuotaClearTextBox;
        Attach(_resourceHigh, dialog.ResourceHighSlider);
        Attach(_resourceClear, dialog.ResourceClearSlider);
        Attach(_quotaLow, dialog.QuotaLowSlider);
        Attach(_quotaClear, dialog.QuotaClearSlider);
    }

    internal bool CancelActivePointerGesture()
    {
        var cancelled = false;
        foreach (var drag in _sliderDrags)
        {
            cancelled |= drag.CancelActivePointerDrag();
        }

        return cancelled;
    }

    internal void Detach()
    {
        foreach (var drag in _sliderDrags)
        {
            drag.Dispose();
        }

        _sliderDrags.Clear();
    }

    private bool IsReady => !IsInitializing && !_syncing;

    internal bool IsInitializing { get; set; } = true;

    internal void RunWithoutSync(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        _syncing = true;
        try
        {
            action();
        }
        finally
        {
            _syncing = false;
        }
    }

    private void Attach(TextBox box, Slider slider)
    {
        box.TextChanged += OnTextChanged;
        box.LostKeyboardFocus += OnLostKeyboardFocus;
        slider.ValueChanged += OnSliderValueChanged;
        _sliderDrags.Add(new SettingsSliderPointerDragBehavior(_dialog, slider));
    }

    private void OnTextChanged(object sender, TextChangedEventArgs e) => HandleTextChanged(sender, e);

    private void OnLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) =>
        HandleLostKeyboardFocus(sender, e);

    private void OnSliderValueChanged(object? sender, RoutedPropertyChangedEventArgs<double> e) =>
        HandleSliderValueChanged(sender, e);

    private void HandleTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (!IsReady || sender is not TextBox { DataContext: NotificationThresholdDraft threshold } box)
        {
            return;
        }

        _syncing = true;
        try
        {
            _draft.Notifications.SetThresholdText(threshold.Kind, box.Text);
            if (!string.Equals(box.Text, threshold.RawText, StringComparison.Ordinal))
            {
                box.SetCurrentValue(TextBox.TextProperty, threshold.RawText);
                box.CaretIndex = box.Text.Length;
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    private void HandleLostKeyboardFocus(object? sender, KeyboardFocusChangedEventArgs e)
    {
        if (!IsReady ||
            sender is not TextBox { DataContext: NotificationThresholdDraft threshold } ||
            IsDismissalFocusLoss(e))
        {
            return;
        }

        Normalize(threshold);
    }

    private bool IsDismissalFocusLoss(KeyboardFocusChangedEventArgs e)
    {
        if (_isWindowDismissalPending())
        {
            return true;
        }

        return e.NewFocus is DependencyObject focused &&
            ReferenceEquals(DialogVisualTree.FindAncestor<Button>(focused), _dialog.CloseButton);
    }

    private void HandleSliderValueChanged(object? sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsReady || sender is not Slider { DataContext: NotificationThresholdDraft threshold } slider)
        {
            return;
        }

        _syncing = true;
        try
        {
            _draft.Notifications.SetThresholdFromSlider(threshold.Kind, slider.Value);
            if (Math.Abs(slider.Value - threshold.SliderValue) > double.Epsilon)
            {
                slider.SetCurrentValue(
                    System.Windows.Controls.Primitives.RangeBase.ValueProperty,
                    threshold.SliderValue);
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    internal bool TryNormalizeFocused(object? focused)
    {
        if (focused is not TextBox { DataContext: NotificationThresholdDraft threshold })
        {
            return false;
        }

        Normalize(threshold);
        return true;
    }

    private void Normalize(NotificationThresholdDraft threshold)
    {
        _syncing = true;
        try
        {
            _ = _draft.Notifications.NormalizeThreshold(threshold.Kind);
        }
        finally
        {
            _syncing = false;
        }

        var box = threshold.Kind switch
        {
            NotificationThresholdKind.ResourceHigh => _resourceHigh,
            NotificationThresholdKind.ResourceClear => _resourceClear,
            NotificationThresholdKind.QuotaLow => _quotaLow,
            NotificationThresholdKind.QuotaClear => _quotaClear,
            _ => null,
        };
        if (box is not null && !string.Equals(box.Text, threshold.RawText, StringComparison.Ordinal))
        {
            _syncing = true;
            try
            {
                box.SetCurrentValue(TextBox.TextProperty, threshold.RawText);
            }
            finally
            {
                _syncing = false;
            }
        }
    }
}
