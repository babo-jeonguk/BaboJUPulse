using System.ComponentModel;
using System.Windows.Threading;
using BaboJUPulse.TaskbarNativeHostPoc.Core;

namespace BaboJUPulse.TaskbarNativeHostPoc;

internal sealed class PocController : IDisposable
{
    private const int DesiredWidthDip = 200;
    private const int MarginDip = 4;
    private const int MaxAttachAttempts = 10;

    private readonly Dispatcher _dispatcher;
    private readonly PocOptions _options;
    private readonly PocLog _log;
    private readonly SyntheticMetricSource _metrics = new();
    private readonly TrayIcon _tray;
    private readonly OccupancyScanCoordinator _occupancy;
    private readonly DispatcherTimer _metricTimer;
    private readonly DispatcherTimer _layoutTimer;
    private readonly DispatcherTimer? _exitTimer;
    private TaskbarMessageWindow? _messageWindow;
    private NativeHost? _host;
    private DateTimeOffset? _taskbarCreatedAt;
    private nint _taskbarHandle;
    private PixelRect? _lastSlot;
    private int _attachFailures;
    private bool _simulateAttachFailurePending;
    private bool _simulateDiscoveryFailurePending;
    private bool _simulateNoSlotOncePending;
    private string? _lastHideReason;
    private bool _isDisposed;

    public PocController(Dispatcher dispatcher, PocOptions options)
    {
        _dispatcher = dispatcher;
        _options = options;
        _log = new PocLog(options.DiagnosticLog);
        _occupancy = new OccupancyScanCoordinator(dispatcher, _log, RefreshLayoutAsync);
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

    public Task StartAsync()
    {
        _simulateAttachFailurePending = _options.SimulateAttachFailure;
        _simulateDiscoveryFailurePending = _options.SimulateDiscoveryFailure;
        _simulateNoSlotOncePending = _options.SimulateNoSlotOnce;
        _log.Write(
            $"app:start hostStyle={_options.HostStyle} renderer={_options.Renderer} "
            + $"diagnosticLog={_options.DiagnosticLog} "
            + $"simulateAttachFailure={_options.SimulateAttachFailure} "
            + $"simulateDiscoveryFailure={_options.SimulateDiscoveryFailure} "
            + $"simulateNoSlot={_options.SimulateNoSlot} "
            + $"simulateNoSlotOnce={_options.SimulateNoSlotOnce}");
        try
        {
            _messageWindow = TaskbarMessageWindow.Create(OnTaskbarCreated, _log);
        }
        catch (Win32Exception exception)
        {
            _log.Write(
                $"message-window:create-failed type={exception.GetType().Name} "
                + $"message={exception.Message}");
        }

        UpdateMetrics();
        _metricTimer.Start();
        _layoutTimer.Start();
        _exitTimer?.Start();
        return RefreshLayoutAsync();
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
        _occupancy.Dispose();

        if (_exitTimer is not null)
        {
            _exitTimer.Stop();
            _exitTimer.Tick -= OnExitTimerTick;
        }

        _tray.ExitRequested -= OnExitRequested;
        DisposeHost();
        _messageWindow?.Dispose();
        _messageWindow = null;
        _tray.Dispose();
        _log.Dispose();
        GC.SuppressFinalize(this);
    }

    private void DisposeHost()
    {
        _host?.Dispose();
        _host = null;
        _lastSlot = null;
    }

    private void CancelScan()
    {
        _occupancy.Cancel();
    }

    private void OnTaskbarCreated()
    {
        if (_isDisposed)
        {
            return;
        }

        _log.Write("shell:taskbar-created");
        _taskbarCreatedAt = DateTimeOffset.UtcNow;
        _tray.ReAdd();
        CancelScan();
        DisposeHost();
        _attachFailures = 0;
        _taskbarHandle = 0;
        _dispatcher.BeginInvoke(
            DispatcherPriority.Normal,
            new Action(() => _ = RefreshLayoutAsync()));
    }

    private async Task RefreshLayoutAsync()
    {
        if (_isDisposed)
        {
            return;
        }

        if (!TaskbarDiscovery.TryFind(out var taskbar) || taskbar is null)
        {
            Hide("taskbar not found");
            if (_host is not null && !_host.IsAlive)
            {
                DisposeHost();
            }

            return;
        }

        if (_taskbarHandle != 0 && taskbar.Handle != _taskbarHandle)
        {
            _log.Write(
                $"taskbar:changed old=0x{_taskbarHandle.ToInt64():X} "
                + $"new=0x{taskbar.Handle.ToInt64():X}");
            CancelScan();
            DisposeHost();
            _attachFailures = 0;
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

        if (NativeMethods.IsFullScreenForeground())
        {
            Hide("fullscreen foreground");
            return;
        }

        if (_options.SimulateNoSlot)
        {
            Hide("simulated no safe slot");
            return;
        }

        if (_simulateNoSlotOncePending)
        {
            _simulateNoSlotOncePending = false;
            Hide("simulated no safe slot (once)");
            return;
        }

        var simulateDiscoveryFailure = _simulateDiscoveryFailurePending;
        _simulateDiscoveryFailurePending = false;
        var (occupancy, isScanPending) =
            await _occupancy.GetAsync(taskbar, simulateDiscoveryFailure);
        if (_isDisposed)
        {
            return;
        }

        if (occupancy is null)
        {
            if (isScanPending && _lastSlot is not null && _host is { IsAlive: true })
            {
                return;
            }

            Hide(isScanPending ? "occupancy scan pending" : "taskbar occupancy unavailable");
            return;
        }

        var slot = FindSafeSlot(taskbar, occupancy.Regions);
        if (slot is null)
        {
            Hide(
                $"no safe taskbar gap regions={occupancy.Regions.Count} "
                + $"buttons={occupancy.ButtonCount}");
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
            $"layout:show slot={slot} regions={occupancy.Regions.Count} "
            + $"buttons={occupancy.ButtonCount} scale={occupancy.NormalizationScale:F2} "
            + $"scanMs={occupancy.ElapsedMilliseconds}");
        _log.Write(
            $"layout:hit-test {WindowDiagnostics.DescribePoint(slot.Value.Left + (slot.Value.Width / 2), slot.Value.Top + (slot.Value.Height / 2))}");
        _log.Write($"layout:foreground {WindowDiagnostics.DescribeForeground()}");
        if (_taskbarCreatedAt is { } createdAt)
        {
            _log.Write(
                $"reattach:shown latencyMs={(DateTimeOffset.UtcNow - createdAt).TotalMilliseconds:F0}");
            _taskbarCreatedAt = null;
        }

        _tray.SetStatus("Native host attached; SYNTH values updating");
        _lastHideReason = null;
    }

    private NativeHost? EnsureHost(TaskbarSnapshot taskbar, PixelRect slot)
    {
        if (_simulateAttachFailurePending)
        {
            _simulateAttachFailurePending = false;
            _log.Write("host:attach-simulated-failure");
            return null;
        }

        if (_host is not null && !_host.IsAlive)
        {
            _log.Write("host:lost");
            DisposeHost();
        }

        if (_attachFailures >= MaxAttachAttempts)
        {
            _log.Write($"attach:retry-exhausted attempts={_attachFailures}");
            return null;
        }

        if (_host is null)
        {
            try
            {
                _host = NativeHost.Create(
                    _log,
                    _options.HostStyle,
                    _options.Renderer,
                    _messageWindow?.Handle ?? 0,
                    Math.Max(1, slot.Width),
                    Math.Max(1, slot.Height));
            }
            catch (Win32Exception exception)
            {
                _attachFailures++;
                _log.Write(
                    $"host:create-failed type={exception.GetType().Name} message={exception.Message} "
                    + $"attempt={_attachFailures}");
                _host = null;
                return null;
            }
            catch (InvalidOperationException exception)
            {
                _attachFailures++;
                _log.Write(
                    $"host:create-failed type={exception.GetType().Name} message={exception.Message} "
                    + $"attempt={_attachFailures}");
                _host = null;
                return null;
            }

            _log.Write($"host:before-attach {WindowDiagnostics.Describe(_host.Handle, taskbar.Handle)}");
            if (!_host.HasPassiveStyles() || !_host.IsContentReady)
            {
                _attachFailures++;
                _log.Write(
                    $"host:content-not-ready passive={_host.HasPassiveStyles()} "
                    + $"renderer={_options.Renderer} attempt={_attachFailures}");
                _host.Dispose();
                _host = null;
                return null;
            }
        }

        if (WindowDiagnostics.IsHostedBy(_host.Handle, taskbar.Handle))
        {
            _attachFailures = 0;
            return _host;
        }

        if (!_host.TryReparent(taskbar.Handle, out var error))
        {
            _attachFailures++;
            _log.Write(
                $"host:setparent-failed error={error} attempt={_attachFailures} "
                + WindowDiagnostics.Describe(_host.Handle, taskbar.Handle));
            if (_attachFailures >= MaxAttachAttempts)
            {
                _log.Write($"attach:retry-exhausted attempts={_attachFailures}");
            }

            return null;
        }

        _log.Write($"host:after-attach {WindowDiagnostics.Describe(_host.Handle, taskbar.Handle)}");
        if (!WindowDiagnostics.IsHostedBy(_host.Handle, taskbar.Handle))
        {
            _attachFailures++;
            _log.Write(
                $"host:hierarchy-mismatch attempt={_attachFailures} "
                + WindowDiagnostics.Describe(_host.Handle, taskbar.Handle));
            return null;
        }

        _attachFailures = 0;
        return _host;
    }

    private static PixelRect? FindSafeSlot(
        TaskbarSnapshot taskbar,
        IReadOnlyList<PixelRect> occupiedRegions)
    {
        var margin = TaskbarPlacement.DipToPixels(MarginDip, taskbar.Dpi);
        var width = TaskbarPlacement.DipToPixels(DesiredWidthDip, taskbar.Dpi);
        var height = taskbar.Bounds.Height - (2 * margin);
        if (height < TaskbarPlacement.DipToPixels(20, taskbar.Dpi))
        {
            return null;
        }

        return TaskbarPlacement.FindSlot(
            taskbar.Bounds,
            occupiedRegions,
            width,
            height,
            margin);
    }

    private void Hide(string reason)
    {
        _host?.Hide();
        _lastSlot = null;

        if (string.Equals(_lastHideReason, reason, StringComparison.Ordinal))
        {
            return;
        }

        _lastHideReason = reason;
        _log.Write($"layout:hide reason={reason}");
        _tray.SetStatus($"Native host hidden: {reason}");
    }

    private void UpdateMetrics()
    {
        var sample = _metrics.Next();
        _host?.SetMetrics(sample.CpuPercent, sample.RamPercent);
    }

    private void OnMetricTick(object? sender, EventArgs e) => UpdateMetrics();

    private async void OnLayoutTick(object? sender, EventArgs e) => await RefreshLayoutAsync();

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
