using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using BaboJUPulse.Tray.SharedUi;

namespace BaboJUPulse.Tray.Enrollment;

/// <summary>
/// Shared window wiring for the Add account chooser, provider enrollment dialogs, and
/// the standalone Rebind dialog. It owns header drag, Escape and close handling, focus
/// cues and initial focus, and the Details disclosure lifetime. One instance is attached
/// per dialog and disposed when the window closes.
/// </summary>
internal sealed class EnrollmentDialogChrome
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
    private bool _detached;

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

    internal void Detach()
    {
        if (_detached)
        {
            return;
        }

        _detached = true;
        _window.PreviewKeyDown -= _previewKeyDown;
        _window.Loaded -= _loadedHandler;
        _window.IsVisibleChanged -= _visibleChangedHandler;
        _window.Closed -= _closedHandler;
        _headerBar.MouseLeftButtonDown -= _headerMouseDown;
        _details.Detach();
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
        if (e.ChangedButton != MouseButton.Left ||
            e.ClickCount != 1 ||
            e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        if (DialogVisualTree.FindAncestor<Button>(e.OriginalSource as DependencyObject) is not null)
        {
            return;
        }

        try
        {
            _window.DragMove();
        }
        catch (InvalidOperationException exception)
        {
            Trace.TraceWarning(
                "BaboJUPulse dialog header drag was not started for " +
                _window.GetType().Name +
                " because the pointer button was released or the window was not ready (" +
                exception.GetType().Name +
                "); the dialog remains open.");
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
                if (_detached || !_window.IsVisible)
                {
                    return;
                }

                DialogFocusCues.SuppressForProgrammaticFocus(_window);
                var target = _focusInitial();
                _ = target?.Focus();
            },
            DispatcherPriority.Input);
    }

    private void OnClosed(object? sender, EventArgs e) => Detach();
}
