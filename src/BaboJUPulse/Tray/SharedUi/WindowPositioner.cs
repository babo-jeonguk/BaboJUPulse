using System.Runtime.InteropServices;
using BaboJUPulse.Core.Presentation.Popup;
using BaboJUPulse.SharedPlatform;

namespace BaboJUPulse.Tray.SharedUi;

internal static class WindowPositioner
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

    internal static double ClampPopupHeight(double height, double maximumHeight) =>
        Math.Min(maximumHeight, Math.Max(220, height));

    public static PopupBounds CalculateForWindow(nint windowHandle, double desiredWidth, double desiredHeight)
    {
        var monitor = windowHandle == 0
            ? IntPtr.Zero
            : NativeMethods.MonitorFromWindow(windowHandle, NativeMethods.MonitorDefaultToNearest);
        return monitor == IntPtr.Zero
            ? CalculateForPrimaryWorkArea(desiredWidth, desiredHeight)
            : CalculateForMonitor(monitor, desiredWidth, desiredHeight);
    }

    /// <summary>
    /// Centers a secondary dialog on the work area of the monitor nearest the original
    /// tray owner, falling back to the dialog monitor only when there is no owner and to
    /// the primary work area only when the monitor lookup fails.
    /// </summary>
    public static PopupBounds CalculateCenteredForDialog(
        nint ownerHandle,
        nint dialogHandle,
        double desiredWidth,
        double desiredHeight)
    {
        var monitor = ResolveDialogMonitor(ownerHandle, dialogHandle);
        if (monitor == IntPtr.Zero ||
            !TryGetMonitorWork(monitor, out var work, out var scale))
        {
            return CalculateCenteredForPrimaryWorkArea(desiredWidth, desiredHeight);
        }

        var pixels = PopupPlacement.CalculateCenteredOnMonitor(
            work.Left,
            work.Top,
            work.Right - work.Left,
            work.Bottom - work.Top,
            desiredWidth,
            desiredHeight,
            scale,
            Margin);
        return new PopupBounds(
            pixels.Left / scale,
            pixels.Top / scale,
            pixels.Width / scale,
            pixels.Height / scale);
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

    private static PopupBounds CalculateCenteredForPrimaryWorkArea(double desiredWidth, double desiredHeight)
    {
        var workArea = System.Windows.SystemParameters.WorkArea;
        return PopupPlacement.CalculateCenteredWithinWorkArea(
            workArea.Left,
            workArea.Top,
            workArea.Width,
            workArea.Height,
            desiredWidth,
            desiredHeight,
            Margin);
    }

    private static IntPtr ResolveDialogMonitor(nint ownerHandle, nint dialogHandle)
    {
        if (ownerHandle != 0)
        {
            return NativeMethods.MonitorFromWindow(ownerHandle, NativeMethods.MonitorDefaultToNearest);
        }

        return dialogHandle == 0
            ? IntPtr.Zero
            : NativeMethods.MonitorFromWindow(dialogHandle, NativeMethods.MonitorDefaultToNearest);
    }

    private static bool TryGetMonitorWork(
        IntPtr monitor,
        out NativeMethods.NativeRect work,
        out double scale)
    {
        work = default;
        scale = 1.0;
        var monitorInfo = new NativeMethods.MonitorInfo
        {
            Size = (uint)Marshal.SizeOf<NativeMethods.MonitorInfo>(),
        };
        if (!NativeMethods.GetMonitorInfo(monitor, ref monitorInfo))
        {
            return false;
        }

        work = monitorInfo.Work;
        scale = GetDpiScale(monitor);
        return true;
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
