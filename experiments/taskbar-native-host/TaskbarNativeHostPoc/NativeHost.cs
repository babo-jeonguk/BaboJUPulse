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
/// A minimal app-owned native window reparented to the taskbar with SetParent.
/// Opaque content is composited through a layered surface updated with
/// UpdateLayeredWindow; ordinary child painting was not visible above the
/// taskbar XAML content in the tested session.
/// </summary>
internal sealed class NativeHost : IDisposable
{
    private const string WindowClassName = "BaboJUPulse.TaskbarNativeHostPoc.Host";
    private const string WindowTitle = "BaboJUPulse Taskbar Native Host PoC";
    private const uint ColorKeyBackground = 0x00010101;
    private const uint TextColor = 0x00FFFFFF;

    private static readonly object RegistrySync = new();
    private static readonly Dictionary<nint, NativeHost> Instances = new();
    private static readonly WindowProcedureDelegate WindowProcedure = OnWindowMessage;
    private static bool _isClassRegistered;

    private readonly PocLog _log;
    private readonly HostStyle _hostStyle;
    private readonly ReadoutRenderer _renderer;
    private nint _handle;
    private nint _font;
    private uint _fontDpi;
    private LayeredSurface? _surface;
    private WpfReadout? _wpfReadout;
    private int _cpuPercent;
    private int _ramPercent;
    private bool _isDisposed;

    private NativeHost(nint handle, PocLog log, HostStyle hostStyle, ReadoutRenderer renderer)
    {
        _handle = handle;
        _log = log;
        _hostStyle = hostStyle;
        _renderer = renderer;
    }

    public nint Handle => _handle;

    public bool IsAlive => _handle != 0 && NativeMethods.IsWindow(_handle);

    public bool IsVisible => IsAlive && NativeMethods.IsWindowVisible(_handle);

    public bool IsContentReady =>
        _renderer switch
        {
            ReadoutRenderer.WpfHwnd => _wpfReadout is not null && _wpfReadout.Handle != 0,
            ReadoutRenderer.NativeGdi => true,
            _ => _surface is not null,
        };

    public static NativeHost Create(
        PocLog log,
        HostStyle hostStyle,
        ReadoutRenderer renderer,
        nint owner,
        int width,
        int height)
    {
        EnsureClassRegistered();

        var style = hostStyle == HostStyle.Child
            ? NativeMethods.WsChild | NativeMethods.WsClipSiblings
            : NativeMethods.WsPopup | NativeMethods.WsClipSiblings;
        var extendedStyle = NativeMethods.WsExToolWindow
            | NativeMethods.WsExNoActivate
            | NativeMethods.WsExControlParent;
        if (renderer != ReadoutRenderer.WpfHwnd)
        {
            extendedStyle |= NativeMethods.WsExLayered;
        }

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
            NativeMethods.GetModuleHandle(null),
            0);

        if (handle == 0)
        {
            throw new Win32Exception(
                Marshal.GetLastWin32Error(),
                "Could not create the experimental host window.");
        }

        if (renderer == ReadoutRenderer.NativeGdi
            && !NativeMethods.SetLayeredWindowAttributes(
                handle,
                NativeMethods.LayeredColorKey,
                0,
                NativeMethods.LwaColorKey))
        {
            var error = Marshal.GetLastWin32Error();
            NativeMethods.DestroyWindow(handle);
            throw new Win32Exception(
                error,
                "Could not configure the color-keyed experimental host window.");
        }

        var host = new NativeHost(handle, log, hostStyle, renderer);
        lock (RegistrySync)
        {
            Instances[handle] = host;
        }

        try
        {
            host.CreateContent(width, height);
            host.RenderSurface();
        }
        catch (Win32Exception)
        {
            host.Dispose();
            throw;
        }
        catch (InvalidOperationException)
        {
            host.Dispose();
            throw;
        }
        catch (ArgumentException)
        {
            host.Dispose();
            throw;
        }
        catch (NotSupportedException)
        {
            host.Dispose();
            throw;
        }

        log.Write(
            $"host:create hwnd=0x{handle.ToInt64():X} style={hostStyle} "
            + $"renderer={renderer} size={width}x{height}");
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
                $"host:screen-to-client-failed error={Marshal.GetLastPInvokeError()}");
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
                | NativeMethods.SwpNoOwnerZOrder);
        if (!placed)
        {
            _log.Write(
                $"host:place-failed error={Marshal.GetLastPInvokeError()} screen={slot}");
            return false;
        }

        if (_surface is not null && (_surface.Width != slot.Width || _surface.Height != slot.Height))
        {
            _surface.Dispose();
            _surface = new LayeredSurface(slot.Width, slot.Height);
            _surface.SetMetrics(_cpuPercent, _ramPercent);
            RenderSurface();
        }

        _wpfReadout?.Resize(slot.Width, slot.Height);
        LogSurfaceUpdate(_surface?.Update(_handle) ?? true);
        _log.Write(
            $"host:place hwnd=0x{_handle.ToInt64():X} screen={slot} "
            + $"client=({clientPoint.X},{clientPoint.Y}) size={slot.Width}x{slot.Height} result={placed}");
        return true;
    }

    public void ShowWithoutActivation()
    {
        if (!IsAlive)
        {
            return;
        }

        var foregroundBefore = NativeMethods.GetForegroundWindow();
        if (!NativeMethods.IsWindowVisible(_handle))
        {
            NativeMethods.ShowWindow(_handle, NativeMethods.SwShowNoActivate);
        }

        LogSurfaceUpdate(_surface?.Update(_handle) ?? true);
        var foregroundAfter = NativeMethods.GetForegroundWindow();
        _log.Write(
            $"host:show-no-activate hwnd=0x{_handle.ToInt64():X} "
            + $"foregroundBefore=0x{foregroundBefore.ToInt64():X} "
            + $"foregroundAfter=0x{foregroundAfter.ToInt64():X} "
            + $"stoleFocus={foregroundAfter == _handle}");
    }

    public bool HasPassiveStyles()
    {
        if (!IsAlive)
        {
            return false;
        }

        var extendedStyle =
            NativeMethods.GetWindowLongPtr(_handle, NativeMethods.GwlExStyle).ToInt64();
        var hasToolWindow = (extendedStyle & NativeMethods.WsExToolWindow) != 0;
        var hasNoActivate = (extendedStyle & NativeMethods.WsExNoActivate) != 0;
        var hasAppWindow = (extendedStyle & NativeMethods.WsExAppWindow) != 0;
        var owner = NativeMethods.GetWindow(_handle, NativeMethods.GwOwner);
        _log.Write(
            $"host:passive-styles hwnd=0x{_handle.ToInt64():X} toolWindow={hasToolWindow} "
            + $"noActivate={hasNoActivate} appWindow={hasAppWindow} "
            + $"owner=0x{owner.ToInt64():X}");

        return hasToolWindow && hasNoActivate && !hasAppWindow;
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
        if (_wpfReadout is not null)
        {
            _wpfReadout.Update(cpuPercent, ramPercent);
            return;
        }

        if (_surface is not null)
        {
            _surface.SetMetrics(cpuPercent, ramPercent);
            RenderSurface();
            LogSurfaceUpdate(_surface.Update(_handle));
        }
        else if (_renderer == ReadoutRenderer.NativeGdi && IsAlive)
        {
            _ = NativeMethods.InvalidateRect(_handle, 0, false);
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
        _surface?.Dispose();
        _surface = null;
        _wpfReadout?.Dispose();
        _wpfReadout = null;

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

            var windowClass = new NativeMethods.WindowClass
            {
                Size = (uint)Marshal.SizeOf<NativeMethods.WindowClass>(),
                Style = 0,
                WindowProcedure = Marshal.GetFunctionPointerForDelegate(WindowProcedure),
                Instance = NativeMethods.GetModuleHandle(null),
                Cursor = NativeMethods.LoadCursor(0, NativeMethods.IdcArrow),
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
                if (_renderer == ReadoutRenderer.NativeGdi)
                {
                    PaintGdi();
                }
                else
                {
                    _surface?.Update(_handle);
                }

                return 0;
            case NativeMethods.WmEraseBackground:
                return 1;
            case NativeMethods.WmMouseActivate:
                _log.Write(
                    $"host:mouse-activate hwnd=0x{_handle.ToInt64():X} result=MA_NOACTIVATE");
                return NativeMethods.MaNoActivate;
            case NativeMethods.WmDpiChanged:
                DeleteFont();
                RenderSurface();
                _surface?.Update(_handle);
                ResizeWpfContent();
                Invalidate();
                return 0;
            case NativeMethods.WmSize:
                ResizeWpfContent();
                Invalidate();
                return 0;
            case NativeMethods.WmNcDestroy:
                OnNativeDestroyed();
                return null;
            default:
                return null;
        }
    }

    private void CreateContent(int width, int height)
    {
        switch (_renderer)
        {
            case ReadoutRenderer.WpfHwnd:
                _wpfReadout = new WpfReadout(_handle, width, height, _log);
                return;
            case ReadoutRenderer.NativeGdi:
                return;
            default:
                _surface = new LayeredSurface(width, height);
                _surface.SetMetrics(_cpuPercent, _ramPercent);
                return;
        }
    }

    private void PaintGdi()
    {
        var paint = new NativeMethods.PaintStruct
        {
            Reserved = new byte[32],
        };
        var deviceContext = NativeMethods.BeginPaint(_handle, ref paint);
        if (deviceContext == 0)
        {
            return;
        }

        try
        {
            var clientRect = default(NativeMethods.NativeRect);
            if (!NativeMethods.GetClientRect(_handle, out clientRect))
            {
                return;
            }

            var brush = NativeMethods.CreateSolidBrush(ColorKeyBackground);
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
            _ = NativeMethods.InvalidateRect(_handle, 0, false);
        }
    }

    private void RenderSurface()
    {
        if (_surface is null)
        {
            return;
        }

        var dpi = NativeMethods.GetDpiForWindow(_handle);
        if (dpi == 0)
        {
            dpi = 96;
        }

        _surface.RenderNative(dpi);
    }

    private void LogSurfaceUpdate(bool updated)
    {
        if (!updated)
        {
            _log.Write(
                $"surface:update-failed hwnd=0x{_handle.ToInt64():X} "
                + $"error={Marshal.GetLastPInvokeError()}");
        }
    }

    private void ResizeWpfContent()
    {
        if (_wpfReadout is null || !NativeMethods.GetClientRect(_handle, out var clientRect))
        {
            return;
        }

        _wpfReadout.Resize(clientRect.Right - clientRect.Left, clientRect.Bottom - clientRect.Top);
    }

    private void OnNativeDestroyed()
    {
        var destroyedHandle = _handle;
        _log.Write(
            $"host:destroyed hwnd=0x{destroyedHandle.ToInt64():X} style={_hostStyle}");
        _handle = 0;
        DeleteFont();
        _surface?.Dispose();
        _surface = null;
        _wpfReadout?.Dispose();
        _wpfReadout = null;

        lock (RegistrySync)
        {
            Instances.Remove(destroyedHandle);
        }
    }

    private delegate nint WindowProcedureDelegate(nint window, int message, nint wParam, nint lParam);
}
