using BaboJUPulse.TaskbarNativeHostPoc.Core;

namespace BaboJUPulse.TaskbarNativeHostPoc;

internal sealed record TaskbarSnapshot(
    nint Handle,
    PixelRect Bounds,
    uint Dpi,
    bool IsAutoHide,
    bool IsVertical);

internal static class TaskbarDiscovery
{
    private const string PrimaryTaskbarClass = "Shell_TrayWnd";
    private const string SecondaryTaskbarClass = "Shell_SecondaryTrayWnd";

    public static bool TryFind(out TaskbarSnapshot? snapshot)
    {
        snapshot = null;

        var handle = FindTaskbar();
        if (handle == 0
            || !NativeMethods.IsWindow(handle)
            || !NativeMethods.TryGetWindowRect(handle, out var bounds)
            || bounds.IsEmpty)
        {
            return false;
        }

        var dpi = NativeMethods.GetDpiForWindow(handle);
        if (dpi == 0)
        {
            dpi = 96;
        }

        snapshot = new TaskbarSnapshot(
            handle,
            bounds,
            dpi,
            NativeMethods.IsAutoHideEnabled(),
            IsVertical: bounds.Height > bounds.Width);
        return true;
    }

    public static nint FindTaskbar()
    {
        var primary = NativeMethods.FindWindow(PrimaryTaskbarClass, null);
        if (primary != 0)
        {
            return primary;
        }

        return NativeMethods.FindWindow(SecondaryTaskbarClass, null);
    }

    public static nint FindTrayWindow(nint taskbar) =>
        NativeMethods.FindWindowEx(taskbar, 0, "TrayNotifyWnd", null);
}
