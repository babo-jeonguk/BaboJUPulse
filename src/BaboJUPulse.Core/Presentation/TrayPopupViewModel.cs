using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using BaboJUPulse.Core.Metrics;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

public sealed class TrayPopupViewModel : INotifyPropertyChanged
{
    private const double Gibibyte = 1024.0 * 1024 * 1024;

    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _freshnessExpiry;
    private readonly TimeSpan _gpuFreshnessExpiry;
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
        Quota = new QuotaPopupViewModel(timeProvider);
        AccountList.PropertyChanged += OnAccountListPropertyChanged;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public QuotaPopupViewModel Quota { get; }

    public AccountListViewModel AccountList { get; } = new();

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
        var wasSelected = AccountList.SelectedAccountId == accountId.Value;
        AccountList.Update(accountId, state, isEnabled);
        if (AccountList.Items.Count == 0)
        {
            Quota.Clear();
            return;
        }

        if (wasSelected || AccountList.SelectedAccount is not null)
        {
            RenderSelectedQuota();
        }
    }

    public void ShowQuotaUnavailable(string message)
    {
        AccountList.ClearSelection();
        Quota.ShowUnavailable(message);
    }

    public void ShowQuotaNotice(string message) => Quota.ShowNotice(message);

    public void RefreshFreshness()
    {
        ApplyCpu();
        ApplyRam();
        ApplyGpu();
        AccountList.Refresh();
        RenderSelectedQuota();
        UpdateTrayText();
    }

    private void OnAccountListPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(AccountListViewModel.SelectedAccount), StringComparison.Ordinal))
        {
            RenderSelectedQuota();
        }
    }

    private void RenderSelectedQuota()
    {
        if (AccountList.SelectedState is not { } state)
        {
            Quota.Clear();
            return;
        }

        Quota.Update(state, AccountList.SelectedEnabled);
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
                }

                break;
            case CpuUtilizationAvailability.WarmingUp:
                CpuValue = "Warming up";
                CpuStatus = "Waiting for the first CPU baseline.";
                CpuAccessibleName = "CPU utilization warming up, waiting for the first baseline";
                break;
            case CpuUtilizationAvailability.UnsupportedAggregateCoverage:
                CpuValue = "Unavailable";
                CpuStatus = "System-wide CPU coverage is unavailable.";
                CpuAccessibleName = "CPU utilization unavailable, system-wide coverage unavailable";
                break;
            case CpuUtilizationAvailability.Failed:
                CpuValue = "Unavailable";
                CpuStatus = "CPU read failed.";
                CpuAccessibleName = "CPU utilization unavailable, read failed";
                break;
            default:
                CpuValue = "Unavailable";
                CpuStatus = "CPU state is unavailable.";
                CpuAccessibleName = "CPU utilization unavailable";
                break;
        }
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
            }
        }
        else
        {
            RamValue = "Unavailable";
            RamDetail = "Physical memory";
            RamStatus = "RAM read failed.";
            RamAccessibleName = "RAM usage unavailable, read failed";
        }
    }

    private void ApplyGpu()
    {
        var reading = _gpuReading;
        if (reading is null)
        {
            return;
        }

        var utilization = DescribeUtilization(reading.Utilization);
        var dedicated = DescribeDedicated(reading.Dedicated);
        var shared = DescribeShared(reading.Shared);

        GpuLabel = FormatGpuLabel(reading);
        GpuValue = utilization.Value;
        GpuDetail = CombineDetail(dedicated.Detail, shared.Detail);
        GpuStatus = CombineStatus(utilization.Status, dedicated.Status, shared.Status);
        GpuRetained = BuildGpuRetained(reading);
        _gpuUtilizationHasCurrent = utilization.HasCurrent;
        _gpuIsStale = utilization.IsStale || dedicated.IsStale || shared.IsStale;
        GpuAccessibleName = BuildGpuAccessibleName(reading, utilization, dedicated, shared);
    }

    private GpuMetricDescription DescribeUtilization(GpuUtilizationReading reading)
    {
        if (reading.Availability == GpuMetricAvailability.Available && reading.Current is not null)
        {
            var sample = reading.Current;
            if (IsFresh(sample.ObservedAt, _gpuFreshnessExpiry))
            {
                var freshValue = FormatGpuUtilization(sample);
                var freshStatus = sample.IsSaturated
                    ? $"Utilization saturated; observed {FormatClock(sample.ObservedAt)}"
                    : $"Utilization observed {FormatClock(sample.ObservedAt)}";
                return new GpuMetricDescription(freshValue, string.Empty, freshStatus, HasCurrent: true, IsStale: false);
            }

            return new GpuMetricDescription(
                FormatStaleGpuUtilization(sample),
                string.Empty,
                $"Utilization stale; last {FormatClock(sample.ObservedAt)}",
                HasCurrent: false,
                IsStale: true);
        }

        if (reading.Availability == GpuMetricAvailability.WarmingUp)
        {
            return new GpuMetricDescription(
                "Warming up",
                string.Empty,
                "Waiting for the first GPU baseline.",
                HasCurrent: false,
                IsStale: reading.Retained is not null);
        }

        var reason = DescribeGpuReason(reading.Reason);
        var unsupported = reading.Availability == GpuMetricAvailability.Unsupported;
        var value = unsupported ? "Unsupported" : "Unavailable";
        var retained = reading.Retained is null
            ? reason
            : $"{reason} Last sample {FormatClock(reading.Retained.ObservedAt)}.";
        return new GpuMetricDescription(value, string.Empty, retained, HasCurrent: false, IsStale: reading.Retained is not null);
    }

    private GpuMetricDescription DescribeDedicated(GpuDedicatedMemoryReading reading)
    {
        if (reading.Availability == GpuMetricAvailability.Available && reading.Current is not null)
        {
            var sample = reading.Current;
            var fresh = IsFresh(sample.ObservedAt, _gpuFreshnessExpiry);
            var detail = FormatDedicated(sample) + (fresh ? string.Empty : " (stale)");
            var status = fresh
                ? $"Dedicated observed {FormatClock(sample.ObservedAt)}"
                : $"Dedicated stale; last {FormatClock(sample.ObservedAt)}";
            return new GpuMetricDescription(string.Empty, detail, status, fresh, !fresh);
        }

        return DescribeUnavailableMemory(
            "Dedicated",
            reading.Availability,
            reading.Reason,
            reading.Retained is null ? null : FormatDedicated(reading.Retained),
            reading.Retained?.ObservedAt);
    }

    private GpuMetricDescription DescribeShared(GpuSharedMemoryReading reading)
    {
        if (reading.Availability == GpuMetricAvailability.Available && reading.Current is not null)
        {
            var sample = reading.Current;
            var fresh = IsFresh(sample.ObservedAt, _gpuFreshnessExpiry);
            var detail = FormatShared(sample) + (fresh ? string.Empty : " (stale)");
            var status = fresh
                ? $"Shared observed {FormatClock(sample.ObservedAt)}"
                : $"Shared stale; last {FormatClock(sample.ObservedAt)}";
            return new GpuMetricDescription(string.Empty, detail, status, fresh, !fresh);
        }

        return DescribeUnavailableMemory(
            "Shared",
            reading.Availability,
            reading.Reason,
            reading.Retained is null ? null : FormatShared(reading.Retained),
            reading.Retained?.ObservedAt);
    }

    private static GpuMetricDescription DescribeUnavailableMemory(
        string name,
        GpuMetricAvailability availability,
        GpuUnavailableReason? reason,
        string? retainedDetail,
        DateTimeOffset? retainedAt)
    {
        var reasonText = DescribeGpuReason(reason);
        if (retainedDetail is not null && retainedAt is not null)
        {
            return new GpuMetricDescription(
                string.Empty,
                retainedDetail + " (stale)",
                $"{name} unavailable: {reasonText} Last sample {FormatClock(retainedAt.Value)}.",
                HasCurrent: false,
                IsStale: true);
        }

        var value = availability == GpuMetricAvailability.Unsupported ? "Unsupported" : "Unavailable";
        return new GpuMetricDescription(
            string.Empty,
            $"{name} {value.ToLowerInvariant()}",
            $"{name} unavailable: {reasonText}",
            HasCurrent: false,
            IsStale: false);
    }

    private bool IsFresh(DateTimeOffset observedAt, TimeSpan expiry)
    {
        var age = _timeProvider.GetUtcNow() - observedAt;
        return age < expiry;
    }

    private void UpdateTrayText()
    {
        var cpu = _cpuHasCurrent ? $"CPU {CpuValue}" : _cpuIsStale ? "CPU Stale" : "CPU n/a";
        var ram = _ramHasCurrent ? $"RAM {RamValue}" : _ramIsStale ? "RAM Stale" : "RAM n/a";
        var gpu = _gpuUtilizationHasCurrent ? $"GPU {GpuValue}" : _gpuIsStale ? "GPU Stale" : "GPU n/a";
        TrayText = string.Create(CultureInfo.CurrentCulture, $"BaboJUPulse  {cpu}  {ram}  {gpu}");
    }

    private static string FormatGpuLabel(GpuMetricsReading reading)
    {
        if (!string.IsNullOrWhiteSpace(reading.AdapterLabel))
        {
            return reading.AdapterLabel;
        }

        var reason = reading.Utilization.Reason ?? reading.Dedicated.Reason ?? reading.Shared.Reason;
        return reason switch
        {
            GpuUnavailableReason.NoHardwareAdapter => "No GPU",
            GpuUnavailableReason.MultipleHardwareAdapters => "Multiple GPUs",
            GpuUnavailableReason.SnapshotInvalidated or GpuUnavailableReason.MappingUnavailable => "GPU changed",
            GpuUnavailableReason.UnsupportedEnvironment => "GPU unsupported",
            _ => "GPU",
        };
    }

    private static string CombineDetail(string dedicated, string shared)
    {
        if (string.IsNullOrEmpty(dedicated))
        {
            return shared;
        }

        return string.IsNullOrEmpty(shared) ? dedicated : $"{dedicated}\n{shared}";
    }

    private static string CombineStatus(string utilization, string dedicated, string shared)
    {
        var parts = new List<string>(3);
        AddStatus(parts, utilization);
        AddStatus(parts, dedicated);
        AddStatus(parts, shared);
        return string.Join(" · ", parts);
    }

    private static void AddStatus(List<string> parts, string status)
    {
        if (!string.IsNullOrEmpty(status))
        {
            parts.Add(status);
        }
    }

    private static string BuildGpuRetained(GpuMetricsReading reading)
    {
        if (reading.Utilization.Current is null && reading.Utilization.Retained is { } utilization)
        {
            return $"Last utilization {FormatGpuUtilization(utilization)} at {FormatClock(utilization.ObservedAt)}";
        }

        return string.Empty;
    }

    private static string BuildGpuAccessibleName(
        GpuMetricsReading reading,
        GpuMetricDescription utilization,
        GpuMetricDescription dedicated,
        GpuMetricDescription shared)
    {
        var parts = new List<string>(5)
        {
            FormatGpuLabel(reading),
            $"GPU utilization {utilization.Value}",
        };
        AddAccessible(parts, dedicated.Detail);
        AddAccessible(parts, shared.Detail);
        AddAccessible(parts, utilization.Status);
        AddAccessible(parts, dedicated.Status);
        AddAccessible(parts, shared.Status);
        return string.Join(". ", parts).Replace('\n', ',');
    }

    private static void AddAccessible(List<string> parts, string text)
    {
        if (!string.IsNullOrEmpty(text))
        {
            parts.Add(text);
        }
    }

    private static string FormatDedicated(GpuDedicatedMemorySample sample)
    {
        var used = FormatBytes(sample.UsedBytes);
        if (sample.CapacityBytes == 0)
        {
            return $"Dedicated {used} (capacity unknown)";
        }

        var capacity = FormatBytes(sample.CapacityBytes);
        return sample.UsedPercent is double percent
            ? string.Create(CultureInfo.CurrentCulture, $"Dedicated {used} / {capacity} ({percent:0.0}%)")
            : $"Dedicated {used} / {capacity} (percentage unavailable)";
    }

    private static string FormatShared(GpuSharedMemorySample sample) =>
        string.Create(CultureInfo.CurrentCulture, $"Shared {FormatBytes(sample.UsedBytes)}");

    private static string FormatGpuUtilization(GpuUtilizationSample sample) =>
        sample.IsSaturated
            ? string.Create(CultureInfo.CurrentCulture, $"{sample.Percent:0.0}% (sat.)")
            : FormatPercent(sample.Percent);

    private static string FormatStaleGpuUtilization(GpuUtilizationSample sample) =>
        sample.IsSaturated
            ? string.Create(CultureInfo.CurrentCulture, $"{sample.Percent:0.0}% (sat., stale)")
            : string.Create(CultureInfo.CurrentCulture, $"{sample.Percent:0.0}% (stale)");

    private static string FormatBytes(ulong bytes)
    {
        if (bytes < 1024)
        {
            return string.Create(CultureInfo.CurrentCulture, $"{bytes} B");
        }

        var value = (double)bytes;
        var unitIndex = -1;
        do
        {
            value /= 1024;
            unitIndex++;
        }
        while (value >= 1024 && unitIndex < 3);

        var units = unitIndex switch
        {
            0 => "KiB",
            1 => "MiB",
            2 => "GiB",
            _ => "TiB",
        };
        return string.Create(CultureInfo.CurrentCulture, $"{value:0.0} {units}");
    }

    private static string DescribeGpuReason(GpuUnavailableReason? reason) => reason switch
    {
        GpuUnavailableReason.NoHardwareAdapter => "No hardware GPU adapter detected.",
        GpuUnavailableReason.MultipleHardwareAdapters => "Multiple hardware GPUs are not supported in this view.",
        GpuUnavailableReason.SnapshotInvalidated => "GPU adapter mapping changed; values are withheld.",
        GpuUnavailableReason.MappingUnavailable => "GPU physical node mapping is ambiguous.",
        GpuUnavailableReason.AdapterEnumerationFailed => "GPU adapter enumeration failed.",
        GpuUnavailableReason.QueryFailed => "GPU acquisition failed.",
        GpuUnavailableReason.CounterUnavailable => "GPU counter is unavailable.",
        GpuUnavailableReason.NoEngineInstances => "No GPU engine instances are available.",
        GpuUnavailableReason.NoMemoryInstance => "No GPU memory instances are available.",
        GpuUnavailableReason.MalformedInstance => "GPU counter data was malformed.",
        GpuUnavailableReason.DuplicateInstance => "GPU counter instances were ambiguous.",
        GpuUnavailableReason.UnknownAdapter => "GPU counter identity did not match the adapter.",
        GpuUnavailableReason.InvalidStatus => "GPU counter status was invalid.",
        GpuUnavailableReason.ConflictingEngineType => "GPU engine identity was inconsistent.",
        GpuUnavailableReason.InvalidValue => "GPU counter value was invalid.",
        GpuUnavailableReason.EngineOutOfRange => "GPU utilization was outside the accepted range.",
        GpuUnavailableReason.UnsupportedEnvironment => "GPU metrics are not supported on this system.",
        GpuUnavailableReason.UnexpectedFailure => "GPU sampling failed unexpectedly.",
        _ => "GPU metric is unavailable.",
    };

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

    private readonly record struct GpuMetricDescription(
        string Value,
        string Detail,
        string Status,
        bool HasCurrent,
        bool IsStale);
}
