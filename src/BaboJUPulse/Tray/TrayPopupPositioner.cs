using System.Runtime.InteropServices;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Infrastructure;

namespace BaboJUPulse.Tray;

internal static class TrayPopupPositioner
{
    private const double Margin = 12.0;
    private const double DefaultDpi = 96.0;

    public static PopupPosition Calculate(double popupWidth, double popupHeight)
    {
        if (!NativeMethods.GetCursorPos(out var cursor))
        {
            return CalculateForPrimaryWorkArea(popupWidth, popupHeight);
        }

        var monitor = NativeMethods.MonitorFromPoint(cursor, NativeMethods.MonitorDefaultToNearest);
        if (monitor == IntPtr.Zero)
        {
            return CalculateForPrimaryWorkArea(popupWidth, popupHeight);
        }

        var monitorInfo = new NativeMethods.MonitorInfo
        {
            Size = (uint)Marshal.SizeOf<NativeMethods.MonitorInfo>(),
        };
        if (!NativeMethods.GetMonitorInfo(monitor, ref monitorInfo))
        {
            return CalculateForPrimaryWorkArea(popupWidth, popupHeight);
        }

        var scale = GetDpiScale(monitor);
        var work = monitorInfo.Work;
        return PopupPlacement.CalculateBottomRight(
            work.Left / scale,
            work.Top / scale,
            (work.Right - work.Left) / scale,
            (work.Bottom - work.Top) / scale,
            popupWidth,
            popupHeight,
            Margin);
    }

    private static PopupPosition CalculateForPrimaryWorkArea(double popupWidth, double popupHeight)
    {
        var workArea = System.Windows.SystemParameters.WorkArea;
        return PopupPlacement.CalculateBottomRight(
            workArea.Left,
            workArea.Top,
            workArea.Width,
            workArea.Height,
            popupWidth,
            popupHeight,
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
