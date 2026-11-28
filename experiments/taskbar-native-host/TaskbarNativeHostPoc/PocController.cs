using System.Windows;
using System.Windows.Threading;
using BaboJUPulse.TaskbarNativeHostPoc.Core;

namespace BaboJUPulse.TaskbarNativeHostPoc;

internal sealed class PocController : IDisposable
{
    private const int DesiredWidthDip = 200;
    private const int MarginDip = 4;

    private readonly Dispatcher _dispatcher;
    private readonly PocOptions _options;
    private readonly PocLog _log;
    private readonly SyntheticMetricSource _metrics = new();
    private readonly TrayIcon _tray;
    private readonly DispatcherTimer _metricTimer;
    private readonly DispatcherTimer _layoutTimer;
    private readonly DispatcherTimer? _exitTimer;
    private nint _ownerWindow;
    private NativeHost? _host;
    private nint _taskbarHandle;
    private PixelRect? _lastSlot;
    private bool _isDisposed;

    public PocController(Dispatcher dispatcher, PocOptions options)
    {
        _dispatcher = dispatcher;
        _options = options;
        _log = new PocLog(options.DiagnosticLog);
        _tray = new TrayIcon();
        _tray.ExitRequested += OnExitRequested;

        _metricTimer = new DispatcherTimer(DispatcherPriority.Background, dispatcher)
        {
            Interval = TimeSpan.FromSeconds(1),
        };
        _metricTimer.Tick += OnMetricTick;

        _layoutTimer = new DispatcherTimer(DispatcherPriority.Background, dispatcher)
        {
            Interval = TimeSpan.FromSeconds(2),
        };
        _layoutTimer.Tick += OnLayoutTick;

        if (options.ExitAfter is { } exitAfter)
        {
            _exitTimer = new DispatcherTimer(DispatcherPriority.Normal, dispatcher)
            {
                Interval = exitAfter,
            };
            _exitTimer.Tick += OnExitTimerTick;
        }
    }

    public void Start()
    {
        _log.Write(
            FormattableString.Invariant(
                $"app:start hostStyle={_options.HostStyle} diagnosticLog={_options.DiagnosticLog}"));
        _ownerWindow = CreateOwnerWindow();
        UpdateMetrics();
        _metricTimer.Start();
        _layoutTimer.Start();
        _exitTimer?.Start();
        RefreshLayout();
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        _log.Write("app:dispose");
        _metricTimer.Stop();
        _metricTimer.Tick -= OnMetricTick;
        _layoutTimer.Stop();
        _layoutTimer.Tick -= OnLayoutTick;

        if (_exitTimer is not null)
        {
            _exitTimer.Stop();
            _exitTimer.Tick -= OnExitTimerTick;
        }

        _tray.ExitRequested -= OnExitRequested;
        _host?.Dispose();
        _host = null;

        if (_ownerWindow != 0)
        {
            NativeMethods.DestroyWindow(_ownerWindow);
            _ownerWindow = 0;
        }

        _tray.Dispose();
        _log.Dispose();
        GC.SuppressFinalize(this);
    }

    private nint CreateOwnerWindow()
    {
        var owner = NativeMethods.CreateWindowEx(
            0,
            "STATIC",
            "BaboJUPulse Taskbar Native Host PoC Owner",
            (uint)NativeMethods.WsPopup,
            0,
            0,
            0,
            0,
            0,
            0,
            NativeMethods.GetModuleHandle(null),
            0);

        _log.Write(
            FormattableString.Invariant(
                $"owner:create hwnd=0x{owner.ToInt64():X}"));
        return owner;
    }

    private void RefreshLayout()
    {
        if (_isDisposed)
        {
            return;
        }

        if (!TaskbarDiscovery.TryFind(out var taskbar) || taskbar is null)
        {
            Hide("taskbar not found");
            return;
        }

        if (taskbar.Handle != _taskbarHandle)
        {
            _taskbarHandle = taskbar.Handle;
            _log.Write(
                $"taskbar:found handle=0x{taskbar.Handle.ToInt64():X} rect={taskbar.Bounds} "
                + $"dpi={taskbar.Dpi} autoHide={taskbar.IsAutoHide} vertical={taskbar.IsVertical}");
        }

        if (taskbar.IsAutoHide)
        {
            Hide("auto-hide enabled");
            return;
        }

        if (taskbar.IsVertical)
        {
            Hide("vertical taskbar unsupported");
            return;
        }

        var slot = FindProvisionalSlot(taskbar);
        if (slot is null)
        {
            Hide("provisional slot unavailable");
            return;
        }

        var host = EnsureHost(taskbar, slot.GetValueOrDefault());
        if (host is null)
        {
            Hide("host attach failed");
            return;
        }

        _host = host;
        if (_lastSlot != slot)
        {
            if (!host.Place(slot.GetValueOrDefault(), taskbar.Handle))
            {
                Hide("placement failed");
                return;
            }

            _lastSlot = slot;
        }

        host.ShowWithoutActivation();
        _log.Write(
            $"layout:show slot={slot} foreground={WindowDiagnostics.DescribeForeground()}");
        _log.Write(
            $"layout:hit-test {WindowDiagnostics.DescribePoint(slot.Value.Left + (slot.Value.Width / 2), slot.Value.Top + (slot.Value.Height / 2))}");
        _tray.SetStatus("Native host attached; SYNTH values updating");
    }

    private NativeHost? EnsureHost(TaskbarSnapshot taskbar, PixelRect slot)
    {
        if (_host is not null && !_host.IsAlive)
        {
            _log.Write("host:lost");
            _host.Dispose();
            _host = null;
            _lastSlot = null;
        }

        if (_host is null)
        {
            _host = NativeHost.Create(
                _log,
                _options.HostStyle,
                _ownerWindow,
                Math.Max(1, slot.Width),
                Math.Max(1, slot.Height));
            _log.Write($"host:before-attach {WindowDiagnostics.Describe(_host.Handle, taskbar.Handle)}");
        }

        if (WindowDiagnostics.IsHostedBy(_host.Handle, taskbar.Handle))
        {
            return _host;
        }

        if (!_host.TryReparent(taskbar.Handle, out var error))
        {
            _log.Write(
                FormattableString.Invariant(
                    $"host:setparent-failed error={error} {WindowDiagnostics.Describe(_host.Handle, taskbar.Handle)}"));
            return null;
        }

        _log.Write($"host:after-attach {WindowDiagnostics.Describe(_host.Handle, taskbar.Handle)}");
        if (!WindowDiagnostics.IsHostedBy(_host.Handle, taskbar.Handle))
        {
            _log.Write(
                $"host:hierarchy-mismatch {WindowDiagnostics.Describe(_host.Handle, taskbar.Handle)}");
            return null;
        }

        return _host;
    }

    private static PixelRect? FindProvisionalSlot(TaskbarSnapshot taskbar)
    {
        var margin = TaskbarPlacement.DipToPixels(MarginDip, taskbar.Dpi);
        var width = TaskbarPlacement.DipToPixels(DesiredWidthDip, taskbar.Dpi);
        var height = taskbar.Bounds.Height - (2 * margin);
        if (height < TaskbarPlacement.DipToPixels(20, taskbar.Dpi))
        {
            return null;
        }

        var tray = TaskbarDiscovery.FindTrayWindow(taskbar.Handle);
        var trayRect = default(PixelRect);
        var rightEdge = tray != 0 && NativeMethods.TryGetWindowRect(tray, out trayRect)
            ? trayRect.Left
            : taskbar.Bounds.Right;
        var left = Math.Max(taskbar.Bounds.Left + margin, rightEdge - margin - width);
        return PixelRect.FromSize(left, taskbar.Bounds.Top + margin, width, height);
    }

    private void Hide(string reason)
    {
        _host?.Hide();
        _lastSlot = null;
        _log.Write($"layout:hide reason={reason}");
        _tray.SetStatus($"Native host hidden: {reason}");
    }

    private void UpdateMetrics()
    {
        var sample = _metrics.Next();
        _host?.SetMetrics(sample.CpuPercent, sample.RamPercent);
    }

    private void OnMetricTick(object? sender, EventArgs e) => UpdateMetrics();

    private void OnLayoutTick(object? sender, EventArgs e) => RefreshLayout();

    private void OnExitTimerTick(object? sender, EventArgs e)
    {
        _exitTimer?.Stop();
        RequestShutdown();
    }

    private void OnExitRequested(object? sender, EventArgs e) => RequestShutdown();

    private void RequestShutdown()
    {
        if (_isDisposed)
        {
            return;
        }

        _log.Write("app:shutdown-requested");
        _dispatcher.BeginInvoke(
            DispatcherPriority.Normal,
            new Action(() => System.Windows.Application.Current.Shutdown(0)));
    }
}
