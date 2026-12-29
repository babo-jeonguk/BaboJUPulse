using System.Windows;
using BaboJUPulse.Core.Presentation.Popup;
using BaboJUPulse.Core.SharedDomain.Notifications;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;
using BaboJUPulse.SystemMetrics;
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
    private bool _popupOpenInProgress;
    private TrayPopupViewModel? _viewModel;
    private TrayIconHost? _trayIcon;
    private TrayUiUpdater? _uiUpdater;
    private NotificationDelivery? _notifications;
    private SystemMetricsHost? _metricsHost;
    private readonly ApplicationThemeRuntime _themeRuntime = new();
    private AccountUiController? _accountUiController;
    private Task<bool>? _shutdownTask;
    private volatile bool _isShuttingDown;
    private bool _themeInitialized;
    private bool _disposed;

    protected override void OnStartup(StartupEventArgs e)
    {
        AppStartup.RequestSoftwareRendering();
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
            _notifications?.Stop();
            _notifications = null;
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

    private void CreateAccountUiController(
        ProviderCatalog providers,
        TrayPopup popup,
        TrayPopupViewModel viewModel,
        out string accountFailureMessage,
        out bool alreadyRunning)
    {
        _accountUiController = AccountUiControllerFactory.TryCreate(
            _timeProvider,
            providers,
            accountId => _uiUpdater?.InvalidateQuota(accountId),
            preferences => _notifications?.ApplyPreferences(preferences),
            _themeRuntime.AttachDialog,
            popup,
            viewModel,
            Dispatcher,
            out accountFailureMessage,
            out alreadyRunning);
    }

    private void Start()
    {
        _themeRuntime.Initialize();
        _themeInitialized = true;

        var providers = AccountUiControllerFactory.CreateProviderCatalog();
        var viewModel = new TrayPopupViewModel(_timeProvider, providers, FreshnessExpiry, GpuFreshnessExpiry);
        _viewModel = viewModel;
        var popup = new TrayPopup
        {
            DataContext = viewModel,
        };
        _popup = popup;
        _themeRuntime.AttachPopup(popup);

        // Take the application-lifetime collection owner before exposing the tray or
        // starting sampling. A confirmed second instance must not create a duplicate
        // tray or monitoring host; an access or storage failure keeps the ordinary
        // tray-first failure presentation.
        CreateAccountUiController(
            providers,
            popup,
            viewModel,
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
        _notifications = NotificationDeliveryFactory.Create(_trayIcon, _timeProvider, providers, _accountUiController);
        _uiUpdater = new TrayUiUpdater(
            _viewModel,
            _trayIcon,
            Dispatcher,
            FreshnessTickInterval,
            _accountUiController?.QuotaDisplay,
            _notifications);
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

    private void NotifySystemThemeChanged() => _themeRuntime.NotifySystemThemeChanged();

    private void DisposeTheme() => _themeRuntime.Dispose();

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
        if (_isShuttingDown || _popupOpenInProgress || _popup is not { } popup)
        {
            return;
        }

        _popupOpenInProgress = true;
        try
        {
            _uiUpdater?.RefreshNow();
            _accountUiController?.RequestPopupOpenRefresh();

            popup.ShowNearCursor();
        }
        finally
        {
            _popupOpenInProgress = false;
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
        _popup?.BeginExit();
        _uiUpdater?.Stop();
        var quotaTimedOut = _accountUiController is not null && await _accountUiController.StopAsync();
        var metricsTimedOut = _metricsHost is not null && await _metricsHost.StopAsync(ShutdownGrace);
        return quotaTimedOut || metricsTimedOut;
    }

    internal bool ThemeInitialized => _themeInitialized;

    internal bool IsShuttingDown => _isShuttingDown;

    internal void ShutdownAfterStartupFailure()
    {
        _isShuttingDown = true;
        Shutdown(1);
    }

    private void FailStartup() =>
        AppStartup.HandleStartupFailure(this, _themeRuntime);
}
