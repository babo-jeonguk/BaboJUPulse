using System.ComponentModel;
using System.Globalization;
using BaboJUPulse.Core.Metrics;

namespace BaboJUPulse.Core.Presentation;

public sealed class TrayPopupViewModel : INotifyPropertyChanged
{
    private const double Gibibyte = 1024.0 * 1024 * 1024;

    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _freshnessExpiry;
    private string _cpuValue = "Warming up";
    private string _cpuStatus = "Waiting for the first CPU baseline.";
    private string _cpuRetained = string.Empty;
    private string _cpuAccessibleName = "CPU utilization warming up";
    private string _ramValue = "Starting";
    private string _ramDetail = "Reading physical memory.";
    private string _ramStatus = string.Empty;
    private string _ramRetained = string.Empty;
    private string _ramAccessibleName = "RAM usage not yet available";
    private string _trayText = "BaboJUPulse";
    private CpuUtilizationReading? _cpuReading;
    private RamUsageReading? _ramReading;
    private bool _cpuHasCurrent;
    private bool _ramHasCurrent;
    private bool _cpuIsStale;
    private bool _ramIsStale;

    public TrayPopupViewModel(TimeProvider timeProvider, TimeSpan freshnessExpiry)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        if (freshnessExpiry <= TimeSpan.Zero)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(freshnessExpiry, TimeSpan.Zero);
        }

        _timeProvider = timeProvider;
        _freshnessExpiry = freshnessExpiry;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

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

    public void RefreshFreshness()
    {
        ApplyCpu();
        ApplyRam();
        UpdateTrayText();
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
                if (IsFresh(current.ObservedAt))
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
            if (IsFresh(current.ObservedAt))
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

    private bool IsFresh(DateTimeOffset observedAt)
    {
        var age = _timeProvider.GetUtcNow() - observedAt;
        return age < _freshnessExpiry;
    }

    private void UpdateTrayText()
    {
        var cpu = _cpuHasCurrent ? $"CPU {CpuValue}" : _cpuIsStale ? "CPU Stale" : "CPU n/a";
        var ram = _ramHasCurrent ? $"RAM {RamValue}" : _ramIsStale ? "RAM Stale" : "RAM n/a";
        TrayText = string.Create(CultureInfo.CurrentCulture, $"BaboJUPulse  {cpu}  {ram}");
    }

    private static string FormatPercent(double percent) =>
        string.Create(CultureInfo.CurrentCulture, $"{percent:0.0}%");

    private static string FormatObserved(DateTimeOffset observedAt)
    {
        var localTime = observedAt.ToLocalTime().ToString("HH:mm:ss", CultureInfo.CurrentCulture);
        return string.Create(CultureInfo.CurrentCulture, $"Observed {localTime}");
    }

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
}
