using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace BaboJUPulse.Tray;

/// <summary>
/// Shared window wiring for the Add account chooser, provider enrollment dialogs, and
/// the standalone Rebind dialog. It owns header drag, Escape and close handling, focus
/// cues and initial focus, and the Details disclosure lifetime. One instance is attached
/// per dialog and disposed when the window closes.
/// </summary>
internal sealed class EnrollmentDialogChrome : IDisposable
{
    private readonly Window _window;
    private readonly Border _headerBar;
    private readonly EnrollmentDetailsController _details;
    private readonly Action _cancel;
    private readonly Func<FrameworkElement?> _focusInitial;
    private readonly KeyEventHandler _previewKeyDown;
    private readonly MouseButtonEventHandler _headerMouseDown;
    private readonly RoutedEventHandler _loadedHandler;
    private readonly DependencyPropertyChangedEventHandler _visibleChangedHandler;
    private readonly EventHandler _closedHandler;
    private bool _focusScheduled;
    private bool _disposed;

    internal EnrollmentDialogChrome(
        Window window,
        Border headerBar,
        Expander detailsExpander,
        ScrollViewer detailsScrollViewer,
        TextBlock detailsOverflowHint,
        Action cancel,
        Func<FrameworkElement?> focusInitial)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(headerBar);
        ArgumentNullException.ThrowIfNull(detailsExpander);
        ArgumentNullException.ThrowIfNull(detailsScrollViewer);
        ArgumentNullException.ThrowIfNull(detailsOverflowHint);
        ArgumentNullException.ThrowIfNull(cancel);
        ArgumentNullException.ThrowIfNull(focusInitial);

        _window = window;
        _headerBar = headerBar;
        _details = new EnrollmentDetailsController(detailsExpander, detailsScrollViewer, detailsOverflowHint);
        _cancel = cancel;
        _focusInitial = focusInitial;
        _previewKeyDown = OnPreviewKeyDown;
        _headerMouseDown = OnHeaderMouseLeftButtonDown;
        _loadedHandler = OnLoaded;
        _visibleChangedHandler = OnVisibleChanged;
        _closedHandler = OnClosed;

        _window.PreviewKeyDown += _previewKeyDown;
        _window.Loaded += _loadedHandler;
        _window.IsVisibleChanged += _visibleChangedHandler;
        _window.Closed += _closedHandler;
        _headerBar.MouseLeftButtonDown += _headerMouseDown;
    }

    internal void ResetDetailsForProviderChange() => _details.ResetForProviderChange();

    internal void CollapseDetails() => _details.Collapse();

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _window.PreviewKeyDown -= _previewKeyDown;
        _window.Loaded -= _loadedHandler;
        _window.IsVisibleChanged -= _visibleChangedHandler;
        _window.Closed -= _closedHandler;
        _headerBar.MouseLeftButtonDown -= _headerMouseDown;
        _details.Dispose();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Handled || e.Key != Key.Escape)
        {
            return;
        }

        e.Handled = true;
        if (e.IsRepeat)
        {
            return;
        }

        _cancel();
    }

    private void OnHeaderMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || e.ClickCount != 1)
        {
            return;
        }

        if (SettingsVisualTree.FindAncestor<Button>(e.OriginalSource as DependencyObject) is not null)
        {
            return;
        }

        try
        {
            _window.DragMove();
        }
        catch (InvalidOperationException)
        {
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => ScheduleInitialFocus();

    private void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_window.IsVisible)
        {
            ScheduleInitialFocus();
        }
    }

    private void ScheduleInitialFocus()
    {
        if (!_window.IsVisible || _focusScheduled)
        {
            return;
        }

        _focusScheduled = true;
        _ = _window.Dispatcher.InvokeAsync(
            () =>
            {
                _focusScheduled = false;
                if (_disposed || !_window.IsVisible)
                {
                    return;
                }

                SettingsFocusCues.SuppressForProgrammaticFocus(_window);
                var target = _focusInitial();
                _ = target?.Focus();
            },
            DispatcherPriority.Input);
    }

    private void OnClosed(object? sender, EventArgs e) => Dispose();
}
