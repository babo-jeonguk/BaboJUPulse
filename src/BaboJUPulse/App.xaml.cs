using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Markup;
using BaboJUPulse.Core.Metrics;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Sampling;
using BaboJUPulse.Infrastructure;
using BaboJUPulse.Tray;

namespace BaboJUPulse;

public partial class App : System.Windows.Application, IDisposable
{
    private static readonly TimeSpan SamplingInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan FreshnessExpiry = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan GpuSamplingInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan GpuFreshnessExpiry = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan FreshnessTickInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ShutdownGrace = TimeSpan.FromSeconds(2);

    private readonly object _shutdownGate = new();
    private readonly TimeProvider _timeProvider = TimeProvider.System;
    private TrayPopup? _popup;
    private TrayPopupViewModel? _viewModel;
    private TrayIconHost? _trayIcon;
    private TrayUiUpdater? _uiUpdater;
    private SystemMetricsMonitor? _monitor;
    private AccountUiController? _accountUiController;
    private Task<SamplingShutdownResult>? _shutdownTask;
    private volatile bool _isShuttingDown;
    private bool _disposed;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            Start();
        }
        catch (ArgumentException)
        {
            FailStartup();
        }
        catch (InvalidOperationException)
        {
            FailStartup();
        }
        catch (IOException)
        {
            FailStartup();
        }
        catch (ExternalException)
        {
            FailStartup();
        }
        catch (XamlParseException)
        {
            FailStartup();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Dispose();
        base.OnExit(e);
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (_disposed)
        {
            return;
        }

        if (disposing)
        {
            _isShuttingDown = true;
            _uiUpdater?.Stop();
            _uiUpdater = null;
            _ = BeginShutdownAsync();
            _monitor?.Dispose();
            _accountUiController?.Dispose();
            _accountUiController = null;
            _trayIcon?.Dispose();
            _trayIcon = null;
            _popup?.CloseForExit();
            _popup = null;
        }

        _disposed = true;
    }

    private void Start()
    {
        _viewModel = new TrayPopupViewModel(_timeProvider, FreshnessExpiry, GpuFreshnessExpiry);
        _popup = new TrayPopup
        {
            DataContext = _viewModel,
        };
        _trayIcon = new TrayIconHost(OpenPopup, ExitApplication);
        _uiUpdater = new TrayUiUpdater(
            _viewModel,
            _trayIcon,
            Dispatcher,
            FreshnessTickInterval,
            () => _accountUiController?.GetCurrentState(),
            () => _accountUiController?.IsEnabled ?? false);
        _accountUiController = AccountUiController.TryCreate(
            _timeProvider,
            _uiUpdater.PublishQuota,
            _popup,
            _viewModel,
            Dispatcher);
        if (_accountUiController is null)
        {
            _viewModel.ShowQuotaUnavailable("Quota monitoring is unavailable on this system.");
        }

        StartSampling();
        SessionEnding += OnSessionEnding;
        LoadAccounts();
    }

    private void StartSampling()
    {
        _monitor = SystemMetricsComposition.Create(
            _timeProvider,
            SamplingInterval,
            GpuSamplingInterval,
            PublishCpu,
            PublishRam,
            PublishGpu);
        _monitor.Start();
    }

    private void PublishCpu(CpuUtilizationReading reading) => _uiUpdater?.PublishCpu(reading);

    private void PublishRam(RamUsageReading reading) => _uiUpdater?.PublishRam(reading);

    private void PublishGpu(GpuMetricsReading reading) => _uiUpdater?.PublishGpu(reading);

    private void OpenPopup()
    {
        if (_popup is null)
        {
            return;
        }

        _uiUpdater?.RefreshNow();
        _accountUiController?.RequestPopupOpenRefresh();

        if (_popup.IsVisible)
        {
            _popup.Activate();
        }
        else
        {
            _popup.ShowNearCursor();
        }
    }

    private async void LoadAccounts()
    {
        var accountUiController = _accountUiController;
        if (accountUiController is null)
        {
            return;
        }

        try
        {
            await accountUiController.LoadAsync(CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async void ExitApplication()
    {
        if (_isShuttingDown)
        {
            return;
        }

        _isShuttingDown = true;
        var outcome = SamplingShutdownOutcome.Completed;
        try
        {
            outcome = (await BeginShutdownAsync()).Outcome;
        }
        finally
        {
            Shutdown(outcome == SamplingShutdownOutcome.TimedOut ? 1 : 0);
        }
    }

    private void OnSessionEnding(object sender, SessionEndingCancelEventArgs e)
    {
        if (_isShuttingDown)
        {
            return;
        }

        _isShuttingDown = true;
        _ = BeginShutdownAsync();
        Shutdown();
    }

    private Task<SamplingShutdownResult> BeginShutdownAsync()
    {
        lock (_shutdownGate)
        {
            return _shutdownTask ??= StopSamplingAsync();
        }
    }

    private async Task<SamplingShutdownResult> StopSamplingAsync()
    {
        _uiUpdater?.Stop();
        var quotaTimedOut = _accountUiController is not null && await _accountUiController.StopAsync();
        var monitor = _monitor;
        var metricResult = monitor is null
            ? SamplingShutdownResult.Completed
            : await monitor.StopAsync(ShutdownGrace);

        return quotaTimedOut || metricResult.Outcome == SamplingShutdownOutcome.TimedOut
            ? SamplingShutdownResult.TimedOut
            : metricResult;
    }

    private void FailStartup()
    {
        System.Windows.MessageBox.Show(
            "BaboJUPulse could not start its tray icon. The application will close.",
            "BaboJUPulse",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        Shutdown(1);
    }
}
