using System.ComponentModel;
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
    private readonly TaskbarHostManager _hosts;
    private readonly TrayIcon _tray;
    private readonly OccupancyScanCoordinator _occupancy;
    private readonly DispatcherTimer _metricTimer;
    private readonly DispatcherTimer _layoutTimer;
    private readonly DispatcherTimer? _exitTimer;
    private TaskbarMessageWindow? _messageWindow;
    private DateTimeOffset? _taskbarCreatedAt;
    private nint _taskbarHandle;
    private bool _simulateDiscoveryFailurePending;
    private bool _simulateNoSlotOncePending;
    private string? _lastHideReason;
    private bool _isDisposed;

    public PocController(Dispatcher dispatcher, PocOptions options)
    {
        _dispatcher = dispatcher;
        _options = options;
        _log = new PocLog(options.DiagnosticLog);
        _hosts = new TaskbarHostManager(_log, options, () => _messageWindow?.Handle ?? 0);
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
            Interval = TimeSpan.FromSeconds(Math.Max(1, options.LayoutIntervalSeconds)),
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
        if (_options.LayoutIntervalSeconds > 0)
        {
            _layoutTimer.Start();
        }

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
        _hosts.Dispose();
        _messageWindow?.Dispose();
        _messageWindow = null;
        _tray.Dispose();
        _log.Dispose();
        GC.SuppressFinalize(this);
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
        _occupancy.Cancel();
        _hosts.OnShellChanged();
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
            return;
        }

        if (_taskbarHandle != 0 && taskbar.Handle != _taskbarHandle)
        {
            _log.Write(
                $"taskbar:changed old=0x{_taskbarHandle.ToInt64():X} "
                + $"new=0x{taskbar.Handle.ToInt64():X}");
            _occupancy.Cancel();
            _hosts.OnShellChanged();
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
            if (isScanPending && _hosts.HasLivePlacement)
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

        if (WindowDiagnostics.FindBlockingTaskbarControl(slot.Value) is { } blockingClass)
        {
            Hide($"slot hit-test blocked class={blockingClass}");
            return;
        }

        var host = _hosts.EnsureAttached(taskbar, slot.GetValueOrDefault());
        if (host is null)
        {
            Hide("host attach failed");
            return;
        }

        if (!_hosts.PlaceIfNeeded(host, slot.GetValueOrDefault(), taskbar.Handle))
        {
            Hide("placement failed");
            return;
        }

        host.ShowWithoutActivation();
        _log.Write(
            $"layout:show slot={slot} regions={occupancy.Regions.Count} "
            + $"buttons={occupancy.ButtonCount} scale={occupancy.NormalizationScale:F2} "
            + $"scanMs={occupancy.ElapsedMilliseconds}");
        _log.Write(
            $"layout:hit-test {WindowDiagnostics.DescribePoint(slot.Value.Left + (slot.Value.Width / 2), slot.Value.Top + (slot.Value.Height / 2), host.Handle)}");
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
        _hosts.Hide();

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
        _hosts.SetMetrics(sample.CpuPercent, sample.RamPercent);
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
