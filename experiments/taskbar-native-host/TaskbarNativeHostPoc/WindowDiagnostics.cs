using System.Runtime.InteropServices;

namespace BaboJUPulse.TaskbarNativeHostPoc;

internal static class WindowDiagnostics
{
    public static string Describe(nint window, nint taskbar)
    {
        if (window == 0)
        {
            return "hwnd=0x0";
        }

        var style = (ulong)NativeMethods.GetWindowLongPtr(window, NativeMethods.GwlStyle).ToInt64();
        var extendedStyle =
            (ulong)NativeMethods.GetWindowLongPtr(window, NativeMethods.GwlExStyle).ToInt64();
        var parent = NativeMethods.GetParent(window);
        var owner = NativeMethods.GetWindow(window, NativeMethods.GwOwner);
        var ancestorParent = NativeMethods.GetAncestor(window, NativeMethods.GaParent);
        var root = NativeMethods.GetAncestor(window, NativeMethods.GaRoot);
        var rootOwner = NativeMethods.GetAncestor(window, NativeMethods.GaRootOwner);
        var threadId = NativeMethods.GetWindowThreadProcessId(window, out var processId);
        var rect = NativeMethods.TryGetWindowRect(window, out var bounds)
            ? bounds.ToString()
            : "unavailable";

        return $"hwnd=0x{window.ToInt64():X} class={NativeMethods.ReadClassName(window)} "
            + $"title='{NativeMethods.ReadWindowText(window)}' pid={processId} thread={threadId} "
            + $"rect={rect} visible={NativeMethods.IsWindowVisible(window)} "
            + $"dpi={NativeMethods.GetDpiForWindow(window)} "
            + $"awareness=0x{NativeMethods.GetWindowDpiAwarenessContext(window).ToInt64():X} "
            + $"style=0x{style:X} exStyle=0x{extendedStyle:X} "
            + $"parent=0x{parent.ToInt64():X} owner=0x{owner.ToInt64():X} "
            + $"gaParent=0x{ancestorParent.ToInt64():X} root=0x{root.ToInt64():X} "
            + $"rootOwner=0x{rootOwner.ToInt64():X} isChildOfTaskbar={NativeMethods.IsChild(taskbar, window)}";
    }

    public static string DescribeForeground() =>
        Describe(NativeMethods.GetForegroundWindow(), 0);

    public static string DescribePoint(int x, int y)
    {
        var hit = NativeMethods.WindowFromPoint(new NativeMethods.NativePoint { X = x, Y = y });
        return FormattableString.Invariant(
            $"point=({x},{y}) hit=0x{hit.ToInt64():X} class={NativeMethods.ReadClassName(hit)}");
    }

    public static bool IsHostedBy(nint window, nint taskbar) =>
        window != 0
        && taskbar != 0
        && NativeMethods.GetAncestor(window, NativeMethods.GaParent) == taskbar;
}
