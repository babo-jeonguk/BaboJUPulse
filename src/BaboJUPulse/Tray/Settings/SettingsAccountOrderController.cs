using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using BaboJUPulse.Core.Presentation.Settings;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;
using BaboJUPulse.Tray.SharedUi;

namespace BaboJUPulse.Tray.Settings;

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

        var button = DialogVisualTree.FindAncestor<Button>(source);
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

            var row = DialogVisualTree.FindDescendant<Border>(container, "AccountRow");
            if (row is null)
            {
                continue;
            }

            var rankText = DialogVisualTree.FindDescendant<TextBlock>(row, "RankText");
            if (rankText is not null)
            {
                rankText.Text = (index + 1).ToString(CultureInfo.CurrentCulture);
            }

            UpdateRowButton(row, "MoveUpButton", "up", entry, index, count, index > 0);
            UpdateRowButton(row, "MoveDownButton", "down", entry, index, count, index < count - 1);
            var grip = DialogVisualTree.FindDescendant<Border>(row, "AccountDragGrip");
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

        var up = DialogVisualTree.FindDescendant<Button>(row, "MoveUpButton");
        if (up is { IsEnabled: true })
        {
            return up.Focus();
        }

        var down = DialogVisualTree.FindDescendant<Button>(row, "MoveDownButton");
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

        if (!MoveOneStep(entry.AccountId, up: action == "up"))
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

        if (MoveOneStep(entry.AccountId, up: offset < 0))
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
        var button = DialogVisualTree.FindDescendant<Button>(row, buttonName);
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
        if (!Move(() => _draft.MoveAccount(accountId, slot)))
        {
            return false;
        }

        AnnounceAccountMoved(accountId);
        FocusAccountRow(accountId);
        return true;
    }

    private bool MoveOneStep(Guid accountId, bool up) =>
        Move(() => up ? _draft.MoveAccountUp(accountId) : _draft.MoveAccountDown(accountId));

    private bool Move(Func<bool> moveInDraft)
    {
        if (_busy || !_draft.AccountSectionAvailable || !moveInDraft())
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
            var primary = DialogVisualTree.FindDescendant<Button>(row, primaryName);
            if (primary is { IsEnabled: true })
            {
                _ = primary.Focus();
                return;
            }

            var secondary = DialogVisualTree.FindDescendant<Button>(row, secondaryName);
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

        return DialogVisualTree.FindDescendant<Border>(container, "AccountRow");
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
