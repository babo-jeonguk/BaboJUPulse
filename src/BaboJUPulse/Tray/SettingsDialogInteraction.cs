using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using BaboJUPulse.Core.Notifications;
using BaboJUPulse.Core.Preferences;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Tray;

internal static class SettingsDialogAnnouncer
{
    internal static void Announce(TextBlock liveRegion, string? message)
    {
        ArgumentNullException.ThrowIfNull(liveRegion);
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        liveRegion.Text = message;
        AutomationProperties.SetName(liveRegion, message);
        var peer = UIElementAutomationPeer.FromElement(liveRegion) ??
            UIElementAutomationPeer.CreatePeerForElement(liveRegion);
        peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}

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
            ReferenceEquals(SettingsVisualTree.FindAncestor<Button>(focused), _dialog.CloseButton);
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

internal sealed class SettingsAccountOrderController
{
    private readonly SettingsDraft _draft;
    private readonly ItemsControl _itemsControl;
    private readonly AccountOrderDragController _dragController;
    private readonly Action<IReadOnlyList<Guid>> _previewAccountOrder;
    private readonly Action<string> _announce;
    private readonly Action<Action> _schedule;
    private bool _busy;

    internal SettingsAccountOrderController(
        SettingsDialog dialog,
        SettingsDraft draft,
        Action<IReadOnlyList<Guid>> previewAccountOrder,
        Action<string> announce,
        Action<Action> schedule)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(previewAccountOrder);
        ArgumentNullException.ThrowIfNull(announce);
        ArgumentNullException.ThrowIfNull(schedule);

        _draft = draft;
        _itemsControl = dialog.AccountOrderList;
        _previewAccountOrder = previewAccountOrder;
        _announce = announce;
        _schedule = schedule;
        _dragController = new AccountOrderDragController(
            dialog,
            draft,
            () => _busy,
            MoveFromDrag);
        dialog.AccountOrderList.AddHandler(
            ButtonBase.ClickEvent,
            new RoutedEventHandler(OnListClick));
    }

    private void OnListClick(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source)
        {
            return;
        }

        var button = SettingsVisualTree.FindAncestor<Button>(source);
        if (button is null)
        {
            return;
        }

        if (string.Equals(button.Name, "MoveUpButton", StringComparison.Ordinal))
        {
            _ = MoveFromButton(button, "up");
        }
        else if (string.Equals(button.Name, "MoveDownButton", StringComparison.Ordinal))
        {
            _ = MoveFromButton(button, "down");
        }
    }

    internal bool IsBusy
    {
        get => _busy;
        set => _busy = value;
    }

    internal bool CancelActiveGesture() => _dragController.CancelActiveGesture();

    internal void ResetDrag() => _dragController.Reset();

    internal void Detach() => _dragController.Detach();

    internal void ScheduleUpdate() => _schedule(UpdateRows);

    internal void UpdateRows()
    {
        var count = _draft.AccountOrder.Count;
        for (var index = 0; index < count; index++)
        {
            var entry = _draft.AccountOrder[index];
            if (_itemsControl.ItemContainerGenerator.ContainerFromIndex(index) is not FrameworkElement container)
            {
                continue;
            }

            var row = SettingsVisualTree.FindDescendant<Border>(container, "AccountRow");
            if (row is null)
            {
                continue;
            }

            var rankText = SettingsVisualTree.FindDescendant<TextBlock>(row, "RankText");
            if (rankText is not null)
            {
                rankText.Text = (index + 1).ToString(CultureInfo.CurrentCulture);
            }

            UpdateRowButton(row, "MoveUpButton", "up", entry, index, count, index > 0);
            UpdateRowButton(row, "MoveDownButton", "down", entry, index, count, index < count - 1);
            var grip = SettingsVisualTree.FindDescendant<Border>(row, "AccountDragGrip");
            if (grip is not null)
            {
                AutomationProperties.SetName(
                    grip,
                    $"Drag {entry.Alias} to reorder, position {index + 1} of {count}");
            }

            AutomationProperties.SetName(
                row,
                $"{entry.AccessibleName}, position {index + 1} of {count}");
            row.ToolTip = $"{entry.TooltipText}\nPosition {index + 1} of {count}";
        }
    }

    internal bool FocusInitialControl()
    {
        var first = _draft.AccountOrder.FirstOrDefault();
        if (first is null || FindRow(first) is not { } row)
        {
            return false;
        }

        var up = SettingsVisualTree.FindDescendant<Button>(row, "MoveUpButton");
        if (up is { IsEnabled: true })
        {
            return up.Focus();
        }

        var down = SettingsVisualTree.FindDescendant<Button>(row, "MoveDownButton");
        if (down is { IsEnabled: true })
        {
            return down.Focus();
        }

        return row.Focus();
    }

    internal bool MoveFromButton(object? sender, string action)
    {
        if (_busy || _draft.AccountOrder.Count == 0 ||
            sender is not Button { DataContext: AccountOrderEntry entry })
        {
            return false;
        }

        var index = IndexOfAccount(entry.AccountId);
        if (index < 0)
        {
            return false;
        }

        var slot = action == "up" ? index - 1 : index + 2;
        if (!MoveInternal(entry.AccountId, slot))
        {
            return false;
        }

        AnnounceAccountMoved(entry.AccountId);
        FocusAccountControl(entry.AccountId, action);
        return true;
    }

    internal void HandleKeyboardMove(AccountOrderEntry entry, int offset)
    {
        if (_busy || !_draft.AccountSectionAvailable)
        {
            return;
        }

        var index = IndexOfAccount(entry.AccountId);
        if (index < 0)
        {
            return;
        }

        var target = index + offset;
        if (target < 0)
        {
            _announce($"{entry.Alias} is already first.");
            return;
        }

        if (target >= _draft.AccountOrder.Count)
        {
            _announce($"{entry.Alias} is already last.");
            return;
        }

        var slot = offset < 0 ? index - 1 : index + 2;
        if (MoveInternal(entry.AccountId, slot))
        {
            AnnounceAccountMoved(entry.AccountId);
            FocusAccountRow(entry.AccountId);
        }
    }

    private void UpdateRowButton(
        Border row,
        string buttonName,
        string action,
        AccountOrderEntry entry,
        int index,
        int count,
        bool boundaryEnabled)
    {
        var button = SettingsVisualTree.FindDescendant<Button>(row, buttonName);
        if (button is null)
        {
            return;
        }

        button.IsEnabled = !_busy && boundaryEnabled;
        AutomationProperties.SetName(
            button,
            $"Move {entry.Alias} {action}, position {index + 1} of {count}");
    }

    private bool MoveFromDrag(Guid accountId, int slot)
    {
        if (!MoveInternal(accountId, slot))
        {
            return false;
        }

        AnnounceAccountMoved(accountId);
        FocusAccountRow(accountId);
        return true;
    }

    private bool MoveInternal(Guid accountId, int slot)
    {
        if (_busy || !_draft.AccountSectionAvailable || !_draft.MoveAccount(accountId, slot))
        {
            return false;
        }

        _previewAccountOrder(_draft.AccountOrderIds);
        ScheduleUpdate();
        return true;
    }

    private void AnnounceAccountMoved(Guid accountId)
    {
        var index = IndexOfAccount(accountId);
        if (index < 0)
        {
            return;
        }

        var entry = _draft.AccountOrder[index];
        _announce(string.Create(
            CultureInfo.CurrentCulture,
            $"{entry.Alias} moved to position {index + 1} of {_draft.AccountOrder.Count}."));
    }

    private void FocusAccountControl(Guid accountId, string action)
    {
        _schedule(() =>
        {
            UpdateRows();
            var entry = _draft.AccountOrder.FirstOrDefault(candidate => candidate.AccountId == accountId);
            if (entry is null || FindRow(entry) is not { } row)
            {
                return;
            }

            var primaryName = action == "up" ? "MoveUpButton" : "MoveDownButton";
            var secondaryName = action == "up" ? "MoveDownButton" : "MoveUpButton";
            var primary = SettingsVisualTree.FindDescendant<Button>(row, primaryName);
            if (primary is { IsEnabled: true })
            {
                _ = primary.Focus();
                return;
            }

            var secondary = SettingsVisualTree.FindDescendant<Button>(row, secondaryName);
            if (secondary is { IsEnabled: true })
            {
                _ = secondary.Focus();
                return;
            }

            _ = row.Focus();
        });
    }

    private void FocusAccountRow(Guid accountId)
    {
        _schedule(() =>
        {
            UpdateRows();
            var entry = _draft.AccountOrder.FirstOrDefault(candidate => candidate.AccountId == accountId);
            if (entry is not null && FindRow(entry) is { } row)
            {
                _ = row.Focus();
            }
        });
    }

    private Border? FindRow(AccountOrderEntry entry)
    {
        if (_itemsControl.ItemContainerGenerator.ContainerFromItem(entry) is not FrameworkElement container)
        {
            return null;
        }

        return SettingsVisualTree.FindDescendant<Border>(container, "AccountRow");
    }

    private int IndexOfAccount(Guid accountId)
    {
        for (var index = 0; index < _draft.AccountOrder.Count; index++)
        {
            if (_draft.AccountOrder[index].AccountId == accountId)
            {
                return index;
            }
        }

        return -1;
    }
}

internal sealed class SettingsDialogLayoutController
{
    private readonly Grid _bodyGrid;
    private readonly ColumnDefinition _leftColumn;
    private readonly ColumnDefinition _rightColumn;
    private readonly RowDefinition _topRow;
    private readonly RowDefinition _middleRow;
    private readonly RowDefinition _bottomRow;
    private readonly Border _accountCard;
    private readonly Border _notificationsCard;
    private readonly Border _startupCard;
    private readonly Border _resourceAlertsCard;
    private readonly Border _quotaAlertsCard;
    private readonly ColumnDefinition _alertLeftColumn;
    private readonly ColumnDefinition _alertRightColumn;
    private readonly RowDefinition _alertTopRow;
    private readonly RowDefinition _alertBottomRow;
    private bool _narrow;

    internal SettingsDialogLayoutController(SettingsDialog dialog)
    {
        ArgumentNullException.ThrowIfNull(dialog);

        _bodyGrid = dialog.BodyGrid;
        _leftColumn = dialog.LeftColumn;
        _rightColumn = dialog.RightColumn;
        _topRow = dialog.TopRow;
        _middleRow = dialog.MiddleRow;
        _bottomRow = dialog.BottomRow;
        _accountCard = dialog.AccountCard;
        _notificationsCard = dialog.NotificationsCard;
        _startupCard = dialog.StartupCard;
        _resourceAlertsCard = dialog.ResourceAlertsCard;
        _quotaAlertsCard = dialog.QuotaAlertsCard;
        _alertLeftColumn = dialog.AlertLeftColumn;
        _alertRightColumn = dialog.AlertRightColumn;
        _alertTopRow = dialog.AlertTopRow;
        _alertBottomRow = dialog.AlertBottomRow;
    }

    internal void Update(double width, double fallbackWidth)
    {
        if (width <= 0)
        {
            width = fallbackWidth;
        }

        var narrow = width > 0 && width < 760;
        if (narrow == _narrow && _bodyGrid.ActualWidth > 0)
        {
            return;
        }

        _narrow = narrow;
        if (narrow)
        {
            ApplyNarrow();
        }
        else
        {
            ApplyWide();
        }
    }

    private void ApplyWide()
    {
        _leftColumn.Width = new GridLength(334);
        _rightColumn.Width = new GridLength(1, GridUnitType.Star);
        _topRow.Height = new GridLength(240);
        _middleRow.Height = new GridLength(60);
        _bottomRow.Height = new GridLength(0);
        Grid.SetRow(_accountCard, 0);
        Grid.SetColumn(_accountCard, 0);
        Grid.SetColumnSpan(_accountCard, 1);
        _accountCard.Margin = new Thickness(0, 0, 7, 6);
        Grid.SetRow(_notificationsCard, 0);
        Grid.SetColumn(_notificationsCard, 1);
        _notificationsCard.Margin = new Thickness(7, 0, 0, 6);
        Grid.SetRow(_startupCard, 1);
        Grid.SetColumn(_startupCard, 0);
        Grid.SetColumnSpan(_startupCard, 2);
        _startupCard.Margin = new Thickness(0, 6, 0, 0);
        _alertLeftColumn.Width = new GridLength(1, GridUnitType.Star);
        _alertRightColumn.Width = new GridLength(1, GridUnitType.Star);
        _alertTopRow.Height = GridLength.Auto;
        _alertBottomRow.Height = new GridLength(0);
        Grid.SetRow(_resourceAlertsCard, 0);
        Grid.SetColumn(_resourceAlertsCard, 0);
        _resourceAlertsCard.Margin = new Thickness(0, 0, 5, 0);
        Grid.SetRow(_quotaAlertsCard, 0);
        Grid.SetColumn(_quotaAlertsCard, 1);
        _quotaAlertsCard.Margin = new Thickness(5, 0, 0, 0);
    }

    private void ApplyNarrow()
    {
        _leftColumn.Width = new GridLength(1, GridUnitType.Star);
        _rightColumn.Width = new GridLength(0);
        _topRow.Height = new GridLength(220);
        _middleRow.Height = GridLength.Auto;
        _bottomRow.Height = new GridLength(60);
        Grid.SetRow(_accountCard, 0);
        Grid.SetColumn(_accountCard, 0);
        Grid.SetColumnSpan(_accountCard, 1);
        _accountCard.Margin = new Thickness(0, 0, 0, 10);
        Grid.SetRow(_notificationsCard, 1);
        Grid.SetColumn(_notificationsCard, 0);
        _notificationsCard.Margin = new Thickness(0, 0, 0, 10);
        Grid.SetRow(_startupCard, 2);
        Grid.SetColumn(_startupCard, 0);
        Grid.SetColumnSpan(_startupCard, 1);
        _startupCard.Margin = new Thickness(0);
        _alertLeftColumn.Width = new GridLength(1, GridUnitType.Star);
        _alertRightColumn.Width = new GridLength(0);
        _alertTopRow.Height = GridLength.Auto;
        _alertBottomRow.Height = GridLength.Auto;
        Grid.SetRow(_resourceAlertsCard, 0);
        Grid.SetColumn(_resourceAlertsCard, 0);
        _resourceAlertsCard.Margin = new Thickness(0, 0, 0, 8);
        Grid.SetRow(_quotaAlertsCard, 1);
        Grid.SetColumn(_quotaAlertsCard, 0);
        _quotaAlertsCard.Margin = new Thickness(0);
    }
}
