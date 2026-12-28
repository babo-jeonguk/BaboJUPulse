using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using BaboJUPulse.Core.Presentation.Settings;
using BaboJUPulse.Tray.SharedUi;

namespace BaboJUPulse.Tray.Settings;

/// <summary>
/// Pointer press/drag support for one Settings threshold slider. Presses on the fixed
/// visual track jump and drag through the slider's legal bounds; thumb-origin presses
/// remain on the native Thumb drag path. Only the primary mouse stream is subscribed;
/// WPF promotion supplies pen/touch pointer input through that same stream.
/// </summary>
internal sealed class SettingsSliderPointerDragBehavior : IDisposable
{
    private readonly SettingsDialog _dialog;
    private readonly Slider _slider;
    private bool _activeDrag;
    private bool _disposed;

    internal SettingsSliderPointerDragBehavior(SettingsDialog dialog, Slider slider)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        ArgumentNullException.ThrowIfNull(slider);
        _dialog = dialog;
        _slider = slider;
        slider.PreviewMouseLeftButtonDown += OnPreviewMouseLeftButtonDown;
        slider.PreviewMouseMove += OnPreviewMouseMove;
        slider.PreviewMouseLeftButtonUp += OnPreviewMouseLeftButtonUp;
        slider.LostMouseCapture += OnLostMouseCapture;
        slider.IsEnabledChanged += OnIsEnabledChanged;
        slider.Unloaded += OnSliderUnloaded;
        dialog.Deactivated += OnDialogDeactivated;
    }

    internal bool CancelActivePointerDrag()
    {
        if (!_activeDrag)
        {
            return false;
        }

        _activeDrag = false;
        if (_slider.IsMouseCaptured)
        {
            _slider.ReleaseMouseCapture();
        }

        return true;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _ = CancelActivePointerDrag();
        _slider.PreviewMouseLeftButtonDown -= OnPreviewMouseLeftButtonDown;
        _slider.PreviewMouseMove -= OnPreviewMouseMove;
        _slider.PreviewMouseLeftButtonUp -= OnPreviewMouseLeftButtonUp;
        _slider.LostMouseCapture -= OnLostMouseCapture;
        _slider.IsEnabledChanged -= OnIsEnabledChanged;
        _slider.Unloaded -= OnSliderUnloaded;
        _dialog.Deactivated -= OnDialogDeactivated;
    }

    private void OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_disposed || _activeDrag || e.ChangedButton != MouseButton.Left ||
            e.LeftButton != MouseButtonState.Pressed || !_dialog.RootGrid.IsEnabled ||
            !_slider.IsEnabled || !_slider.IsLoaded || !_dialog.IsLoaded ||
            Mouse.Captured is not null)
        {
            return;
        }

        if (!TryGetArrangeGeometry(out var track, out var thumb) ||
            track is null || thumb is null ||
            IsThumbSource(e.OriginalSource, thumb))
        {
            return;
        }

        if (!_slider.CaptureMouse())
        {
            return;
        }

        _activeDrag = true;
        e.Handled = true;
        if (!_slider.IsKeyboardFocused)
        {
            _ = _slider.Focus();
        }

        if (!CanContinueDrag(out track, out thumb) || track is null || thumb is null)
        {
            _ = CancelActivePointerDrag();
            return;
        }

        if (TryMapPointer(track, thumb, e.GetPosition(track).X, out var value))
        {
            ApplyValue(value);
        }
        else
        {
            _ = CancelActivePointerDrag();
        }
    }

    private void OnPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_activeDrag)
        {
            return;
        }

        e.Handled = true;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _ = CancelActivePointerDrag();
            return;
        }

        if (!CanContinueDrag(out var track, out var thumb) || track is null || thumb is null ||
            !TryMapPointer(track, thumb, e.GetPosition(track).X, out var value))
        {
            _ = CancelActivePointerDrag();
            return;
        }

        ApplyValue(value);
    }

    private void OnPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_activeDrag)
        {
            return;
        }

        e.Handled = true;
        if (CanContinueDrag(out var track, out var thumb) && track is not null && thumb is not null &&
            TryMapPointer(track, thumb, e.GetPosition(track).X, out var value))
        {
            ApplyValue(value);
        }

        _ = CancelActivePointerDrag();
    }

    private void OnLostMouseCapture(object sender, MouseEventArgs e) =>
        _ = CancelActivePointerDrag();

    private void OnIsEnabledChanged(object? sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is false)
        {
            _ = CancelActivePointerDrag();
        }
    }

    private void OnSliderUnloaded(object sender, RoutedEventArgs e) =>
        _ = CancelActivePointerDrag();

    private void OnDialogDeactivated(object? sender, EventArgs e) =>
        _ = CancelActivePointerDrag();

    private bool CanContinueDrag(out Track? track, out Thumb? thumb)
    {
        track = null;
        thumb = null;
        if (_disposed || !_activeDrag || !_slider.IsMouseCaptured ||
            !_slider.IsEnabled || !_dialog.RootGrid.IsEnabled ||
            !_slider.IsLoaded || !_dialog.IsLoaded)
        {
            return false;
        }

        return TryGetArrangeGeometry(out track, out thumb);
    }

    private bool TryGetArrangeGeometry(out Track? track, out Thumb? thumb)
    {
        track = _slider.Template?.FindName("PART_Track", _slider) as Track;
        thumb = track?.Thumb;
        return track is not null && thumb is not null &&
            track.ActualWidth > 0d &&
            thumb.ActualWidth > 0d &&
            track.ActualWidth > thumb.ActualWidth;
    }

    private static bool IsThumbSource(object originalSource, Thumb thumb) =>
        originalSource is DependencyObject source &&
        DialogVisualTree.FindAncestor<Thumb>(source) is { } ancestor &&
        ReferenceEquals(ancestor, thumb);

    private bool TryMapPointer(Track track, Thumb thumb, double pointerX, out double value) =>
        SettingsSliderPointerMap.TryMapToValue(
            pointerX,
            track.ActualWidth,
            thumb.ActualWidth,
            track.IsDirectionReversed,
            track.Minimum,
            track.Maximum,
            _slider.Minimum,
            _slider.Maximum,
            _slider.TickFrequency,
            _slider.IsSnapToTickEnabled,
            out value);

    private void ApplyValue(double value)
    {
        if (Math.Abs(_slider.Value - value) > double.Epsilon)
        {
            _slider.SetCurrentValue(RangeBase.ValueProperty, value);
        }
    }
}
