using System.Windows.Threading;
using BaboJUPulse.Core.Presentation.Popup;
using BaboJUPulse.Core.Presentation.Popup.Metrics;
using BaboJUPulse.Core.SharedDomain.Notifications;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Ram;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Tray;

/// <summary>
/// Owns UI-thread delivery for the tray surface. Sampling publishes the latest result
/// into a bounded buffer and asks for one drain; the drain and the freshness tick run
/// on the dispatcher. Stopping the updater suppresses a queued drain and further
/// publications before the tray resources are released. <see cref="QuotaDisplayDelivery"/>
/// decides what each account row shows. <see cref="NotificationDelivery"/> receives the metric
/// readings here and reads the quota states itself.
/// </summary>
internal sealed class TrayUiUpdater
{
    private readonly TrayPopupViewModel _viewModel;
    private readonly TrayIconHost _trayIcon;
    private readonly Dispatcher _dispatcher;
    private readonly LatestMetricPublicationBuffer _publications = new();
    private readonly QuotaDisplayDelivery _quotaDelivery;
    private readonly NotificationDelivery? _notifications;
    private readonly DispatcherTimer _freshnessTimer;
    private volatile bool _stopped;

    public TrayUiUpdater(
        TrayPopupViewModel viewModel,
        TrayIconHost trayIcon,
        Dispatcher dispatcher,
        TimeSpan freshnessTickInterval,
        QuotaDisplayDelivery? quotaDelivery,
        NotificationDelivery? notifications = null)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(trayIcon);
        ArgumentNullException.ThrowIfNull(dispatcher);

        _viewModel = viewModel;
        _trayIcon = trayIcon;
        _dispatcher = dispatcher;
        // Without an account host nothing can be resolved, so no row is ever removed.
        _quotaDelivery = quotaDelivery
            ?? new QuotaDisplayDelivery(viewModel, QuotaDisplayDelivery.NotReady);
        _notifications = notifications;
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

        _notifications?.PublishCpu(reading);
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

        _notifications?.PublishRam(reading);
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

        _notifications?.PublishGpu(reading);
        if (_publications.PublishGpu(reading))
        {
            ScheduleDrain();
        }
    }

    /// <summary>
    /// Marks one Account as changed. It can run under the Account's locks, so it only schedules
    /// the read.
    /// </summary>
    public void InvalidateQuota(QuotaAccountId accountId)
    {
        if (_stopped || _dispatcher.HasShutdownStarted)
        {
            return;
        }

        if (_publications.InvalidateQuota(accountId))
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

        _viewModel.RefreshMetricFreshness();
        _quotaDelivery.ReconcileVisible();
        UpdateTooltip();
        _notifications?.Evaluate();
    }

    public void Stop()
    {
        if (_stopped)
        {
            return;
        }

        _stopped = true;
        _quotaDelivery.StopReconciliation();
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

        _quotaDelivery.ReconcileDirty(publications.DirtyQuotaAccounts);
        UpdateTooltip();
        _notifications?.Evaluate();
    }

    private void UpdateTooltip() => _trayIcon.UpdateTooltip(_viewModel.TrayText);
}
