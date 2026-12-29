using System.ComponentModel;
using System.Globalization;
using BaboJUPulse.Core.Presentation.SharedUi.SharedVisuals;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

namespace BaboJUPulse.Core.Presentation.Popup.Metrics;

/// <summary>
/// One of the four fixed metric rows in the **Tray Popup**. The owner updates it when a
/// reading arrives and again on every freshness tick.
/// </summary>
public sealed class MetricRowViewModel : INotifyPropertyChanged
{
    private string _label;
    private string _value = "Starting";
    private string _detail = string.Empty;
    private string _status = string.Empty;
    private string _retained = string.Empty;
    private string _accessibleName = string.Empty;
    private bool _showTopSeparator;
    private double? _meterPercent;
    private MetricVisualState _visualState = MetricVisualState.Starting;
    private DateTimeOffset? _observedAt;
    private bool _isRetained;

    public MetricRowViewModel(DisplayMetricId id)
    {
        Id = id;
        _label = DisplayMetricIds.FormatLabel(id);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public DisplayMetricId Id { get; }

    public string Label
    {
        get => _label;
        private set
        {
            if (SetField(ref _label, value))
            {
                RaisePropertyChanged(nameof(TooltipText));
            }
        }
    }

    public string ShortLabel => Id switch
    {
        DisplayMetricId.CpuUtilization => "CPU",
        DisplayMetricId.RamUsage => "RAM",
        DisplayMetricId.GpuUtilization => "GPU",
        DisplayMetricId.GpuDedicatedMemory => "VRAM",
        _ => Label,
    };

    public string Value
    {
        get => _value;
        private set
        {
            if (SetField(ref _value, value))
            {
                RaisePropertyChanged(nameof(CompactValue));
                RaisePropertyChanged(nameof(TooltipText));
            }
        }
    }

    public string Detail
    {
        get => _detail;
        private set
        {
            if (SetField(ref _detail, value))
            {
                RaisePropertyChanged(nameof(HasDetail));
                RaisePropertyChanged(nameof(TooltipText));
            }
        }
    }

    public string Status
    {
        get => _status;
        private set
        {
            if (SetField(ref _status, value))
            {
                RaisePropertyChanged(nameof(HasStatus));
                RaisePropertyChanged(nameof(ShowInlineStatus));
                RaisePropertyChanged(nameof(TooltipText));
            }
        }
    }

    public string Retained
    {
        get => _retained;
        private set
        {
            if (SetField(ref _retained, value))
            {
                RaisePropertyChanged(nameof(HasRetained));
                RaisePropertyChanged(nameof(TooltipText));
            }
        }
    }

    public string AccessibleName
    {
        get => _accessibleName;
        private set => SetField(ref _accessibleName, value);
    }

    public bool HasDetail => !string.IsNullOrEmpty(Detail);

    public bool HasStatus => !string.IsNullOrEmpty(Status);

    public bool HasRetained => !string.IsNullOrEmpty(Retained);

    public bool ShowTopSeparator
    {
        get => _showTopSeparator;
        private set => SetField(ref _showTopSeparator, value);
    }

    public double? MeterPercent
    {
        get => _meterPercent;
        private set
        {
            if (SetField(ref _meterPercent, value))
            {
                RaisePropertyChanged(nameof(HasMeter));
                RaisePropertyChanged(nameof(CompactValue));
                RaisePropertyChanged(nameof(Tone));
                RaisePropertyChanged(nameof(TooltipText));
            }
        }
    }

    public bool HasMeter => MeterPercent.HasValue;

    public MetricVisualState VisualState
    {
        get => _visualState;
        private set
        {
            if (SetField(ref _visualState, value))
            {
                RaisePropertyChanged(nameof(Tone));
                RaisePropertyChanged(nameof(ShowInlineStatus));
                RaisePropertyChanged(nameof(CompactValue));
                RaisePropertyChanged(nameof(TooltipText));
            }
        }
    }

    public DateTimeOffset? ObservedAt
    {
        get => _observedAt;
        private set => SetField(ref _observedAt, value);
    }

    public bool IsRetained
    {
        get => _isRetained;
        private set => SetField(ref _isRetained, value);
    }

    public PresentationTone Tone => VisualState switch
    {
        MetricVisualState.Current when MeterPercent is double percent => UsageColorScale.GetTone(percent),
        MetricVisualState.Saturated => PresentationTone.Critical,
        MetricVisualState.Stale => PresentationTone.Stale,
        MetricVisualState.Unsupported or MetricVisualState.Unavailable => PresentationTone.Caution,
        _ => PresentationTone.Normal,
    };

    public string CompactValue => VisualState switch
    {
        MetricVisualState.Current when MeterPercent is double percent =>
            string.Create(CultureInfo.CurrentCulture, $"{Math.Round(percent):0}%"),
        MetricVisualState.Saturated => "100%",
        MetricVisualState.Stale => "Stale",
        MetricVisualState.WarmingUp or MetricVisualState.Starting => "Warming",
        MetricVisualState.Unsupported or MetricVisualState.Unavailable => "N/A",
        _ => Value,
    };

    public string TooltipText
    {
        get
        {
            var lines = new List<string>(5)
            {
                $"{Label}: {Value}",
            };
            if (HasDetail)
            {
                lines.Add(Detail);
            }

            if (HasStatus)
            {
                lines.Add(Status);
            }

            if (HasRetained)
            {
                lines.Add(Retained);
            }

            return string.Join("\n", lines);
        }
    }

    public bool ShowInlineStatus => HasStatus && VisualState != MetricVisualState.Current;

    public void Update(MetricRowState state)
    {
        Label = state.Label;
        Value = state.Value;
        Detail = state.Detail;
        Status = state.Status;
        Retained = state.Retained;
        AccessibleName = state.AccessibleName;
        MeterPercent = MetricPercentage.Normalize(state.MeterPercent);
        VisualState = state.VisualState;
        ObservedAt = state.ObservedAt;
        IsRetained = state.IsRetained;
    }

    public void SetShowTopSeparator(bool show) => ShowTopSeparator = show;

    private bool SetField(ref string field, string value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (string.Equals(field, value, StringComparison.Ordinal))
        {
            return false;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }

    private bool SetField(ref bool field, bool value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (field == value)
        {
            return false;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }

    private bool SetField(ref double? field, double? value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (field == value)
        {
            return false;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }

    private bool SetField(ref MetricVisualState field, MetricVisualState value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (field == value)
        {
            return false;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }

    private void RaisePropertyChanged(string propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private bool SetField(ref DateTimeOffset? field, DateTimeOffset? value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (field == value)
        {
            return false;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }
}
