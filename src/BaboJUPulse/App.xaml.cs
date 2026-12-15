using System.Windows;
using BaboJUPulse.Core.Presentation;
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
    private TrayNotificationFeed? _notificationFeed;
    private SystemMetricsHost? _metricsHost;
    private AccountUiController? _accountUiController;
    private SystemThemeMonitor? _themeMonitor;
    private WindowThemeHelper? _windowThemeHelper;
    private Task<bool>? _shutdownTask;
    private volatile bool _isShuttingDown;
    private bool _disposed;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        AppStartup.Run(Start, FailStartup);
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
            DisposeTheme();
            _uiUpdater?.Stop();
            _uiUpdater = null;
            _notificationFeed?.Dispose();
            _notificationFeed = null;
            _ = BeginShutdownAsync();
            _metricsHost?.Dispose();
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
        InitializeTheme();

        _viewModel = new TrayPopupViewModel(_timeProvider, FreshnessExpiry, GpuFreshnessExpiry);
        _popup = new TrayPopup
        {
            DataContext = _viewModel,
        };
        AttachPopupTheme();

        // Take the application-lifetime collection owner before exposing the tray or
        // starting sampling. A confirmed second instance must not create a duplicate
        // tray or monitoring host; an access or storage failure keeps the ordinary
        // tray-first failure presentation.
        _accountUiController = AccountUiControllerFactory.TryCreate(
            _timeProvider,
            (accountId, state, isEnabled) => _uiUpdater?.PublishQuota(accountId, state, isEnabled),
            preferences => _notificationFeed?.ApplyPreferences(preferences),
            _popup,
            _viewModel,
            Dispatcher,
            out var accountFailureMessage,
            out var alreadyRunning);
        if (alreadyRunning)
        {
            _isShuttingDown = true;
            DisposeTheme();
            Shutdown(0);
            return;
        }

        _trayIcon = new TrayIconHost(OpenPopup, ExitApplication, NotifySystemThemeChanged);
        _notificationFeed = TrayNotificationFeed.Create(_trayIcon, _timeProvider);
        _uiUpdater = new TrayUiUpdater(
            _viewModel,
            _trayIcon,
            Dispatcher,
            FreshnessTickInterval,
            accountId => _accountUiController?.GetCurrentState(accountId),
            _notificationFeed);
        if (_accountUiController is null)
        {
            _viewModel.ShowQuotaUnavailable(
                string.IsNullOrWhiteSpace(accountFailureMessage)
                    ? "Quota monitoring is unavailable on this system."
                    : accountFailureMessage);
        }

        StartSampling();
        SessionEnding += OnSessionEnding;
        LoadAccounts();
    }

    private void InitializeTheme()
    {
        var monitor = new SystemThemeMonitor();
        _themeMonitor = monitor;
        var helper = new WindowThemeHelper(monitor);
        _windowThemeHelper = helper;
        helper.RegisterDialogHost();
        monitor.Initialize();
    }

    private void AttachPopupTheme()
    {
        if (_popup is null || _windowThemeHelper is null)
        {
            return;
        }

        _popup.ThemeHelper = _windowThemeHelper;
    }

    private void NotifySystemThemeChanged() => _themeMonitor?.NotifySystemThemeChanged();

    private void DisposeTheme()
    {
        _windowThemeHelper?.Dispose();
        _windowThemeHelper = null;
        _themeMonitor?.Dispose();
        _themeMonitor = null;
    }

    private void StartSampling()
    {
        if (_uiUpdater is not { } updater)
        {
            return;
        }

        _metricsHost = new SystemMetricsHost(
            _timeProvider,
            SamplingInterval,
            GpuSamplingInterval,
            updater.PublishCpu,
            updater.PublishRam,
            updater.PublishGpu);
        _metricsHost.Start();
    }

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
        var timedOut = false;
        try
        {
            timedOut = await BeginShutdownAsync();
        }
        finally
        {
            Shutdown(timedOut ? 1 : 0);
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

    private Task<bool> BeginShutdownAsync()
    {
        lock (_shutdownGate)
        {
            return _shutdownTask ??= StopSamplingAsync();
        }
    }

    private async Task<bool> StopSamplingAsync()
    {
        _uiUpdater?.Stop();
        var quotaTimedOut = _accountUiController is not null && await _accountUiController.StopAsync();
        var metricsTimedOut = _metricsHost is not null && await _metricsHost.StopAsync(ShutdownGrace);
        return quotaTimedOut || metricsTimedOut;
    }

    private void FailStartup()
    {
        DisposeTheme();
        AppStartup.ShowStartupFailure();
        Shutdown(1);
    }
}
