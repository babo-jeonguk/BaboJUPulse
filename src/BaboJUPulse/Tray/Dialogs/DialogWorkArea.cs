using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace BaboJUPulse.Tray.Dialogs;

/// <summary>
/// Keeps a secondary tray dialog inside the selected monitor work area. The computed
/// bounds use the same DIP conversion as the **Tray Popup** so mixed-DPI monitors and
/// negative origins behave consistently. Ordinary <see cref="Attach"/> callers are
/// clamp-only; <see cref="AttachCentered"/> explicitly opts a dialog into centering on
/// the original tray owner's monitor work area for each show, while later DPI changes
/// only clamp it.
/// </summary>
internal static class DialogWorkArea
{
    private const double UnboundedDesiredHeight = 1_000_000;
    private static readonly ConditionalWeakTable<Window, PlacementState> States = new();

    internal static void Attach(Window window) => AttachCore(window, centerOnOwnerMonitor: false);

    internal static void AttachCentered(Window window) => AttachCore(window, centerOnOwnerMonitor: true);

    private static void AttachCore(Window window, bool centerOnOwnerMonitor)
    {
        ArgumentNullException.ThrowIfNull(window);
        var state = new PlacementState(centerOnOwnerMonitor);
        if (!States.TryAdd(window, state))
        {
            return;
        }

        window.SourceInitialized += (_, _) => OnSourceInitialized(window, state);
        window.Loaded += (_, _) => OnLoaded(window, state);
        window.DpiChanged += (_, _) => OnDpiChanged(window, state);
        if (state.Center)
        {
            window.IsVisibleChanged += (_, _) => OnVisibleChanged(window, state);
            window.SizeChanged += (_, _) => OnSizeChanged(window, state);
        }
    }

    private static void OnSourceInitialized(Window window, PlacementState state)
    {
        Clamp(window);
        if (state.Center)
        {
            state.CenterForCurrentShow = true;
            ScheduleCenter(window, state);
        }
    }

    private static void OnLoaded(Window window, PlacementState state)
    {
        Clamp(window);
        if (state.Center && state.CenterForCurrentShow)
        {
            ScheduleCenter(window, state);
        }
    }

    private static void OnDpiChanged(Window window, PlacementState state)
    {
        Clamp(window);
        if (state.Center && state.CenterForCurrentShow)
        {
            ScheduleCenter(window, state);
        }
    }

    private static void OnVisibleChanged(Window window, PlacementState state)
    {
        if (!state.Center || !window.IsVisible)
        {
            return;
        }

        state.CenterForCurrentShow = true;
        Clamp(window);
        ScheduleCenter(window, state);
    }

    private static void OnSizeChanged(Window window, PlacementState state)
    {
        if (state.Center && state.CenterForCurrentShow && window.IsVisible)
        {
            ScheduleCenter(window, state);
        }
    }

    private static void ScheduleCenter(Window window, PlacementState state)
    {
        if (state.CenterScheduled)
        {
            return;
        }

        state.CenterScheduled = true;
        _ = window.Dispatcher.InvokeAsync(
            () =>
            {
                state.CenterScheduled = false;
                if (!state.Center ||
                    !state.CenterForCurrentShow ||
                    !window.IsVisible)
                {
                    return;
                }

                if (TryCenter(window))
                {
                    state.CenterForCurrentShow = false;
                }
            },
            DispatcherPriority.Loaded);
    }

    private static bool TryCenter(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero || window.ActualWidth <= 0)
        {
            return false;
        }

        var ownerHandle = window.Owner is { } owner
            ? new WindowInteropHelper(owner).Handle
            : IntPtr.Zero;
        var width = ResolveWidth(window);
        if (width <= 0)
        {
            return false;
        }

        var maximum = TrayPopupPositioner.CalculateCenteredForDialog(
            ownerHandle,
            handle,
            width,
            UnboundedDesiredHeight);
        window.MaxWidth = Math.Max(1, maximum.Width);
        window.MaxHeight = Math.Max(1, maximum.Height);
        if (!double.IsNaN(window.Width) && window.Width > window.MaxWidth)
        {
            window.Width = window.MaxWidth;
        }

        window.UpdateLayout();
        var height = ResolveHeight(window);
        if (height <= 0 || window.ActualWidth <= 0)
        {
            return false;
        }

        var centered = TrayPopupPositioner.CalculateCenteredForDialog(
            ownerHandle,
            handle,
            ResolveWidth(window),
            height);
        window.Left = centered.Left;
        window.Top = centered.Top;
        return true;
    }

    private static void Clamp(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var bounds = TrayPopupPositioner.CalculateForWindow(
            handle,
            ResolveWidth(window),
            UnboundedDesiredHeight);
        window.MaxWidth = Math.Max(1, bounds.Width);
        window.MaxHeight = Math.Max(1, bounds.Height);
        if (window.Width > window.MaxWidth)
        {
            window.Width = window.MaxWidth;
        }
    }

    private static double ResolveWidth(Window window) =>
        double.IsNaN(window.Width) || window.Width <= 0
            ? Math.Max(window.ActualWidth, window.MinWidth)
            : window.Width;

    private static double ResolveHeight(Window window)
    {
        if (window.SizeToContent is SizeToContent.Height or SizeToContent.WidthAndHeight)
        {
            return window.ActualHeight;
        }

        var height = window.Height;
        return double.IsNaN(height) || height <= 0
            ? Math.Max(window.ActualHeight, window.MinHeight)
            : height;
    }

    private sealed class PlacementState
    {
        internal PlacementState(bool center)
        {
            Center = center;
        }

        internal bool Center { get; }

        internal bool CenterForCurrentShow { get; set; }

        internal bool CenterScheduled { get; set; }
    }
}
