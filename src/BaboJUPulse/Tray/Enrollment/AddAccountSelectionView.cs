using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using BaboJUPulse.Core.Presentation.Enrollment;

namespace BaboJUPulse.Tray.Enrollment;

/// <summary>
/// Owns provider tile selection and keyboard navigation in the Add account selector.
/// Disabled providers remain visible but cannot become selected through mouse, keyboard,
/// or UI Automation; native ListBoxItem peers expose enabled state and the persistent
/// reason in visible text and HelpText.
/// </summary>
internal sealed class AddAccountSelectionView
{
    private readonly ListBox _listBox;
    private readonly AddAccountFlowCoordinator _coordinator;
    private bool _updating;
    private bool _detached;

    internal AddAccountSelectionView(ListBox listBox, AddAccountFlowCoordinator coordinator)
    {
        ArgumentNullException.ThrowIfNull(listBox);
        ArgumentNullException.ThrowIfNull(coordinator);
        _listBox = listBox;
        _coordinator = coordinator;
        _listBox.SelectionChanged += OnSelectionChanged;
        _listBox.PreviewKeyDown += OnPreviewKeyDown;
    }

    internal void Sync(AddAccountFlowState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (_detached)
        {
            return;
        }
        var options = state.Availability.Options;
        if (!ReferenceEquals(_listBox.ItemsSource, options))
        {
            _updating = true;
            try
            {
                _listBox.ItemsSource = options;
            }
            finally
            {
                _updating = false;
            }
        }

        var selectedOption = state.SelectedProviderId is { } selected
            ? state.Availability.FindOption(selected)
            : null;
        if (ReferenceEquals(_listBox.SelectedItem, selectedOption))
        {
            return;
        }

        _updating = true;
        try
        {
            _listBox.SelectedItem = selectedOption;
            if (selectedOption is null)
            {
                _listBox.SelectedIndex = -1;
            }
        }
        finally
        {
            _updating = false;
        }
    }

    internal void SetVisible(bool visible) =>
        _listBox.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

    internal void SetEnabled(bool enabled) => _listBox.IsEnabled = enabled;

    internal bool IsVisible => _listBox.Visibility == Visibility.Visible;

    internal void Detach()
    {
        if (_detached)
        {
            return;
        }

        _detached = true;
        _listBox.SelectionChanged -= OnSelectionChanged;
        _listBox.PreviewKeyDown -= OnPreviewKeyDown;
        _listBox.ItemsSource = null;
    }

    internal FrameworkElement ResolveFocusTarget()
    {
        if (_coordinator.State.Phase == AddAccountFlowPhase.Loading ||
            _listBox.Visibility != Visibility.Visible)
        {
            return _listBox;
        }

        return (FrameworkElement?)SelectedTile() ?? _listBox;
    }

    internal void FocusSelectedTile()
    {
        var tile = SelectedTile();
        if (tile is not null)
        {
            _ = tile.Focus();
            return;
        }

        _ = _listBox.Focus();
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updating)
        {
            return;
        }

        var state = _coordinator.State;
        if (state.Phase != AddAccountFlowPhase.Editing ||
            _listBox.SelectedItem is not AddAccountProviderOption option ||
            !option.CanSelect)
        {
            RestoreSelection(state);
            return;
        }

        if (option.ProviderId == state.SelectedProviderId)
        {
            return;
        }

        if (!_coordinator.Select(option.ProviderId))
        {
            RestoreSelection(state);
        }
    }

    private void RestoreSelection(AddAccountFlowState state)
    {
        _updating = true;
        try
        {
            var selected = state.SelectedProviderId is { } selectedId
                ? state.Availability.FindOption(selectedId)
                : null;
            _listBox.SelectedItem = selected;
            if (selected is null)
            {
                _listBox.SelectedIndex = -1;
            }
        }
        finally
        {
            _updating = false;
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_coordinator.State.Phase != AddAccountFlowPhase.Editing)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Left:
            case Key.Up:
                MoveSelection(-1);
                e.Handled = true;
                break;
            case Key.Right:
            case Key.Down:
                MoveSelection(1);
                e.Handled = true;
                break;
            case Key.Home:
                MoveSelectionToEdge(last: false);
                e.Handled = true;
                break;
            case Key.End:
                MoveSelectionToEdge(last: true);
                e.Handled = true;
                break;
            case Key.Space:
            case Key.Enter:
                e.Handled = true;
                break;
        }
    }

    private void MoveSelection(int delta)
    {
        var options = _coordinator.State.Availability.Options;
        if (options.Count == 0)
        {
            return;
        }

        var currentIndex = CurrentOptionIndex(options);
        var start = currentIndex < 0
            ? delta > 0 ? -1 : 0
            : currentIndex;
        for (var step = 1; step <= options.Count; step++)
        {
            var index = ((start + (delta * step)) % options.Count + options.Count) % options.Count;
            if (index < 0)
            {
                index += options.Count;
            }

            if (options[index].CanSelect)
            {
                SelectTile(options[index]);
                return;
            }
        }
    }

    private void MoveSelectionToEdge(bool last)
    {
        var options = _coordinator.State.Availability.Options;
        if (last)
        {
            for (var index = options.Count - 1; index >= 0; index--)
            {
                if (options[index].CanSelect)
                {
                    SelectTile(options[index]);
                    return;
                }
            }

            return;
        }

        for (var index = 0; index < options.Count; index++)
        {
            if (options[index].CanSelect)
            {
                SelectTile(options[index]);
                return;
            }
        }
    }

    private int CurrentOptionIndex(IReadOnlyList<AddAccountProviderOption> options)
    {
        if (_coordinator.State.SelectedProviderId is not { } selected)
        {
            return -1;
        }

        for (var index = 0; index < options.Count; index++)
        {
            if (options[index].ProviderId == selected)
            {
                return index;
            }
        }

        return -1;
    }

    private void SelectTile(AddAccountProviderOption option)
    {
        _updating = true;
        try
        {
            _listBox.SelectedItem = option;
        }
        finally
        {
            _updating = false;
        }

        if (_coordinator.Select(option.ProviderId))
        {
            FocusSelectedTile();
        }
    }

    private ListBoxItem? SelectedTile()
    {
        if (_listBox.SelectedItem is null)
        {
            return null;
        }

        _listBox.UpdateLayout();
        return _listBox.ItemContainerGenerator.ContainerFromItem(_listBox.SelectedItem)
            as ListBoxItem;
    }
}
