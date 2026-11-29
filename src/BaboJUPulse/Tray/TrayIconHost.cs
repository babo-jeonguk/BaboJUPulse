using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using BaboJUPulse.Infrastructure;

namespace BaboJUPulse.Tray;

/// <summary>
/// Owns the notification-area icon, its callback window, and its menu. The icon is
/// registered with the documented Shell_NotifyIcon API and re-added on the shell's
/// TaskbarCreated broadcast, which restores a single icon after an Explorer restart.
/// Registration failure is explicit so startup can close instead of leaving an
/// inaccessible background process.
/// </summary>
internal sealed class TrayIconHost : IDisposable
{
    private readonly HwndSource _source;
    private readonly ContextMenu _menu;
    private readonly Action _open;
    private readonly Action _exit;
    private readonly uint _taskbarCreatedMessage;
    private readonly IntPtr _largeIcon;
    private readonly IntPtr _smallIcon;
    private string _tip = "BaboJUPulse";
    private bool _iconAdded;
    private bool _disposed;

    public TrayIconHost(Action open, Action exit)
    {
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(exit);

        _open = open;
        _exit = exit;
        _taskbarCreatedMessage = NativeMethods.RegisterWindowMessage("TaskbarCreated");
        _source = CreateCallbackWindow();
        _source.AddHook(WindowProcedure);
        _menu = CreateMenu();
        (_largeIcon, _smallIcon) = LoadIconHandles();

        if (!EnsureIcon())
        {
            var error = Marshal.GetLastWin32Error();
            Dispose();
            throw new InvalidOperationException(
                "The notification-area icon could not be created.",
                new System.ComponentModel.Win32Exception(error));
        }
    }

    public void UpdateTooltip(string text)
    {
        if (_disposed)
        {
            return;
        }

        _tip = text.Length > 127 ? text[..127] : text;
        var data = CreateData(NativeMethods.NotifyIconTip | NativeMethods.NotifyIconShowTip);
        _ = NativeMethods.ShellNotifyIcon(NativeMethods.NotifyIconModify, ref data);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_iconAdded)
        {
            var data = CreateData(0);
            _ = NativeMethods.ShellNotifyIcon(NativeMethods.NotifyIconDelete, ref data);
            _iconAdded = false;
        }

        _menu.Items.Clear();
        _source.RemoveHook(WindowProcedure);
        _source.Dispose();
        DestroyIcon(_largeIcon);
        DestroyIcon(_smallIcon);
    }

    private static HwndSource CreateCallbackWindow()
    {
        var parameters = new HwndSourceParameters("BaboJUPulseTray")
        {
            WindowStyle = NativeMethods.WindowStylePopup,
            ExtendedWindowStyle = unchecked((int)NativeMethods.WindowStyleExtendedToolWindow),
            PositionX = -32000,
            PositionY = -32000,
            Width = 1,
            Height = 1,
        };

        return new HwndSource(parameters);
    }

    private ContextMenu CreateMenu()
    {
        var menu = new ContextMenu { Placement = PlacementMode.MousePoint };
        var openItem = new MenuItem { Header = "Open BaboJUPulse" };
        openItem.Click += (_, _) => _open();
        var exitItem = new MenuItem { Header = "Exit" };
        exitItem.Click += (_, _) => _exit();
        menu.Items.Add(openItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(exitItem);
        return menu;
    }

    private static (IntPtr Large, IntPtr Small) LoadIconHandles()
    {
        var processPath = Environment.ProcessPath ??
            throw new InvalidOperationException("The process path is unavailable for tray icon loading.");

        var count = NativeMethods.ExtractIconEx(processPath, 0, out var large, out var small, 1);
        if (count == 0 || (large == IntPtr.Zero && small == IntPtr.Zero))
        {
            throw new InvalidOperationException("The application icon could not be loaded for the tray icon.");
        }

        return (large, small);
    }

    private static void DestroyIcon(IntPtr icon)
    {
        if (icon != IntPtr.Zero)
        {
            _ = NativeMethods.DestroyIcon(icon);
        }
    }

    private bool EnsureIcon()
    {
        var data = CreateData(
            NativeMethods.NotifyIconMessage |
            NativeMethods.NotifyIconIcon |
            NativeMethods.NotifyIconTip |
            NativeMethods.NotifyIconShowTip);

        if (NativeMethods.ShellNotifyIcon(NativeMethods.NotifyIconModify, ref data))
        {
            _iconAdded = true;
            return true;
        }

        if (!NativeMethods.ShellNotifyIcon(NativeMethods.NotifyIconAdd, ref data))
        {
            return false;
        }

        data.TimeoutOrVersion = NativeMethods.NotifyIconVersion;
        _ = NativeMethods.ShellNotifyIcon(NativeMethods.NotifyIconSetVersion, ref data);
        _iconAdded = true;
        return true;
    }

    private NativeMethods.NotifyIconData CreateData(uint flags)
    {
        var data = new NativeMethods.NotifyIconData
        {
            Size = (uint)Marshal.SizeOf<NativeMethods.NotifyIconData>(),
            Window = _source.Handle,
            Id = 1,
            Flags = flags,
            CallbackMessage = NativeMethods.TrayCallbackMessage,
            Icon = _smallIcon != IntPtr.Zero ? _smallIcon : _largeIcon,
        };

        unsafe
        {
            WriteText(data.Tip, 128, _tip);
        }

        return data;
    }

    private static unsafe void WriteText(char* destination, int capacity, string value)
    {
        var length = Math.Min(value.Length, capacity - 1);
        for (var index = 0; index < length; index++)
        {
            destination[index] = value[index];
        }

        destination[length] = '\0';
    }

    private void ShowMenu()
    {
        _menu.Placement = PlacementMode.MousePoint;
        _menu.IsOpen = true;
    }

    private IntPtr WindowProcedure(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_taskbarCreatedMessage != 0 && message == (int)_taskbarCreatedMessage)
        {
            _iconAdded = false;
            _ = EnsureIcon();
            handled = true;
            return IntPtr.Zero;
        }

        if (message != NativeMethods.TrayCallbackMessage)
        {
            return IntPtr.Zero;
        }

        var mouseMessage = (int)lParam.ToInt64();
        switch (mouseMessage)
        {
            case NativeMethods.NotifyIconSelect:
            case NativeMethods.NotifyIconKeySelect:
            case NativeMethods.WindowMessageLeftButtonUp:
                _open();
                break;
            case NativeMethods.WindowMessageContextMenu:
            case NativeMethods.WindowMessageRightButtonUp:
                ShowMenu();
                break;
        }

        handled = true;
        return IntPtr.Zero;
    }
}
