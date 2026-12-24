using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using BaboJUPulse.Core.Metrics;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

public sealed class TrayPopupViewModel : INotifyPropertyChanged
{
    private const double Gibibyte = 1024.0 * 1024 * 1024;
    private const int MaximumFeedbackNotices = 32;

    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _freshnessExpiry;
    private readonly TimeSpan _gpuFreshnessExpiry;
    private readonly ObservableCollection<TrayFeedbackNotice> _feedbackNotices = [];
    private string _cpuValue = "Warming up";
    private string _cpuStatus = "Waiting for the first CPU baseline.";
    private string _cpuRetained = string.Empty;
    private string _cpuAccessibleName = "CPU utilization warming up";
    private string _ramValue = "Starting";
    private string _ramDetail = "Reading physical memory.";
    private string _ramStatus = string.Empty;
    private string _ramRetained = string.Empty;
    private string _ramAccessibleName = "RAM usage not yet available";
    private string _gpuLabel = "GPU";
    private string _gpuValue = "Starting";
    private string _gpuDetail = "Waiting for the first GPU sample.";
    private string _gpuStatus = string.Empty;
    private string _gpuRetained = string.Empty;
    private string _gpuAccessibleName = "GPU metrics not yet available";
    private string _trayText = "BaboJUPulse";
    private string _preferencesNotice = string.Empty;
    private string _quotaNoticeText = string.Empty;
    private string _accountCollectionNoticeText = string.Empty;
    private bool _hasPreferencesNotice;
    private bool _hasQuotaNotice;
    private bool _hasAccountCollectionNotice;
    private CpuUtilizationReading? _cpuReading;
    private RamUsageReading? _ramReading;
    private GpuMetricsReading? _gpuReading;
    private bool _cpuHasCurrent;
    private bool _ramHasCurrent;
    private bool _gpuUtilizationHasCurrent;
    private bool _cpuIsStale;
    private bool _ramIsStale;
    private bool _gpuIsStale;


    public TrayPopupViewModel(
        TimeProvider timeProvider,
        TimeSpan freshnessExpiry,
        TimeSpan? gpuFreshnessExpiry = null)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        if (freshnessExpiry <= TimeSpan.Zero)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(freshnessExpiry, TimeSpan.Zero);
        }

        _gpuFreshnessExpiry = gpuFreshnessExpiry ?? freshnessExpiry;
        if (_gpuFreshnessExpiry <= TimeSpan.Zero)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(_gpuFreshnessExpiry, TimeSpan.Zero);
        }

        _timeProvider = timeProvider;
        _freshnessExpiry = freshnessExpiry;
        AccountList = new AccountListViewModel(timeProvider);
        FeedbackNotices = new ReadOnlyObservableCollection<TrayFeedbackNotice>(_feedbackNotices);
        _feedbackNotices.CollectionChanged += (_, _) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasFeedbackNotices)));
        AccountList.PropertyChanged += OnAccountListPropertyChanged;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public AccountListViewModel AccountList { get; }

    public ReadOnlyObservableCollection<TrayFeedbackNotice> FeedbackNotices { get; }

    public bool HasFeedbackNotices => _feedbackNotices.Count > 0;

    public bool IsExplicitManualReadRunning => AccountList.IsExplicitManualReadRunning;

    public MetricPresentationViewModel Metrics { get; } = new();

    public string CpuValue
    {
        get => _cpuValue;
        private set => SetField(ref _cpuValue, value);
    }

    public string CpuStatus
    {
        get => _cpuStatus;
        private set => SetField(ref _cpuStatus, value);
    }

    public string CpuRetained
    {
        get => _cpuRetained;
        private set => SetField(ref _cpuRetained, value);
    }

    public string CpuAccessibleName
    {
        get => _cpuAccessibleName;
        private set => SetField(ref _cpuAccessibleName, value);
    }

    public string RamValue
    {
        get => _ramValue;
        private set => SetField(ref _ramValue, value);
    }

    public string RamDetail
    {
        get => _ramDetail;
        private set => SetField(ref _ramDetail, value);
    }

    public string RamStatus
    {
        get => _ramStatus;
        private set => SetField(ref _ramStatus, value);
    }

    public string RamRetained
    {
        get => _ramRetained;
        private set => SetField(ref _ramRetained, value);
    }

    public string RamAccessibleName
    {
        get => _ramAccessibleName;
        private set => SetField(ref _ramAccessibleName, value);
    }

    public string GpuLabel
    {
        get => _gpuLabel;
        private set => SetField(ref _gpuLabel, value);
    }

    public string GpuValue
    {
        get => _gpuValue;
        private set => SetField(ref _gpuValue, value);
    }

    public string GpuDetail
    {
        get => _gpuDetail;
        private set => SetField(ref _gpuDetail, value);
    }

    public string GpuStatus
    {
        get => _gpuStatus;
        private set => SetField(ref _gpuStatus, value);
    }

    public string GpuRetained
    {
        get => _gpuRetained;
        private set => SetField(ref _gpuRetained, value);
    }

    public string GpuAccessibleName
    {
        get => _gpuAccessibleName;
        private set => SetField(ref _gpuAccessibleName, value);
    }

    public string TrayText
    {
        get => _trayText;
        private set => SetField(ref _trayText, value);
    }

    public string PreferencesNotice
    {
        get => _preferencesNotice;
        private set => SetField(ref _preferencesNotice, value);
    }

    public bool HasPreferencesNotice
    {
        get => _hasPreferencesNotice;
        private set => SetField(ref _hasPreferencesNotice, value);
    }

    /// <summary>
    /// The last account action result. It stays only while the selected account has nothing
    /// newer to show, so a tick, a publication, or a selection change can clear it.
    /// </summary>
    public string QuotaNoticeText
    {
        get => _quotaNoticeText;
        private set => SetField(ref _quotaNoticeText, value);
    }

    public bool HasQuotaNotice
    {
        get => _hasQuotaNotice;
        private set => SetField(ref _hasQuotaNotice, value);
    }

    /// <summary>
    /// Persistent state of the local **Account Collection**. It is independent of the
    /// selected account and of transient action notices.
    /// </summary>
    public string AccountCollectionNoticeText
    {
        get => _accountCollectionNoticeText;
        private set => SetField(ref _accountCollectionNoticeText, value);
    }

    public bool HasAccountCollectionNotice
    {
        get => _hasAccountCollectionNotice;
        private set => SetField(ref _hasAccountCollectionNotice, value);
    }

    public void ShowPreferencesNotice(string? message)
    {
        PreferencesNotice = string.IsNullOrWhiteSpace(message) ? string.Empty : message;
        HasPreferencesNotice = !string.IsNullOrEmpty(PreferencesNotice);
    }

    public void UpdateCpu(CpuUtilizationReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        _cpuReading = reading;
        ApplyCpu();
        UpdateTrayText();
    }

    public void UpdateRam(RamUsageReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        _ramReading = reading;
        ApplyRam();
        UpdateTrayText();
    }

    public void UpdateGpu(GpuMetricsReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        _gpuReading = reading;
        ApplyGpu();
        UpdateTrayText();
    }

    public void UpdateQuota(QuotaAccountId accountId, QuotaAccountState? state, bool isEnabled)
    {
        var hadAccounts = AccountList.Items.Count > 0;
        var wasSelected = AccountList.SelectedAccountId == accountId.Value;
        AccountList.Update(accountId, state, isEnabled);
        if (AccountList.Items.Count == 0)
        {
            ClearQuotaNotice();
            return;
        }

        if (!hadAccounts)
        {
            ClearAccountCollectionNotice();
        }

        if (wasSelected || AccountList.SelectedAccount is not null)
        {
            ReconcileQuotaNoticeWithSelection();
        }
    }

    public void ShowQuotaUnavailable(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        AccountList.ClearSelection();
        ShowAccountCollectionNotice(message);
    }

    public void ShowQuotaNotice(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        QuotaNoticeText = message;
        HasQuotaNotice = true;
    }

    /// <summary>
    /// Retains one distinct account-operation fallback notice with its severity until it
    /// is read and dismissed. It is independent of regular quota notices, collection
    /// recovery, and quota refresh. Identical messages are deduplicated and warning
    /// severity wins over information for the same message.
    /// </summary>
    public void ShowFeedbackNotice(string message, TrayNoticeSeverity severity)
    {
        var notice = new TrayFeedbackNotice(message, severity);
        for (var index = 0; index < _feedbackNotices.Count; index++)
        {
            var existing = _feedbackNotices[index];
            if (!string.Equals(existing.Message, message, StringComparison.Ordinal))
            {
                continue;
            }

            if (existing.Severity != severity && severity == TrayNoticeSeverity.Warning)
            {
                _feedbackNotices[index] = notice;
            }

            return;
        }

        if (_feedbackNotices.Count >= MaximumFeedbackNotices)
        {
            return;
        }

        _feedbackNotices.Add(notice);
    }

    public void DismissFeedbackNotice(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        for (var index = 0; index < _feedbackNotices.Count; index++)
        {
            if (string.Equals(_feedbackNotices[index].Message, message, StringComparison.Ordinal))
            {
                _feedbackNotices.RemoveAt(index);
                return;
            }
        }
    }

    /// <summary>
    /// Publishes a persistent collection-level notice. It replaces a transient action
    /// notice so the same recovery reason is not shown twice.
    /// </summary>
    public void ShowAccountCollectionNotice(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        ClearQuotaNotice();
        AccountCollectionNoticeText = message;
        HasAccountCollectionNotice = true;
    }

    public void ClearAccountCollectionNotice()
    {
        AccountCollectionNoticeText = string.Empty;
        HasAccountCollectionNotice = false;
    }

    public void RefreshFreshness()
    {
        ApplyCpu();
        ApplyRam();
        ApplyGpu();
        AccountList.Refresh();
        ReconcileQuotaNoticeWithSelection();
        UpdateTrayText();
    }

    private void OnAccountListPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(AccountListViewModel.SelectedAccount), StringComparison.Ordinal))
        {
            ReconcileQuotaNoticeWithSelection();
        }
        else if (string.Equals(
                     e.PropertyName,
                     nameof(AccountListViewModel.IsExplicitManualReadRunning),
                     StringComparison.Ordinal))
        {
            RaisePropertyChanged(nameof(IsExplicitManualReadRunning));
        }
    }

    private void RaisePropertyChanged(string? propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private void ClearQuotaNotice()
    {
        QuotaNoticeText = string.Empty;
        HasQuotaNotice = false;
    }

    private void ReconcileQuotaNoticeWithSelection()
    {
        if (AccountList.SelectedState is not { Observation: null } state ||
            state.Status is QuotaRefreshStatus.Waiting or
                QuotaRefreshStatus.NotChecked or
                QuotaRefreshStatus.Refreshing or
                QuotaRefreshStatus.Ready)
        {
            ClearQuotaNotice();
        }
    }

    private void ApplyCpu()
    {
        var reading = _cpuReading;
        if (reading is null)
        {
            return;
        }

        CpuRetained = FormatRetainedCpu(reading.Retained);
        _cpuHasCurrent = false;
        _cpuIsStale = false;
        double? meterPercent = null;
        var visualState = MetricVisualState.Unavailable;
        var observedAt = reading.Retained?.ObservedAt;
        var isRetained = reading.Retained is not null;
        switch (reading.Availability)
        {
            case CpuUtilizationAvailability.Available when reading.Current is not null:
                var current = reading.Current;
                if (IsFresh(current.ObservedAt, _freshnessExpiry))
                {
                    _cpuHasCurrent = true;
                    CpuRetained = string.Empty;
                    CpuValue = FormatPercent(current.Percent);
                    CpuStatus = FormatObserved(current.ObservedAt);
                    CpuAccessibleName = string.Create(
                        CultureInfo.CurrentCulture,
                        $"CPU utilization {current.Percent:0.0} percent, observed {current.ObservedAt.ToLocalTime():HH:mm:ss}");
                    meterPercent = MetricPercentage.Normalize(current.Percent);
                    visualState = MetricVisualState.Current;
                    observedAt = current.ObservedAt;
                    isRetained = false;
                }
                else
                {
                    _cpuIsStale = true;
                    CpuValue = "Stale";
                    CpuStatus = "No current CPU reading.";
                    CpuRetained = FormatRetainedCpu(current);
                    CpuAccessibleName = string.Create(
                        CultureInfo.CurrentCulture,
                        $"CPU utilization stale, last sample {current.Percent:0.0} percent at {current.ObservedAt.ToLocalTime():HH:mm:ss}");
                    visualState = MetricVisualState.Stale;
                    observedAt = current.ObservedAt;
                    isRetained = true;
                }

                break;
            case CpuUtilizationAvailability.WarmingUp:
                CpuValue = "Warming up";
                CpuStatus = "Waiting for the first CPU baseline.";
                CpuAccessibleName = "CPU utilization warming up, waiting for the first baseline";
                visualState = MetricVisualState.WarmingUp;
                break;
            case CpuUtilizationAvailability.UnsupportedAggregateCoverage:
                CpuValue = "Unavailable";
                CpuStatus = "System-wide CPU coverage is unavailable.";
                CpuAccessibleName = "CPU utilization unavailable, system-wide coverage unavailable";
                visualState = MetricVisualState.Unsupported;
                break;
            case CpuUtilizationAvailability.Failed:
                CpuValue = "Unavailable";
                CpuStatus = "CPU read failed.";
                CpuAccessibleName = "CPU utilization unavailable, read failed";
                visualState = MetricVisualState.Unavailable;
                break;
            default:
                CpuValue = "Unavailable";
                CpuStatus = "CPU state is unavailable.";
                CpuAccessibleName = "CPU utilization unavailable";
                visualState = MetricVisualState.Unavailable;
                break;
        }

        Metrics.UpdateCpu(new MetricRowState(
            "CPU",
            CpuValue,
            string.Empty,
            CpuStatus,
            CpuRetained,
            CpuAccessibleName)
        {
            MeterPercent = meterPercent,
            VisualState = visualState,
            ObservedAt = observedAt,
            IsRetained = isRetained,
        });
    }

    private void ApplyRam()
    {
        var reading = _ramReading;
        if (reading is null)
        {
            return;
        }

        RamRetained = FormatRetainedRam(reading.Retained);
        _ramHasCurrent = false;
        _ramIsStale = false;
        double? meterPercent = null;
        var visualState = MetricVisualState.Unavailable;
        var observedAt = reading.Retained?.ObservedAt;
        var isRetained = reading.Retained is not null;
        if (reading.Availability == RamUsageAvailability.Available && reading.Current is not null)
        {
            var current = reading.Current;
            if (IsFresh(current.ObservedAt, _freshnessExpiry))
            {
                _ramHasCurrent = true;
                RamRetained = string.Empty;
                RamValue = FormatPercent(current.UsedPercent);
                RamDetail = string.Create(
                    CultureInfo.CurrentCulture,
                    $"{current.UsedBytes / Gibibyte:0.0} / {current.TotalBytes / Gibibyte:0.0} GiB used");
                RamStatus = FormatObserved(current.ObservedAt);
                RamAccessibleName = string.Create(
                    CultureInfo.CurrentCulture,
                    $"RAM usage {current.UsedPercent:0.0} percent, {current.UsedBytes / Gibibyte:0.0} of {current.TotalBytes / Gibibyte:0.0} GiB used, observed {current.ObservedAt.ToLocalTime():HH:mm:ss}");
                meterPercent = current.TotalBytes > 0
                    ? MetricPercentage.Normalize(current.UsedPercent)
                    : null;
                visualState = MetricVisualState.Current;
                observedAt = current.ObservedAt;
                isRetained = false;
            }
            else
            {
                _ramIsStale = true;
                RamValue = "Stale";
                RamDetail = "Physical memory";
                RamStatus = "No current RAM reading.";
                RamRetained = FormatRetainedRam(current);
                RamAccessibleName = string.Create(
                    CultureInfo.CurrentCulture,
                    $"RAM usage stale, last sample {current.UsedBytes / Gibibyte:0.0} of {current.TotalBytes / Gibibyte:0.0} GiB at {current.ObservedAt.ToLocalTime():HH:mm:ss}");
                visualState = MetricVisualState.Stale;
                observedAt = current.ObservedAt;
                isRetained = true;
            }
        }
        else
        {
            RamValue = "Unavailable";
            RamDetail = "Physical memory";
            RamStatus = "RAM read failed.";
            RamAccessibleName = "RAM usage unavailable, read failed";
            visualState = MetricVisualState.Unavailable;
        }

        Metrics.UpdateRam(new MetricRowState(
            "RAM",
            RamValue,
            RamDetail,
            RamStatus,
            RamRetained,
            RamAccessibleName)
        {
            MeterPercent = meterPercent,
            VisualState = visualState,
            ObservedAt = observedAt,
            IsRetained = isRetained,
        });
    }

    private void ApplyGpu()
    {
        var reading = _gpuReading;
        if (reading is null)
        {
            return;
        }

        var presentation = GpuMetricsPresenter.Describe(
            reading,
            _timeProvider.GetUtcNow(),
            _gpuFreshnessExpiry);
        GpuLabel = presentation.Label;
        GpuValue = presentation.Value;
        GpuDetail = presentation.Detail;
        GpuStatus = presentation.Status;
        GpuRetained = presentation.Retained;
        _gpuUtilizationHasCurrent = presentation.UtilizationHasCurrent;
        _gpuIsStale = presentation.IsStale;
        GpuAccessibleName = presentation.AccessibleName;
        Metrics.UpdateGpu(
            presentation.UtilizationRow,
            presentation.DedicatedRow);
    }

    private bool IsFresh(DateTimeOffset observedAt, TimeSpan expiry)
    {
        var age = _timeProvider.GetUtcNow() - observedAt;
        return age < expiry;
    }

    private void UpdateTrayText() => TrayText = Metrics.BuildTrayText(
        CpuValue,
        _cpuHasCurrent,
        _cpuIsStale,
        RamValue,
        _ramHasCurrent,
        _ramIsStale,
        GpuValue,
        _gpuUtilizationHasCurrent,
        _gpuIsStale);

    private static string FormatPercent(double percent) =>
        string.Create(CultureInfo.CurrentCulture, $"{percent:0.0}%");

    private static string FormatClock(DateTimeOffset observedAt) =>
        observedAt.ToLocalTime().ToString("HH:mm:ss", CultureInfo.CurrentCulture);

    private static string FormatObserved(DateTimeOffset observedAt) =>
        string.Create(CultureInfo.CurrentCulture, $"Observed {FormatClock(observedAt)}");

    private static string FormatRetainedCpu(CpuUtilizationSample? retained) =>
        retained is null
            ? string.Empty
            : string.Create(
                CultureInfo.CurrentCulture,
                $"Last sample {retained.Percent:0.0}% at {retained.ObservedAt.ToLocalTime():HH:mm:ss} (stale)");

    private static string FormatRetainedRam(RamUsageSample? retained) =>
        retained is null
            ? string.Empty
            : string.Create(
                CultureInfo.CurrentCulture,
                $"Last sample {retained.UsedBytes / Gibibyte:0.0} / {retained.TotalBytes / Gibibyte:0.0} GiB at {retained.ObservedAt.ToLocalTime():HH:mm:ss} (stale)");

    private void SetField(ref string field, string value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (string.Equals(field, value, StringComparison.Ordinal))
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private void SetField(ref bool field, bool value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (field == value)
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
