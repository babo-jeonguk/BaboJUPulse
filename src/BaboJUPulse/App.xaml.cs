using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Markup;
using BaboJUPulse.Core.Metrics;
using BaboJUPulse.Core.Sampling;
using BaboJUPulse.Infrastructure;
using BaboJUPulse.Tray;

namespace BaboJUPulse;

public partial class App : System.Windows.Application, IDisposable
{
    private readonly CancellationTokenSource _shutdown = new();
    private TrayPopup? _popup;
    private TrayPopupViewModel? _viewModel;
    private TrayIconHost? _trayIcon;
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
        _viewModel = new TrayPopupViewModel();
        _popup = new TrayPopup
        {
            DataContext = _viewModel,
        };
        _trayIcon = new TrayIconHost(TogglePopup, ExitApplication);
        StartSampling();
        SessionEnding += OnSessionEnding;
    }

    private void StartSampling()
    {
        var timeProvider = TimeProvider.System;
        var cpuSource = new WindowsCpuTimesSource(timeProvider);
        var memorySource = new WindowsMemoryStatusSource(timeProvider);

        var monitor = new SystemMetricsMonitor(
            _ => Task.FromResult(cpuSource.Read()),
            _ => Task.FromResult(memorySource.Read()),
            TimeSpan.FromSeconds(1),
            PublishCpu,
            PublishRam);

        _samplingTask = Task.Run(() => monitor.RunAsync(_shutdown.Token), CancellationToken.None);
    }

    private void PublishCpu(CpuUtilizationReading reading)
    {
        if (_isShuttingDown || Dispatcher.HasShutdownStarted)
        {
            return;
        }

        _ = Dispatcher.InvokeAsync(() =>
        {
            if (_isShuttingDown)
            {
                return;
            }

            _viewModel?.UpdateCpu(reading);
            UpdateTrayTooltip();
        });
    }

    private void PublishRam(RamUsageReading reading)
    {
        if (_isShuttingDown || Dispatcher.HasShutdownStarted)
        {
            return;
        }

        _ = Dispatcher.InvokeAsync(() =>
        {
            if (_isShuttingDown)
            {
                return;
            }

            _viewModel?.UpdateRam(reading);
            UpdateTrayTooltip();
        });
    }

    private void UpdateTrayTooltip()
    {
        if (_viewModel is not null)
        {
            _trayIcon?.UpdateTooltip(_viewModel.TrayText);
        }
    }

    private void TogglePopup()
    {
        if (_popup is null)
        {
            return;
        }

        if (_popup.IsVisible)
        {
            _popup.Hide();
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
