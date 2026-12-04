using System.Runtime.InteropServices;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Infrastructure;

namespace BaboJUPulse.Tray;

internal static class TrayPopupPositioner
{
    private const double Margin = 12.0;
    private const double DefaultDpi = 96.0;

    public static PopupBounds Calculate(double desiredWidth, double desiredHeight)
    {
        if (!NativeMethods.GetCursorPos(out var cursor))
        {
            return CalculateForPrimaryWorkArea(desiredWidth, desiredHeight);
        }

        var monitor = NativeMethods.MonitorFromPoint(cursor, NativeMethods.MonitorDefaultToNearest);
        return monitor == IntPtr.Zero
            ? CalculateForPrimaryWorkArea(desiredWidth, desiredHeight)
            : CalculateForMonitor(monitor, desiredWidth, desiredHeight);
    }

    public static PopupBounds CalculateForWindow(nint windowHandle, double desiredWidth, double desiredHeight)
    {
        var monitor = windowHandle == 0
            ? IntPtr.Zero
            : NativeMethods.MonitorFromWindow(windowHandle, NativeMethods.MonitorDefaultToNearest);
        return monitor == IntPtr.Zero
            ? CalculateForPrimaryWorkArea(desiredWidth, desiredHeight)
            : CalculateForMonitor(monitor, desiredWidth, desiredHeight);
    }

    private static PopupBounds CalculateForPrimaryWorkArea(double desiredWidth, double desiredHeight)
    {
        var workArea = System.Windows.SystemParameters.WorkArea;
        return PopupPlacement.CalculateWithinWorkArea(
            workArea.Left,
            workArea.Top,
            workArea.Width,
            workArea.Height,
            desiredWidth,
            desiredHeight,
            Margin);
    }

    private static PopupBounds CalculateForMonitor(
        IntPtr monitor,
        double desiredWidth,
        double desiredHeight)
    {
        var monitorInfo = new NativeMethods.MonitorInfo
        {
            Size = (uint)Marshal.SizeOf<NativeMethods.MonitorInfo>(),
        };
        if (!NativeMethods.GetMonitorInfo(monitor, ref monitorInfo))
        {
            return CalculateForPrimaryWorkArea(desiredWidth, desiredHeight);
        }

        var scale = GetDpiScale(monitor);
        var work = monitorInfo.Work;
        return PopupPlacement.CalculateWithinWorkArea(
            work.Left / scale,
            work.Top / scale,
            (work.Right - work.Left) / scale,
            (work.Bottom - work.Top) / scale,
            desiredWidth,
            desiredHeight,
            Margin);
    }

    private static double GetDpiScale(IntPtr monitor)
    {
        if (NativeMethods.GetDpiForMonitor(
                monitor,
                NativeMethods.MonitorDpiTypeEffective,
                out var dpiX,
                out _) == 0 &&
            dpiX > 0)
        {
            return dpiX / DefaultDpi;
        }

        return 1.0;
    }
}
