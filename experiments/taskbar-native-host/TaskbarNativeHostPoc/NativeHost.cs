using System.ComponentModel;
using System.Runtime.InteropServices;
using BaboJUPulse.TaskbarNativeHostPoc.Core;

namespace BaboJUPulse.TaskbarNativeHostPoc;

internal enum HostStyle
{
    Popup,
    Child,
}

/// <summary>
/// A minimal app-owned native window. In native mode it draws the synthetic
/// readout with GDI; later slices host WPF content inside it. The window is
/// created hidden, reparented to the taskbar with SetParent, and only then
/// positioned and shown without activation.
/// </summary>
internal sealed class NativeHost : IDisposable
{
    private const string WindowClassName = "BaboJUPulse.TaskbarNativeHostPoc.Host";
    private const string WindowTitle = "BaboJUPulse Taskbar Native Host PoC";
    private const uint BackgroundColor = 0x00261812;
    private const uint TextColor = 0x00FFFFFF;

    private static readonly object RegistrySync = new();
    private static readonly Dictionary<nint, NativeHost> Instances = new();
    private static readonly WindowProcedureDelegate WindowProcedure = OnWindowMessage;
    private static bool _isClassRegistered;

    private readonly PocLog _log;
    private readonly HostStyle _hostStyle;
    private nint _handle;
    private nint _font;
    private uint _fontDpi;
    private int _cpuPercent;
    private int _ramPercent;
    private bool _isDisposed;

    private NativeHost(nint handle, PocLog log, HostStyle hostStyle)
    {
        _handle = handle;
        _log = log;
        _hostStyle = hostStyle;
    }

    public nint Handle => _handle;

    public bool IsAlive => _handle != 0 && NativeMethods.IsWindow(_handle);

    public static NativeHost Create(
        PocLog log,
        HostStyle hostStyle,
        nint owner,
        int width,
        int height)
    {
        EnsureClassRegistered();

        var style = hostStyle == HostStyle.Child
            ? NativeMethods.WsChild | NativeMethods.WsClipSiblings
            : NativeMethods.WsPopup | NativeMethods.WsClipSiblings;
        var extendedStyle = NativeMethods.WsExToolWindow | NativeMethods.WsExNoActivate;
        var instance = NativeMethods.GetModuleHandle(null);

        var handle = NativeMethods.CreateWindowEx(
            (uint)extendedStyle,
            WindowClassName,
            WindowTitle,
            (uint)style,
            0,
            0,
            width,
            height,
            owner,
            0,
            instance,
            0);

        if (handle == 0)
        {
            throw new Win32Exception(
                Marshal.GetLastWin32Error(),
                "Could not create the experimental host window.");
        }

        var host = new NativeHost(handle, log, hostStyle);
        lock (RegistrySync)
        {
            Instances[handle] = host;
        }

        log.Write(
            $"host:create hwnd=0x{handle.ToInt64():X} style={hostStyle} size={width}x{height}");
        return host;
    }

    public bool TryReparent(nint taskbar, out int error)
    {
        if (!IsAlive)
        {
            error = -1;
            return false;
        }

        Marshal.SetLastPInvokeError(0);
        var previousParent = NativeMethods.SetParent(_handle, taskbar);
        error = Marshal.GetLastPInvokeError();
        _log.Write(
            $"host:setparent hwnd=0x{_handle.ToInt64():X} taskbar=0x{taskbar.ToInt64():X} "
            + $"previousParent=0x{previousParent.ToInt64():X} error={error}");

        return error == 0;
    }

    public bool Place(PixelRect slot, nint parent)
    {
        if (!IsAlive)
        {
            return false;
        }

        var clientPoint = new NativeMethods.NativePoint
        {
            X = slot.Left,
            Y = slot.Top,
        };

        if (!NativeMethods.ScreenToClient(parent, ref clientPoint))
        {
            _log.Write(
                FormattableString.Invariant(
                    $"host:screen-to-client-failed error={Marshal.GetLastPInvokeError()}"));
            return false;
        }

        var placed = NativeMethods.SetWindowPos(
            _handle,
            NativeMethods.HwndTop,
            clientPoint.X,
            clientPoint.Y,
            slot.Width,
            slot.Height,
            NativeMethods.SwpNoActivate
                | NativeMethods.SwpShowWindow
                | NativeMethods.SwpNoOwnerZOrder);

        _log.Write(
            $"host:place hwnd=0x{_handle.ToInt64():X} screen={slot} "
            + $"client=({clientPoint.X},{clientPoint.Y}) size={slot.Width}x{slot.Height} result={placed}");
        return placed;
    }

    public void ShowWithoutActivation()
    {
        if (IsAlive)
        {
            NativeMethods.ShowWindow(_handle, NativeMethods.SwShowNoActivate);
        }
    }

    public void Hide()
    {
        if (IsAlive)
        {
            NativeMethods.ShowWindow(_handle, NativeMethods.SwHide);
        }
    }

    public void SetMetrics(int cpuPercent, int ramPercent)
    {
        _cpuPercent = cpuPercent;
        _ramPercent = ramPercent;
        if (IsAlive)
        {
            NativeMethods.InvalidateRect(_handle, 0, false);
        }
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        DeleteFont();

        if (_handle != 0)
        {
            if (NativeMethods.IsWindow(_handle))
            {
                NativeMethods.DestroyWindow(_handle);
            }

            lock (RegistrySync)
            {
                Instances.Remove(_handle);
            }

            _handle = 0;
        }

        _log.Write("host:dispose");
        GC.SuppressFinalize(this);
    }

    private static void EnsureClassRegistered()
    {
        lock (RegistrySync)
        {
            if (_isClassRegistered)
            {
                return;
            }

            var instance = NativeMethods.GetModuleHandle(null);
            var windowClass = new NativeMethods.WindowClass
            {
                Size = (uint)Marshal.SizeOf<NativeMethods.WindowClass>(),
                Style = 0,
                WindowProcedure = Marshal.GetFunctionPointerForDelegate(WindowProcedure),
                Instance = instance,
                Cursor = LoadArrowCursor(),
                Background = 0,
                ClassName = WindowClassName,
            };

            var atom = NativeMethods.RegisterClassEx(ref windowClass);
            if (atom == 0)
            {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error(),
                    "Could not register the experimental host window class.");
            }

            _isClassRegistered = true;
        }
    }

    private static nint LoadArrowCursor() =>
        NativeMethods.LoadCursor(0, NativeMethods.IdcArrow);

    private static nint OnWindowMessage(nint window, int message, nint wParam, nint lParam)
    {
        NativeHost? host;
        lock (RegistrySync)
        {
            Instances.TryGetValue(window, out host);
        }

        if (host is not null && host.HandleMessage(message, wParam, lParam) is { } result)
        {
            return result;
        }

        return NativeMethods.DefWindowProc(window, message, wParam, lParam);
    }

    private nint? HandleMessage(int message, nint wParam, nint lParam)
    {
        switch (message)
        {
            case NativeMethods.WmPaint:
                Paint();
                return 0;
            case NativeMethods.WmEraseBackground:
                return 1;
            case NativeMethods.WmMouseActivate:
                return NativeMethods.MaNoActivate;
            case NativeMethods.WmDpiChanged:
                DeleteFont();
                Invalidate();
                return 0;
            case NativeMethods.WmSize:
                Invalidate();
                return 0;
            case NativeMethods.WmNcDestroy:
                OnNativeDestroyed();
                return null;
            default:
                return null;
        }
    }

    private void Paint()
    {
        var paint = default(NativeMethods.PaintStruct);
        var deviceContext = NativeMethods.BeginPaint(_handle, ref paint);
        if (deviceContext == 0)
        {
            return;
        }

        try
        {
            var clientRect = default(NativeMethods.NativeRect);
            if (NativeMethods.GetClientRect(_handle, out clientRect))
            {
                var brush = NativeMethods.CreateSolidBrush(BackgroundColor);
                if (brush != 0)
                {
                    NativeMethods.FillRect(deviceContext, ref clientRect, brush);
                    NativeMethods.DeleteObject(brush);
                }

                var font = EnsureFont();
                var previousFont = font != 0
                    ? NativeMethods.SelectObject(deviceContext, font)
                    : 0;

                _ = NativeMethods.SetBkMode(deviceContext, 1);
                _ = NativeMethods.SetTextColor(deviceContext, TextColor);
                var text = FormattableString.Invariant(
                    $"SYNTH  CPU {_cpuPercent}%  RAM {_ramPercent}%");
                _ = NativeMethods.DrawText(
                    deviceContext,
                    text,
                    text.Length,
                    ref clientRect,
                    NativeMethods.DtCenter
                        | NativeMethods.DtVCenter
                        | NativeMethods.DtSingleLine
                        | NativeMethods.DtNoPrefix);

                if (previousFont != 0)
                {
                    NativeMethods.SelectObject(deviceContext, previousFont);
                }
            }
        }
        finally
        {
            NativeMethods.EndPaint(_handle, ref paint);
        }
    }

    private nint EnsureFont()
    {
        var dpi = NativeMethods.GetDpiForWindow(_handle);
        if (dpi == 0)
        {
            dpi = 96;
        }

        if (_font != 0 && _fontDpi == dpi)
        {
            return _font;
        }

        DeleteFont();
        _fontDpi = dpi;
        var height = -Math.Max(1, (int)Math.Round(11.0 * dpi / 72.0));
        _font = NativeMethods.CreateFont(
            height,
            0,
            0,
            0,
            (int)NativeMethods.FwNormal,
            0,
            0,
            0,
            NativeMethods.DefaultCharSet,
            0,
            0,
            NativeMethods.DefaultQuality,
            NativeMethods.VariablePitchFamily,
            "Segoe UI");

        return _font;
    }

    private void DeleteFont()
    {
        if (_font != 0)
        {
            NativeMethods.DeleteObject(_font);
            _font = 0;
            _fontDpi = 0;
        }
    }

    private void Invalidate()
    {
        if (IsAlive)
        {
            NativeMethods.InvalidateRect(_handle, 0, false);
        }
    }

    private void OnNativeDestroyed()
    {
        var destroyedHandle = _handle;
        _log.Write(
            $"host:destroyed hwnd=0x{destroyedHandle.ToInt64():X} style={_hostStyle}");
        _handle = 0;
        DeleteFont();

        lock (RegistrySync)
        {
            Instances.Remove(destroyedHandle);
        }
    }

    private delegate nint WindowProcedureDelegate(nint window, int message, nint wParam, nint lParam);
}
