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
    private static readonly TimeSpan FreshnessTickInterval = TimeSpan.FromSeconds(1);

    private readonly CancellationTokenSource _shutdown = new();
    private readonly TimeProvider _timeProvider = TimeProvider.System;
    private TrayPopup? _popup;
    private TrayPopupViewModel? _viewModel;
    private TrayIconHost? _trayIcon;
    private TrayUiUpdater? _uiUpdater;
    private Task? _samplingTask;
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
            _shutdown.Cancel();
            _trayIcon?.Dispose();
            _trayIcon = null;
            _popup?.CloseForExit();
            _popup = null;
            _ = _samplingTask?.Exception;
            _shutdown.Dispose();
        }

        _disposed = true;
    }

    private void Start()
    {
        _viewModel = new TrayPopupViewModel(_timeProvider, FreshnessExpiry);
        _popup = new TrayPopup
        {
            DataContext = _viewModel,
        };
        _trayIcon = new TrayIconHost(OpenPopup, ExitApplication);
        _uiUpdater = new TrayUiUpdater(
            _viewModel,
            _trayIcon,
            Dispatcher,
            FreshnessTickInterval);
        StartSampling();
        SessionEnding += OnSessionEnding;
    }

    private void StartSampling()
    {
        var cpuSource = new WindowsCpuTimesSource(_timeProvider);
        var memorySource = new WindowsMemoryStatusSource(_timeProvider);

        var monitor = new SystemMetricsMonitor(
            _ => Task.FromResult(cpuSource.Read()),
            _ => Task.FromResult(memorySource.Read()),
            SamplingInterval,
            PublishCpu,
            PublishRam);

        _samplingTask = Task.Run(() => monitor.RunAsync(_shutdown.Token), CancellationToken.None);
    }

    private void PublishCpu(CpuUtilizationReading reading) => _uiUpdater?.PublishCpu(reading);

    private void PublishRam(RamUsageReading reading) => _uiUpdater?.PublishRam(reading);

    private void OpenPopup()
    {
        if (_popup is null)
        {
            return;
        }

        _uiUpdater?.RefreshNow();

        if (_popup.IsVisible)
        {
            _popup.Activate();
        }
        else
        {
            _popup.ShowNearCursor();
        }
    }

    private void ExitApplication()
    {
        if (_isShuttingDown)
        {
            return;
        }

        _isShuttingDown = true;
        _shutdown.Cancel();
        Shutdown();
    }

    private void OnSessionEnding(object sender, SessionEndingCancelEventArgs e) => ExitApplication();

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
