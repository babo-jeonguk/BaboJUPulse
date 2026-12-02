using System.Windows.Threading;
using BaboJUPulse.Core.Metrics;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Tray;

/// <summary>
/// Owns UI-thread delivery for the tray surface. Sampling publishes the latest result
/// into a bounded buffer and asks for one drain; the drain and the freshness tick run
/// on the dispatcher. Stopping the updater suppresses a queued drain and further
/// publications before the tray resources are released.
/// </summary>
internal sealed class TrayUiUpdater
{
    private readonly TrayPopupViewModel _viewModel;
    private readonly TrayIconHost _trayIcon;
    private readonly Dispatcher _dispatcher;
    private readonly LatestMetricPublicationBuffer _publications = new();
    private readonly Func<QuotaAccountId, QuotaAccountState?>? _quotaStateProvider;
    private readonly Func<QuotaAccountId, bool>? _quotaEnabledProvider;
    private readonly DispatcherTimer _freshnessTimer;
    private volatile bool _stopped;

    public TrayUiUpdater(
        TrayPopupViewModel viewModel,
        TrayIconHost trayIcon,
        Dispatcher dispatcher,
        TimeSpan freshnessTickInterval,
        Func<QuotaAccountId, QuotaAccountState?>? quotaStateProvider = null,
        Func<QuotaAccountId, bool>? quotaEnabledProvider = null)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(trayIcon);
        ArgumentNullException.ThrowIfNull(dispatcher);

        _viewModel = viewModel;
        _trayIcon = trayIcon;
        _dispatcher = dispatcher;
        _quotaStateProvider = quotaStateProvider;
        _quotaEnabledProvider = quotaEnabledProvider;
        _freshnessTimer = new DispatcherTimer(DispatcherPriority.Normal, dispatcher)
        {
            Interval = freshnessTickInterval,
        };
        _freshnessTimer.Tick += OnFreshnessTick;
        _freshnessTimer.Start();
    }

    public void PublishCpu(CpuUtilizationReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        if (_stopped || _dispatcher.HasShutdownStarted)
        {
            return;
        }

        if (_publications.PublishCpu(reading))
        {
            ScheduleDrain();
        }
    }

    public void PublishRam(RamUsageReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        if (_stopped || _dispatcher.HasShutdownStarted)
        {
            return;
        }

        if (_publications.PublishRam(reading))
        {
            ScheduleDrain();
        }
    }

    public void PublishGpu(GpuMetricsReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        if (_stopped || _dispatcher.HasShutdownStarted)
        {
            return;
        }

        if (_publications.PublishGpu(reading))
        {
            ScheduleDrain();
        }
    }

    public void PublishQuota(QuotaAccountId accountId, QuotaAccountState? state, bool isEnabled)
    {
        if (_stopped || _dispatcher.HasShutdownStarted)
        {
            return;
        }

        if (_publications.PublishQuota(accountId, state, isEnabled))
        {
            ScheduleDrain();
        }
    }

    /// <summary>
    /// Evaluates freshness and updates the tooltip immediately, for example when the
    /// Tray Popup is reopening after the dispatcher was busy.
    /// </summary>
    public void RefreshNow()
    {
        if (_stopped)
        {
            return;
        }

        _viewModel.RefreshFreshness();
        if (_quotaStateProvider is not null)
        {
            foreach (var item in _viewModel.AccountList.Items.ToArray())
            {
                if (_quotaStateProvider(item.AccountId) is { } state)
                {
                    _viewModel.UpdateQuota(
                        item.AccountId,
                        state,
                        _quotaEnabledProvider?.Invoke(item.AccountId) ?? false);
                }
            }
        }

        UpdateTooltip();
    }

    public void Stop()
    {
        if (_stopped)
        {
            return;
        }

        _stopped = true;
        _publications.Stop();
        _freshnessTimer.Stop();
        _freshnessTimer.Tick -= OnFreshnessTick;
    }

    private void OnFreshnessTick(object? sender, EventArgs e) => RefreshNow();

    private void ScheduleDrain()
    {
        if (_stopped || _dispatcher.HasShutdownStarted)
        {
            return;
        }

        _ = _dispatcher.InvokeAsync(DrainPublications);
    }

    private void DrainPublications()
    {
        if (_stopped)
        {
            return;
        }

        var publications = _publications.Drain();
        if (publications.IsEmpty)
        {
            return;
        }

        if (publications.Cpu is not null)
        {
            _viewModel.UpdateCpu(publications.Cpu);
        }

        if (publications.Ram is not null)
        {
            _viewModel.UpdateRam(publications.Ram);
        }

        if (publications.Gpu is not null)
        {
            _viewModel.UpdateGpu(publications.Gpu);
        }

        if (publications.HasQuotaUpdate)
        {
            foreach (var publication in publications.QuotaPublications)
            {
                _viewModel.UpdateQuota(publication.AccountId, publication.State, publication.Enabled);
            }
        }

        UpdateTooltip();
    }

    private void UpdateTooltip() => _trayIcon.UpdateTooltip(_viewModel.TrayText);
}
