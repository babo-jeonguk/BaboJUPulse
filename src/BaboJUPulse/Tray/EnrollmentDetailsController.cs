using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace BaboJUPulse.Tray;

/// <summary>
/// Owns the inline Details disclosure behavior: bounded scroll-overflow hint visibility
/// and focus restoration to the disclosure header when a focused Details area collapses.
/// </summary>
internal sealed class EnrollmentDetailsController : IDisposable
{
    private readonly Expander _expander;
    private readonly ScrollViewer _scrollViewer;
    private readonly TextBlock _overflowHint;
    private readonly RoutedEventHandler _expandedHandler;
    private readonly RoutedEventHandler _collapsedHandler;
    private readonly ScrollChangedEventHandler _scrollChangedHandler;
    private readonly SizeChangedEventHandler _sizeChangedHandler;
    private bool _disposed;

    internal EnrollmentDetailsController(
        Expander expander,
        ScrollViewer scrollViewer,
        TextBlock overflowHint)
    {
        ArgumentNullException.ThrowIfNull(expander);
        ArgumentNullException.ThrowIfNull(scrollViewer);
        ArgumentNullException.ThrowIfNull(overflowHint);

        _expander = expander;
        _scrollViewer = scrollViewer;
        _overflowHint = overflowHint;
        _expandedHandler = OnExpanded;
        _collapsedHandler = OnCollapsed;
        _scrollChangedHandler = OnScrollChanged;
        _sizeChangedHandler = OnSizeChanged;

        _expander.Expanded += _expandedHandler;
        _expander.Collapsed += _collapsedHandler;
        _scrollViewer.ScrollChanged += _scrollChangedHandler;
        _scrollViewer.SizeChanged += _sizeChangedHandler;
    }

    internal void ResetForProviderChange()
    {
        _expander.IsExpanded = false;
        _scrollViewer.ScrollToVerticalOffset(0);
        UpdateOverflowHint();
    }

    internal void Collapse()
    {
        _expander.IsExpanded = false;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _expander.Expanded -= _expandedHandler;
        _expander.Collapsed -= _collapsedHandler;
        _scrollViewer.ScrollChanged -= _scrollChangedHandler;
        _scrollViewer.SizeChanged -= _sizeChangedHandler;
    }

    private void OnExpanded(object sender, RoutedEventArgs e)
    {
        UpdateOverflowHint();
        _ = _scrollViewer.Dispatcher.InvokeAsync(UpdateOverflowHint, DispatcherPriority.Loaded);
    }

    private void OnCollapsed(object sender, RoutedEventArgs e)
    {
        UpdateOverflowHint();
        if (Keyboard.FocusedElement is DependencyObject focused &&
            IsVisualDescendant(_scrollViewer, focused))
        {
            FocusHeader();
        }
    }

    private void OnScrollChanged(object sender, ScrollChangedEventArgs e) => UpdateOverflowHint();

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => UpdateOverflowHint();

    private void UpdateOverflowHint()
    {
        var hasOverflow = _scrollViewer.ScrollableHeight > 1;
        _overflowHint.Visibility = hasOverflow ? Visibility.Visible : Visibility.Collapsed;
    }

    private void FocusHeader()
    {
        _expander.ApplyTemplate();
        if (_expander.Template.FindName("HeaderSite", _expander) is ToggleButton header)
        {
            _ = header.Focus();
            return;
        }

        _ = _expander.Focus();
    }

    private static bool IsVisualDescendant(DependencyObject ancestor, DependencyObject candidate)
    {
        var current = candidate;
        while (current is not null)
        {
            if (ReferenceEquals(current, ancestor))
            {
                return true;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return false;
    }
}
