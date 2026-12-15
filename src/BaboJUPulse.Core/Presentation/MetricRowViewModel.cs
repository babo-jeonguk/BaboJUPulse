using System.ComponentModel;
using BaboJUPulse.Core.Preferences;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// One ordered metric row in the **Tray Popup**. Visibility is presentation-only; the
/// owner updates a hidden row exactly like a visible one so its freshness keeps ageing.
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
        private set => SetField(ref _label, value);
    }

    public string Value
    {
        get => _value;
        private set => SetField(ref _value, value);
    }

    public string Detail
    {
        get => _detail;
        private set
        {
            if (SetField(ref _detail, value))
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasDetail)));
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
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasStatus)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowInlineStatus)));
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
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasRetained)));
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
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasMeter)));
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
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Tone)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowInlineStatus)));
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
        MetricVisualState.Saturated or MetricVisualState.Unsupported or MetricVisualState.Unavailable => PresentationTone.Caution,
        MetricVisualState.Stale => PresentationTone.Stale,
        _ => PresentationTone.Normal,
    };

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
