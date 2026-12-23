using System.Windows.Threading;
using BaboJUPulse.Core.Metrics;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Tray;

/// <summary>
/// Owns UI-thread delivery for the tray surface. Sampling publishes the latest result
/// into a bounded buffer and asks for one drain; the drain and the freshness tick run
/// on the dispatcher. Stopping the updater suppresses a queued drain and further
/// publications before the tray resources are released. Quota display resolves the
/// current authoritative state for each dirty id instead of replaying a payload;
/// notifications keep receiving the full stamped publications through their own feed.
/// </summary>
internal sealed class TrayUiUpdater
{
    internal static TryReadQuotaState NotReadyQuotaSource => QuotaDisplayDelivery.NotReady;

    private readonly TrayPopupViewModel _viewModel;
    private readonly TrayIconHost _trayIcon;
    private readonly Dispatcher _dispatcher;
    private readonly LatestMetricPublicationBuffer _publications = new();
    private readonly QuotaDisplayDelivery _quotaDelivery;
    private readonly TrayNotificationFeed? _notifications;
    private readonly DispatcherTimer _freshnessTimer;
    private volatile bool _stopped;

    public TrayUiUpdater(
        TrayPopupViewModel viewModel,
        TrayIconHost trayIcon,
        Dispatcher dispatcher,
        TimeSpan freshnessTickInterval,
        TryReadQuotaState quotaStateProvider,
        TrayNotificationFeed? notifications = null)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(trayIcon);
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(quotaStateProvider);

        _viewModel = viewModel;
        _trayIcon = trayIcon;
        _dispatcher = dispatcher;
        _quotaDelivery = new QuotaDisplayDelivery(
            quotaStateProvider,
            (accountId, state, isEnabled) => _viewModel.UpdateQuota(accountId, state, isEnabled));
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

    public void PublishQuota(QuotaAccountId accountId, QuotaAccountState? state, bool isEnabled)
    {
        if (_stopped || _dispatcher.HasShutdownStarted)
        {
            return;
        }

        _notifications?.PublishQuota(accountId, state, isEnabled);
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

        _viewModel.RefreshFreshness();
        var visible = _viewModel.AccountList.Items.Select(item => item.AccountId).ToArray();
        var visibleSet = visible.ToHashSet();
        var seen = new HashSet<QuotaAccountId>(visible);
        var ids = new List<QuotaAccountId>(visible);
        foreach (var deferred in _quotaDelivery.DeferredAccountIds)
        {
            if (seen.Add(deferred))
            {
                ids.Add(deferred);
            }
        }

        foreach (var accountId in ids)
        {
            var isVisible = visibleSet.Contains(accountId);
            var resolved = _quotaDelivery.ApplyCurrent(accountId, out var state);
            if (resolved && isVisible && state is not null)
            {
                _notifications?.PublishQuota(accountId, state, state.IsEnabled);
            }
        }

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
        _quotaDelivery.Stop();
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

        foreach (var accountId in publications.DirtyQuotaAccounts)
        {
            _ = _quotaDelivery.ApplyCurrent(accountId);
        }

        UpdateTooltip();
        _notifications?.Evaluate();
    }

    private void UpdateTooltip() => _trayIcon.UpdateTooltip(_viewModel.TrayText);
}
