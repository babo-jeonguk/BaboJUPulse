using System.Runtime.InteropServices;

namespace BaboJUPulse.Infrastructure;

/// <summary>
/// Single boundary for the documented Windows APIs used by the walking skeleton.
/// </summary>
internal static partial class NativeMethods
{
    internal const ushort AllProcessorGroups = 0xFFFF;
    internal const uint MonitorDefaultToNearest = 2;
    internal const int MonitorDpiTypeEffective = 0;
    internal const int WindowLongExtendedStyle = -20;
    internal const long WindowStyleExtendedToolWindow = 0x00000080;
    internal const int WindowStylePopup = unchecked((int)0x80000000);
    internal const uint TrayCallbackMessage = 0x8001;
    internal const int VirtualKeyLeftButton = 0x01;
    internal const int VirtualKeyRightButton = 0x02;
    internal const int VirtualKeyMiddleButton = 0x04;

    internal const uint NotifyIconAdd = 0;
    internal const uint NotifyIconModify = 1;
    internal const uint NotifyIconDelete = 2;
    internal const uint NotifyIconSetVersion = 4;
    internal const uint NotifyIconVersion = 4;
    internal const uint NotifyIconMessage = 0x00000001;
    internal const uint NotifyIconIcon = 0x00000002;
    internal const uint NotifyIconTip = 0x00000004;
    internal const uint NotifyIconFlagInfo = 0x00000010;
    internal const uint NotifyIconFlagRealtime = 0x00000040;
    internal const uint NotifyIconShowTip = 0x00000080;
    internal const uint NotifyIconInfoFlagInfo = 0x00000001;
    internal const uint NotifyIconInfoFlagWarning = 0x00000002;
    internal const uint NotifyIconInfoFlagRespectQuietTime = 0x00000080;
    internal const int NotifyIconSelect = 0x0400;
    internal const int NotifyIconKeySelect = 0x0401;
    internal const int NotifyIconBalloonUserClick = 0x0405;
    internal const int WindowMessageEnable = 0x000A;
    internal const int WindowMessageLeftButtonUp = 0x0202;
    internal const int WindowMessageRightButtonUp = 0x0205;
    internal const int WindowMessageContextMenu = 0x007B;
    internal const int WindowMessageSettingChange = 0x001A;
    internal const int WindowMessageThemeChanged = 0x031A;
    internal const uint DwmAttributeUseImmersiveDarkMode = 20;
    internal const uint DwmAttributeWindowCornerPreference = 33;
    internal const uint DwmAttributeBorderColor = 34;
    internal const uint DwmWindowCornerDefault = 0;
    internal const uint DwmWindowCornerRound = 2;
    internal const uint DwmColorDefault = 0xFFFFFFFF;

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetSystemTimes(
        out NativeFileTime idleTime,
        out NativeFileTime kernelTime,
        out NativeFileTime userTime);

    [LibraryImport("kernel32.dll")]
    internal static partial ushort GetActiveProcessorGroupCount();

    [LibraryImport("kernel32.dll")]
    internal static partial uint GetActiveProcessorCount(ushort groupNumber);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    [LibraryImport("user32.dll")]
    internal static partial IntPtr MonitorFromPoint(NativePoint point, uint flags);

    [LibraryImport("user32.dll")]
    internal static partial IntPtr MonitorFromWindow(IntPtr window, uint flags);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetCursorPos(out NativePoint point);

    [LibraryImport("user32.dll")]
    internal static partial short GetAsyncKeyState(int virtualKey);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool IsWindowEnabled(IntPtr window);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo monitorInfo);

    [LibraryImport("shcore.dll")]
    internal static partial int GetDpiForMonitor(
        IntPtr monitor,
        int dpiType,
        out uint dpiX,
        out uint dpiY);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    internal static partial IntPtr GetWindowLongPtr(IntPtr window, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    internal static partial IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr newValue);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
    internal static partial int GetWindowLong32(IntPtr window, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    internal static partial int SetWindowLong32(IntPtr window, int index, int newValue);

    [LibraryImport("user32.dll", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial uint RegisterWindowMessage(string message);

    [LibraryImport("shell32.dll", EntryPoint = "Shell_NotifyIconW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool ShellNotifyIcon(uint message, ref NotifyIconData data);

    [LibraryImport("shell32.dll", EntryPoint = "ExtractIconExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    internal static partial uint ExtractIconEx(
        string file,
        int iconIndex,
        out IntPtr largeIcon,
        out IntPtr smallIcon,
        uint iconCount);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool DestroyIcon(IntPtr icon);

    [LibraryImport("dwmapi.dll")]
    internal static partial int DwmSetWindowAttribute(nint hwnd, uint attribute, in uint value, uint size);

    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeFileTime
    {
        public uint LowDateTime;
        public uint HighDateTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhysical;
        public ulong AvailablePhysical;
        public ulong TotalPageFile;
        public ulong AvailablePageFile;
        public ulong TotalVirtual;
        public ulong AvailableVirtual;
        public ulong AvailableExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MonitorInfo
    {
        public uint Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct NotifyIconData
    {
        public uint Size;
        public IntPtr Window;
        public uint Id;
        public uint Flags;
        public uint CallbackMessage;

        public IntPtr Icon;

        public fixed char Tip[128];

        public uint State;
        public uint StateMask;

        public fixed char Info[256];

        public uint TimeoutOrVersion;

        public fixed char InfoTitle[64];

        public uint InfoFlags;
        public Guid ItemGuid;
    }
}
