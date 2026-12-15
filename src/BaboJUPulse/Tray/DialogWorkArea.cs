using System.Windows;
using System.Windows.Interop;

namespace BaboJUPulse.Tray;

/// <summary>
/// Keeps a secondary tray dialog inside the selected monitor work area. The computed
/// bounds use the same DIP conversion as the **Tray Popup** so mixed-DPI monitors and
/// negative origins behave consistently.
/// </summary>
internal static class DialogWorkArea
{
    private const double UnboundedDesiredHeight = 1_000_000;

    internal static WindowThemeHelper? ThemeHelper { get; set; }

    internal static void Attach(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        window.SourceInitialized += (_, _) =>
        {
            Clamp(window);
            ThemeHelper?.Attach(window, isFlyout: false);
        };
        window.Loaded += (_, _) => Clamp(window);
        window.DpiChanged += (_, _) => Clamp(window);
    }

    private static void Clamp(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var width = double.IsNaN(window.Width) || window.Width <= 0
            ? Math.Max(window.ActualWidth, window.MinWidth)
            : window.Width;
        var bounds = TrayPopupPositioner.CalculateForWindow(
            handle,
            width,
            UnboundedDesiredHeight);
        window.MaxWidth = Math.Max(1, bounds.Width);
        window.MaxHeight = Math.Max(1, bounds.Height);
        if (window.Width > window.MaxWidth)
        {
            window.Width = window.MaxWidth;
        }
    }
}
