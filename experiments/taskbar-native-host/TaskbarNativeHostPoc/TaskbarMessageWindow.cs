using System.ComponentModel;
using System.Runtime.InteropServices;

namespace BaboJUPulse.TaskbarNativeHostPoc;

/// <summary>
/// A hidden top-level window that receives the shell's broadcast
/// TaskbarCreated notification. A message-only window would not receive the
/// broadcast, so this window is a normal but never-shown popup.
/// </summary>
internal sealed class TaskbarMessageWindow : IDisposable
{
    private const string WindowClassName = "BaboJUPulse.TaskbarNativeHostPoc.Message";
    private const string WindowTitle = "BaboJUPulse Taskbar Native Host PoC Message";

    private static readonly object RegistrySync = new();
    private static readonly Dictionary<nint, TaskbarMessageWindow> Instances = new();
    private static readonly WindowProcedureDelegate WindowProcedure = OnWindowMessage;
    private static bool _isClassRegistered;
    private static uint _taskbarCreatedMessage;

    private readonly PocLog _log;
    private readonly Action _onTaskbarCreated;
    private nint _handle;
    private bool _isDisposed;

    private TaskbarMessageWindow(nint handle, PocLog log, Action onTaskbarCreated)
    {
        _handle = handle;
        _log = log;
        _onTaskbarCreated = onTaskbarCreated;
    }

    public nint Handle => _handle;

    public static TaskbarMessageWindow Create(Action onTaskbarCreated, PocLog log)
    {
        ArgumentNullException.ThrowIfNull(onTaskbarCreated);
        EnsureClassRegistered();

        var handle = NativeMethods.CreateWindowEx(
            (uint)NativeMethods.WsExToolWindow,
            WindowClassName,
            WindowTitle,
            (uint)NativeMethods.WsPopup,
            0,
            0,
            0,
            0,
            0,
            0,
            NativeMethods.GetModuleHandle(null),
            0);

        if (handle == 0)
        {
            throw new Win32Exception(
                Marshal.GetLastWin32Error(),
                "Could not create the taskbar notification window.");
        }

        var window = new TaskbarMessageWindow(handle, log, onTaskbarCreated);
        lock (RegistrySync)
        {
            Instances[handle] = window;
        }

        log.Write($"message-window:create hwnd=0x{handle.ToInt64():X}");
        return window;
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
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

            _taskbarCreatedMessage = NativeMethods.RegisterWindowMessage("TaskbarCreated");
            var windowClass = new NativeMethods.WindowClass
            {
                Size = (uint)Marshal.SizeOf<NativeMethods.WindowClass>(),
                WindowProcedure = Marshal.GetFunctionPointerForDelegate(WindowProcedure),
                Instance = NativeMethods.GetModuleHandle(null),
                Cursor = NativeMethods.LoadCursor(0, NativeMethods.IdcArrow),
                ClassName = WindowClassName,
            };

            var atom = NativeMethods.RegisterClassEx(ref windowClass);
            if (atom == 0)
            {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error(),
                    "Could not register the taskbar notification window class.");
            }

            _isClassRegistered = true;
        }
    }

    private static nint OnWindowMessage(nint window, int message, nint wParam, nint lParam)
    {
        TaskbarMessageWindow? target;
        lock (RegistrySync)
        {
            Instances.TryGetValue(window, out target);
        }

        if (target is not null
            && _taskbarCreatedMessage != 0
            && message == (int)_taskbarCreatedMessage)
        {
            target._log.Write("message-window:taskbar-created");
            target._onTaskbarCreated();
            return 0;
        }

        return NativeMethods.DefWindowProc(window, message, wParam, lParam);
    }

    private delegate nint WindowProcedureDelegate(nint window, int message, nint wParam, nint lParam);
}
