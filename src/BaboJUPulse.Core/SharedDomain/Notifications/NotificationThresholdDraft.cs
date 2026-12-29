using System.ComponentModel;
using System.Globalization;

namespace BaboJUPulse.Core.SharedDomain.Notifications;

public enum NotificationThresholdKind
{
    ResourceHigh,
    ResourceClear,
    QuotaLow,
    QuotaClear,
}

/// <summary>
/// One editable notification threshold value. Text entry may temporarily be blank,
/// out of range, or cross its partner while the owner coordinates validation and slider
/// bounds. The raw text is kept invariant-culture and digits-only. Quota thresholds are
/// edited as used percentages; the saved preferences keep the remaining percentage.
/// </summary>
public sealed class NotificationThresholdDraft : INotifyPropertyChanged
{
    private string _rawText;
    private int? _parsedValue;
    private double _sliderValue;
    private double _minimum;
    private double _maximum;
    private bool _isInvalid;
    private string _validationMessage = string.Empty;

    internal NotificationThresholdDraft(NotificationThresholdKind kind, int initialValue)
    {
        Kind = kind;
        _rawText = Format(initialValue);
        _parsedValue = initialValue;
        _sliderValue = initialValue;
        _minimum = IntrinsicMinimum(kind);
        _maximum = IntrinsicMaximum(kind);
        TrackMinimum = IntrinsicMinimum(kind);
        TrackMaximum = IntrinsicMaximum(kind);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public NotificationThresholdKind Kind { get; }

    public string RawText => _rawText;

    public int? ParsedValue => _parsedValue;

    public double SliderValue => _sliderValue;

    public double Minimum => _minimum;

    public double Maximum => _maximum;

    public double TrackMinimum { get; }

    public double TrackMaximum { get; }

    public bool IsInvalid => _isInvalid;

    public string ValidationMessage => _validationMessage;

    public string TooltipText => BaseTooltip(Kind);

    public string HelpText => _isInvalid ? _validationMessage : BaseTooltip(Kind);

    public string AccessibleName => BaseAccessibleName(Kind);

    internal static int IntrinsicMinimum(NotificationThresholdKind kind) => kind switch
    {
        NotificationThresholdKind.ResourceHigh => 1,
        NotificationThresholdKind.ResourceClear => 0,
        NotificationThresholdKind.QuotaLow => 1,
        NotificationThresholdKind.QuotaClear => 0,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    internal static int IntrinsicMaximum(NotificationThresholdKind kind) => kind switch
    {
        NotificationThresholdKind.ResourceHigh => 100,
        NotificationThresholdKind.ResourceClear => 99,
        NotificationThresholdKind.QuotaLow => 100,
        NotificationThresholdKind.QuotaClear => 99,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    internal static int DefaultValue(NotificationThresholdKind kind) => kind switch
    {
        NotificationThresholdKind.ResourceHigh => NotificationPreferences.DefaultResourceHighPercent,
        NotificationThresholdKind.ResourceClear => NotificationPreferences.DefaultResourceClearPercent,
        NotificationThresholdKind.QuotaLow => InvertPercent(NotificationPreferences.DefaultQuotaLowRemainingPercent),
        NotificationThresholdKind.QuotaClear => InvertPercent(NotificationPreferences.DefaultQuotaClearRemainingPercent),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    internal static NotificationThresholdKind Partner(NotificationThresholdKind kind) => kind switch
    {
        NotificationThresholdKind.ResourceHigh => NotificationThresholdKind.ResourceClear,
        NotificationThresholdKind.ResourceClear => NotificationThresholdKind.ResourceHigh,
        NotificationThresholdKind.QuotaLow => NotificationThresholdKind.QuotaClear,
        NotificationThresholdKind.QuotaClear => NotificationThresholdKind.QuotaLow,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    internal static bool IsResource(NotificationThresholdKind kind) =>
        kind is NotificationThresholdKind.ResourceHigh or NotificationThresholdKind.ResourceClear;

    internal static bool IsAlert(NotificationThresholdKind kind) =>
        kind is NotificationThresholdKind.ResourceHigh or NotificationThresholdKind.QuotaLow;

    /// <summary>Converts a used percentage to a remaining percentage, or back.</summary>
    internal static int InvertPercent(int percent) => 100 - percent;

    internal static string Format(int value) => value.ToString(CultureInfo.InvariantCulture);

    internal static string SanitizeText(NotificationThresholdKind kind, string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var digits = new string(text.Where(character => character is >= '0' and <= '9').ToArray());
        if (digits.Length == 0)
        {
            return string.Empty;
        }

        digits = digits.TrimStart('0');
        if (digits.Length == 0)
        {
            return "0";
        }

        var maximum = IntrinsicMaximum(kind);
        if (digits.Length > 3)
        {
            return Format(maximum);
        }

        var value = int.Parse(digits, CultureInfo.InvariantCulture);
        return Format(Math.Min(value, maximum));
    }

    internal static bool TryParse(
        NotificationThresholdKind kind,
        string rawText,
        out int value)
    {
        value = 0;
        if (string.IsNullOrEmpty(rawText) ||
            !int.TryParse(rawText, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
        {
            return false;
        }

        if (parsed < IntrinsicMinimum(kind) || parsed > IntrinsicMaximum(kind))
        {
            return false;
        }

        value = parsed;
        return true;
    }

    internal static string BoundsMessage(NotificationThresholdKind kind) => kind switch
    {
        NotificationThresholdKind.ResourceHigh =>
            "Resource alert threshold must be a whole number from 1 to 100.",
        NotificationThresholdKind.ResourceClear =>
            "Resource clear threshold must be a whole number from 0 to 99.",
        NotificationThresholdKind.QuotaLow =>
            "Quota alert threshold must be a whole number from 1 to 100 percent used.",
        NotificationThresholdKind.QuotaClear =>
            "Quota clear threshold must be a whole number from 0 to 99 percent used.",
        _ => "The notification threshold is not valid.",
    };

    internal static string OrderingMessage(NotificationThresholdKind kind) => kind switch
    {
        NotificationThresholdKind.ResourceHigh =>
            "Resource alert threshold must be above the clear threshold.",
        NotificationThresholdKind.ResourceClear =>
            "Resource clear threshold must be below the alert threshold.",
        NotificationThresholdKind.QuotaLow =>
            "Quota alert threshold must be above the clear threshold.",
        NotificationThresholdKind.QuotaClear =>
            "Quota clear threshold must be below the alert threshold.",
        _ => "The notification threshold is not valid.",
    };

    internal void SetRawText(string rawText, int? parsedValue)
    {
        if (string.Equals(_rawText, rawText, StringComparison.Ordinal))
        {
            return;
        }

        _rawText = rawText;
        _parsedValue = parsedValue;
        Raise(nameof(RawText));
        Raise(nameof(ParsedValue));
    }

    internal void UpdateView(
        int? parsedValue,
        bool isInvalid,
        string validationMessage,
        double minimum,
        double maximum,
        double sliderValue)
    {
        if (_parsedValue != parsedValue)
        {
            _parsedValue = parsedValue;
            Raise(nameof(ParsedValue));
        }

        if (_isInvalid != isInvalid)
        {
            _isInvalid = isInvalid;
            Raise(nameof(IsInvalid));
            Raise(nameof(HelpText));
        }

        if (!string.Equals(_validationMessage, validationMessage, StringComparison.Ordinal))
        {
            _validationMessage = validationMessage;
            Raise(nameof(ValidationMessage));
            Raise(nameof(HelpText));
        }

        if (Math.Abs(_minimum - minimum) > double.Epsilon)
        {
            _minimum = minimum;
            Raise(nameof(Minimum));
        }

        if (Math.Abs(_maximum - maximum) > double.Epsilon)
        {
            _maximum = maximum;
            Raise(nameof(Maximum));
        }

        if (Math.Abs(_sliderValue - sliderValue) > double.Epsilon)
        {
            _sliderValue = sliderValue;
            Raise(nameof(SliderValue));
        }
    }

    private static string BaseTooltip(NotificationThresholdKind kind) => kind switch
    {
        NotificationThresholdKind.ResourceHigh =>
            "Resource alert threshold, 1 to 100 percent. Must be above the clear threshold. Sustained ~30 seconds at or above alerts; re-arms only after a clear reading.",
        NotificationThresholdKind.ResourceClear =>
            "Resource clear threshold, 0 to 99 percent. Must be below the alert threshold. A reading at or below re-arms the resource alert.",
        NotificationThresholdKind.QuotaLow =>
            "Quota alert threshold, 1 to 100 percent used. Must be above the clear threshold. Alerts once per window at or above.",
        NotificationThresholdKind.QuotaClear =>
            "Quota clear threshold, 0 to 99 percent used. Must be below the alert threshold. A fresh reading at or below reports observed recovery, not a guaranteed reset.",
        _ => "Notification threshold.",
    };

    private static string BaseAccessibleName(NotificationThresholdKind kind) => kind switch
    {
        NotificationThresholdKind.ResourceHigh => "Resource alert at or above, percent",
        NotificationThresholdKind.ResourceClear => "Resource clear at or below, percent",
        NotificationThresholdKind.QuotaLow => "Quota alert at or above, percent used",
        NotificationThresholdKind.QuotaClear => "Quota clear at or below, percent used",
        _ => "Notification threshold",
    };

    private void Raise(string propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
