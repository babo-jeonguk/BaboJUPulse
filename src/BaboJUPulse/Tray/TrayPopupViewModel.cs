using System.ComponentModel;
using System.Globalization;
using BaboJUPulse.Core.Metrics;

namespace BaboJUPulse.Tray;

internal sealed class TrayPopupViewModel : INotifyPropertyChanged
{
    private const double Gibibyte = 1024.0 * 1024 * 1024;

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
    private bool _cpuHasCurrent;
    private bool _ramHasCurrent;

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

        _cpuHasCurrent = reading.Availability == CpuUtilizationAvailability.Available && reading.Current is not null;
        CpuRetained = FormatRetainedCpu(reading.Retained);
        switch (reading.Availability)
        {
            case CpuUtilizationAvailability.Available when reading.Current is not null:
                CpuValue = FormatPercent(reading.Current.Percent);
                CpuStatus = FormatObserved(reading.Current.ObservedAt);
                CpuAccessibleName = string.Create(
                    CultureInfo.CurrentCulture,
                    $"CPU utilization {reading.Current.Percent:0.0} percent, observed {reading.Current.ObservedAt.ToLocalTime():HH:mm:ss}");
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

        UpdateTrayText();
    }

    public void UpdateRam(RamUsageReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        _ramHasCurrent = reading.Availability == RamUsageAvailability.Available && reading.Current is not null;
        RamRetained = FormatRetainedRam(reading.Retained);
        if (reading.Availability == RamUsageAvailability.Available && reading.Current is not null)
        {
            RamValue = FormatPercent(reading.Current.UsedPercent);
            RamDetail = string.Create(
                CultureInfo.CurrentCulture,
                $"{reading.Current.UsedBytes / Gibibyte:0.0} / {reading.Current.TotalBytes / Gibibyte:0.0} GiB used");
            RamStatus = FormatObserved(reading.Current.ObservedAt);
            RamAccessibleName = string.Create(
                CultureInfo.CurrentCulture,
                $"RAM usage {reading.Current.UsedPercent:0.0} percent, {reading.Current.UsedBytes / Gibibyte:0.0} of {reading.Current.TotalBytes / Gibibyte:0.0} GiB used, observed {reading.Current.ObservedAt.ToLocalTime():HH:mm:ss}");
        }
        else
        {
            RamValue = "Unavailable";
            RamDetail = "Physical memory";
            RamStatus = "RAM read failed.";
            RamAccessibleName = "RAM usage unavailable, read failed";
        }

        UpdateTrayText();
    }

    private void UpdateTrayText()
    {
        var cpu = _cpuHasCurrent ? $"CPU {CpuValue}" : "CPU n/a";
        var ram = _ramHasCurrent ? $"RAM {RamValue}" : "RAM n/a";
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
