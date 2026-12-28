using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using BaboJUPulse.Core.Preferences;
using BaboJUPulse.Core.Presentation.Settings;

namespace BaboJUPulse.Tray;

internal static class SettingsVisualTree
{
    internal static T? FindDescendant<T>(DependencyObject? root, string? name = null)
        where T : FrameworkElement
    {
        if (root is null)
        {
            return null;
        }

        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var index = 0; index < count; index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match &&
                (name is null || string.Equals(match.Name, name, StringComparison.Ordinal)))
            {
                return match;
            }

            var nested = FindDescendant<T>(child, name);
            if (nested is not null)
            {
                return nested;
            }
        }

        return null;
    }

    internal static T? FindAncestor<T>(DependencyObject? source)
        where T : DependencyObject
    {
        var current = source;
        while (current is not null)
        {
            if (current is T match)
            {
                return match;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }
}

/// <summary>
/// Pointer drag handling for the unified Settings account-order list. It uses a
/// dialog-local typed Guid payload, midpoint insertion slots, an insertion line adorner,
/// edge scrolling, and a drag threshold from the grip only. It never writes preferences;
/// the supplied callback routes the drop through the draft.
/// </summary>
internal sealed class AccountOrderDragController
{
    internal const string DragFormat = "BaboJUPulse.Tray.Settings.AccountOrderId";

    private readonly SettingsDraft _draft;
    private readonly Func<bool> _isBusy;
    private readonly ScrollViewer _scrollViewer;
    private readonly ItemsControl _itemsControl;
    private readonly Func<Guid, int, bool> _moveAccount;
    private FrameworkElement? _pendingSource;
    private Point _pendingStartPoint;
    private Guid _pendingEntryId;
    private Border? _draggedRow;
    private Guid? _draggedEntryId;
    private AdornerLayer? _adornerLayer;
    private InsertionLineAdorner? _adorner;
    private int _dropSlot;
    private double _lineY;
    private bool _hasDropTarget;
    private bool _detached;

    internal AccountOrderDragController(
        SettingsDialog dialog,
        SettingsDraft draft,
        Func<bool> isBusy,
        Func<Guid, int, bool> moveAccount)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(isBusy);
        ArgumentNullException.ThrowIfNull(moveAccount);

        _draft = draft;
        _isBusy = isBusy;
        _scrollViewer = dialog.AccountOrderScroll;
        _itemsControl = dialog.AccountOrderList;
        _moveAccount = moveAccount;
        dialog.AccountOrderScroll.PreviewMouseLeftButtonDown += OnPreviewMouseLeftButtonDown;
        dialog.AccountOrderScroll.PreviewMouseMove += OnPreviewMouseMove;
        dialog.AccountOrderScroll.DragOver += OnDragOver;
        dialog.AccountOrderScroll.DragLeave += OnDragLeave;
        dialog.AccountOrderScroll.Drop += OnDrop;
        dialog.PreviewMouseLeftButtonUp += OnPreviewMouseLeftButtonUp;
        dialog.LostMouseCapture += OnLostMouseCapture;
    }

    private void OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_detached)
        {
            return;
        }

        ClearPendingAttempt();
        if (_isBusy() || !_draft.AccountSectionAvailable ||
            e.ChangedButton != MouseButton.Left ||
            e.OriginalSource is not DependencyObject source)
        {
            return;
        }

        var grip = SettingsVisualTree.FindAncestor<Border>(source);
        if (grip is not { Name: "AccountDragGrip" } ||
            grip.DataContext is not AccountOrderEntry entry)
        {
            return;
        }

        if (BeginDragAttempt(grip, entry.AccountId, e.GetPosition(grip)))
        {
            e.Handled = true;
        }
    }

    private void OnPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_detached)
        {
            return;
        }

        if (_pendingSource is null)
        {
            return;
        }

        if (_isBusy() || !_draft.AccountSectionAvailable ||
            Mouse.LeftButton != MouseButtonState.Pressed)
        {
            ClearPendingAttempt();
            return;
        }

        ContinueDragAttempt(e);
    }

    private void OnPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_detached)
        {
            ClearPendingAttempt();
        }
    }

    private void OnLostMouseCapture(object sender, MouseEventArgs e)
    {
        if (!_detached)
        {
            ClearPendingAttempt();
        }
    }


    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (!_isBusy())
        {
            HandleDragOver(e);
        }
    }

    private void OnDragLeave(object sender, DragEventArgs e) => HandleDragLeave(e);

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (!_isBusy())
        {
            HandleDrop(e);
        }
    }

    private bool BeginDragAttempt(FrameworkElement source, Guid entryId, Point startPoint)
    {
        if (_detached || Mouse.LeftButton != MouseButtonState.Pressed)
        {
            return false;
        }

        _pendingSource = source;
        _pendingEntryId = entryId;
        _pendingStartPoint = startPoint;
        if (source.CaptureMouse())
        {
            return true;
        }

        ClearPendingAttempt();
        return false;
    }

    private void ContinueDragAttempt(MouseEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (_detached || _pendingSource is not { } source || _pendingEntryId == Guid.Empty)
        {
            return;
        }

        if (Mouse.LeftButton != MouseButtonState.Pressed)
        {
            ClearPendingAttempt();
            return;
        }

        var currentPoint = e.GetPosition(source);
        if (Math.Abs(currentPoint.X - _pendingStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(currentPoint.Y - _pendingStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        var draggedId = _pendingEntryId;
        ClearPendingAttempt();
        _draggedEntryId = draggedId;
        _draggedRow = FindRow(draggedId);
        if (_draggedRow is not null)
        {
            _draggedRow.Opacity = 0.45;
        }

        try
        {
            var data = new DataObject(DragFormat, draggedId);
            _ = DragDrop.DoDragDrop(source, data, DragDropEffects.Move);
        }
        finally
        {
            ClearDragState();
        }
    }

    internal void HandleDragOver(DragEventArgs e)
    {
        if (!TryGetDraggedId(e, out _))
        {
            return;
        }

        e.Effects = DragDropEffects.Move;
        e.Handled = true;
        var pointerInScroll = e.GetPosition(_scrollViewer);
        EdgeScroll(pointerInScroll);
        UpdateDropTarget(e.GetPosition(_itemsControl));
    }

    internal void HandleDragLeave(DragEventArgs e)
    {
        if (_draggedEntryId is null)
        {
            return;
        }

        var position = e.GetPosition(_scrollViewer);
        if (position.X < 0 ||
            position.Y < 0 ||
            position.X > _scrollViewer.ActualWidth ||
            position.Y > _scrollViewer.ActualHeight)
        {
            ClearDropIndicator();
        }
    }

    internal void HandleDrop(DragEventArgs e)
    {
        if (!TryGetDraggedId(e, out var draggedId) || !_hasDropTarget)
        {
            ClearDropIndicator();
            return;
        }

        e.Effects = DragDropEffects.Move;
        e.Handled = true;
        var slot = _dropSlot;
        ClearDropIndicator();
        _ = _moveAccount(draggedId, slot);
    }

    internal bool CancelActiveGesture()
    {
        var wasActive = _pendingSource is not null || _draggedEntryId is not null;
        Reset();
        return wasActive;
    }

    internal void Reset()
    {
        ClearPendingAttempt();
        ClearDragState();
        ClearDropIndicator();
    }

    internal void Detach()
    {
        if (_detached)
        {
            return;
        }

        _detached = true;
        Reset();
        if (_adornerLayer is not null && _adorner is not null)
        {
            _adornerLayer.Remove(_adorner);
        }

        _adornerLayer = null;
        _adorner = null;
    }

    private bool TryGetDraggedId(DragEventArgs e, out Guid draggedId)
    {
        draggedId = Guid.Empty;
        if (_draggedEntryId is not { } current ||
            !e.Data.GetDataPresent(DragFormat) ||
            e.Data.GetData(DragFormat) is not Guid payload ||
            payload != current)
        {
            return false;
        }

        draggedId = payload;
        return true;
    }

    private void UpdateDropTarget(Point pointer)
    {
        var count = _itemsControl.Items.Count;
        if (count == 0)
        {
            _dropSlot = 0;
            _lineY = 0;
            _hasDropTarget = true;
            ShowInsertionLine();
            return;
        }

        var slot = count;
        var lineY = 0d;
        var found = false;
        var lastBottom = 0d;
        for (var index = 0; index < count; index++)
        {
            if (FindRow(index) is not { } row)
            {
                continue;
            }

            double top;
            double bottom;
            try
            {
                var transform = row.TransformToAncestor(_itemsControl);
                var origin = transform.Transform(new Point(0, 0));
                top = origin.Y;
                bottom = top + row.ActualHeight;
            }
            catch (InvalidOperationException)
            {
                continue;
            }

            lastBottom = bottom;
            if (pointer.Y < top + (row.ActualHeight / 2d))
            {
                slot = index;
                lineY = top;
                found = true;
                break;
            }
        }

        _dropSlot = slot;
        _lineY = found ? lineY : lastBottom;
        _hasDropTarget = true;
        ShowInsertionLine();
    }

    private void ShowInsertionLine()
    {
        _adornerLayer ??= AdornerLayer.GetAdornerLayer(_itemsControl);
        if (_adornerLayer is null)
        {
            return;
        }

        if (_adorner is null)
        {
            _adorner = new InsertionLineAdorner(_itemsControl);
            _adornerLayer.Add(_adorner);
        }

        _adorner.SetLine(_lineY, Math.Max(0, _itemsControl.ActualWidth));
    }

    private void EdgeScroll(Point pointerInScroll)
    {
        const double edge = 22;
        const double step = 12;
        if (_scrollViewer.ScrollableHeight <= 0)
        {
            return;
        }

        if (pointerInScroll.Y >= 0 && pointerInScroll.Y < edge)
        {
            _scrollViewer.ScrollToVerticalOffset(Math.Max(0, _scrollViewer.VerticalOffset - step));
        }
        else if (pointerInScroll.Y <= _scrollViewer.ActualHeight &&
                 pointerInScroll.Y > _scrollViewer.ActualHeight - edge)
        {
            _scrollViewer.ScrollToVerticalOffset(
                Math.Min(
                    _scrollViewer.ScrollableHeight,
                    _scrollViewer.VerticalOffset + step));
        }
    }

    private Border? FindRow(Guid accountId)
    {
        for (var index = 0; index < _itemsControl.Items.Count; index++)
        {
            if (_itemsControl.Items[index] is AccountOrderEntry entry &&
                entry.AccountId == accountId)
            {
                return FindRow(index);
            }
        }

        return null;
    }

    private Border? FindRow(int index)
    {
        if (_itemsControl.ItemContainerGenerator.ContainerFromIndex(index) is not DependencyObject container)
        {
            return null;
        }

        return SettingsVisualTree.FindDescendant<Border>(container, "AccountRow");
    }

    private void ClearPendingAttempt()
    {
        var source = _pendingSource;
        _pendingSource = null;
        _pendingEntryId = Guid.Empty;
        _pendingStartPoint = default;
        if (source is not null && source.IsMouseCaptured)
        {
            source.ReleaseMouseCapture();
        }
    }

    private void ClearDragState()
    {
        _draggedEntryId = null;
        if (_draggedRow is not null)
        {
            _draggedRow.Opacity = 1;
            _draggedRow = null;
        }

        ClearDropIndicator();
    }

    private void ClearDropIndicator()
    {
        _hasDropTarget = false;
        if (_adorner is not null)
        {
            _adorner.SetLine(0, 0);
        }
    }

    private sealed class InsertionLineAdorner : Adorner
    {
        private double _y;
        private double _width;

        internal InsertionLineAdorner(UIElement adornedElement)
            : base(adornedElement) =>
            IsHitTestVisible = false;

        internal void SetLine(double y, double width)
        {
            _y = y;
            _width = width;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            ArgumentNullException.ThrowIfNull(drawingContext);
            if (_width <= 0)
            {
                return;
            }

            var brush = Application.Current?.TryFindResource("Brush.Border.Focus") as Brush ??
                Brushes.Transparent;
            drawingContext.DrawRoundedRectangle(
                brush,
                null,
                new Rect(3, Math.Max(0, _y - 1), Math.Max(0, _width - 6), 2),
                1,
                1);
        }
    }
}
