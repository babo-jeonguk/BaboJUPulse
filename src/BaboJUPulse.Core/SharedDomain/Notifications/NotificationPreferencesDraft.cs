using System.ComponentModel;

namespace BaboJUPulse.Core.SharedDomain.Notifications;

/// <summary>
/// The uncommitted notification settings draft. It keeps raw text and last valid pairs,
/// allows temporary crossing while typing, clamps sliders at partner constraints, and
/// delegates final validation to <see cref="NotificationPreferences.TryCreate"/> even
/// when notifications are disabled.
/// </summary>
public sealed class NotificationPreferencesDraft : INotifyPropertyChanged
{
    private readonly Dictionary<NotificationThresholdKind, int> _lastValid = [];
    private NotificationPreferences _applied;
    private bool _isEnabled;
    private bool _resourceAlertsEnabled;
    private bool _quotaAlertsEnabled;
    private bool _resourcePairInvalid;
    private bool _quotaPairInvalid;

    public NotificationPreferencesDraft(
        NotificationPreferences applied,
        bool recoveryPending = false)
    {
        ArgumentNullException.ThrowIfNull(applied);

        ResourceHigh = new NotificationThresholdDraft(
            NotificationThresholdKind.ResourceHigh,
            applied.ResourceHighPercent);
        ResourceClear = new NotificationThresholdDraft(
            NotificationThresholdKind.ResourceClear,
            applied.ResourceClearPercent);
        QuotaLow = new NotificationThresholdDraft(
            NotificationThresholdKind.QuotaLow,
            NotificationThresholdDraft.InvertPercent(applied.QuotaLowRemainingPercent));
        QuotaClear = new NotificationThresholdDraft(
            NotificationThresholdKind.QuotaClear,
            NotificationThresholdDraft.InvertPercent(applied.QuotaClearRemainingPercent));
        _applied = applied;
        RecoveryPending = recoveryPending;
        ApplyValues(
            applied.IsEnabled,
            applied.ResourceAlertsEnabled,
            applied.QuotaAlertsEnabled,
            applied.ResourceHighPercent,
            applied.ResourceClearPercent,
            NotificationThresholdDraft.InvertPercent(applied.QuotaLowRemainingPercent),
            NotificationThresholdDraft.InvertPercent(applied.QuotaClearRemainingPercent));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public NotificationThresholdDraft ResourceHigh { get; }

    public NotificationThresholdDraft ResourceClear { get; }

    public NotificationThresholdDraft QuotaLow { get; }

    public NotificationThresholdDraft QuotaClear { get; }

    public bool IsEnabled => _isEnabled;

    public bool ResourceAlertsEnabled => _resourceAlertsEnabled;

    public bool QuotaAlertsEnabled => _quotaAlertsEnabled;

    public bool CategoryTogglesEnabled => _isEnabled;

    public bool ResourceThresholdsEnabled => _isEnabled && _resourceAlertsEnabled;

    public bool QuotaThresholdsEnabled => _isEnabled && _quotaAlertsEnabled;

    public bool HeadIconMuted => !_isEnabled;

    public bool ResourceBodyDimmed => _isEnabled && !_resourceAlertsEnabled;

    public bool QuotaBodyDimmed => _isEnabled && !_quotaAlertsEnabled;

    public bool ResourcePairInvalid => _resourcePairInvalid;

    public bool QuotaPairInvalid => _quotaPairInvalid;

    public bool HasInvalidThresholds => _resourcePairInvalid || _quotaPairInvalid;

    public bool IsValid => !HasInvalidThresholds;

    public bool ResetRequested { get; private set; }

    public bool RecoveryPending { get; private set; }

    public bool LastChangeRestoredInvalidThresholds { get; private set; }

    public bool IsDirty
    {
        get
        {
            if (ResetRequested || HasInvalidThresholds)
            {
                return true;
            }

            if (_isEnabled != _applied.IsEnabled ||
                _resourceAlertsEnabled != _applied.ResourceAlertsEnabled ||
                _quotaAlertsEnabled != _applied.QuotaAlertsEnabled)
            {
                return true;
            }

            return !Matches(ResourceHigh, _applied.ResourceHighPercent) ||
                !Matches(ResourceClear, _applied.ResourceClearPercent) ||
                !Matches(QuotaLow, NotificationThresholdDraft.InvertPercent(_applied.QuotaLowRemainingPercent)) ||
                !Matches(QuotaClear, NotificationThresholdDraft.InvertPercent(_applied.QuotaClearRemainingPercent));
        }
    }

    public string ApplyTooltip =>
        IsValid ? "Apply changes." : "Fix invalid thresholds to apply.";

    public NotificationThresholdDraft this[NotificationThresholdKind kind] => kind switch
    {
        NotificationThresholdKind.ResourceHigh => ResourceHigh,
        NotificationThresholdKind.ResourceClear => ResourceClear,
        NotificationThresholdKind.QuotaLow => QuotaLow,
        NotificationThresholdKind.QuotaClear => QuotaClear,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public bool SetNotificationsEnabled(bool enabled)
    {
        if (_isEnabled == enabled)
        {
            LastChangeRestoredInvalidThresholds = false;
            return false;
        }

        var restored = false;
        if (!enabled)
        {
            restored |= RestoreInvalidCategory(isResource: true);
            restored |= RestoreInvalidCategory(isResource: false);
        }

        _isEnabled = enabled;
        ResetRequested = false;
        LastChangeRestoredInvalidThresholds = restored;
        RefreshAll();
        RaiseStateProperties();
        return true;
    }

    public bool SetResourceAlertsEnabled(bool enabled)
    {
        if (!_isEnabled || _resourceAlertsEnabled == enabled)
        {
            LastChangeRestoredInvalidThresholds = false;
            return false;
        }

        var restored = !enabled && RestoreInvalidCategory(isResource: true);
        _resourceAlertsEnabled = enabled;
        ResetRequested = false;
        LastChangeRestoredInvalidThresholds = restored;
        RefreshAll();
        RaiseStateProperties();
        return true;
    }

    public bool SetQuotaAlertsEnabled(bool enabled)
    {
        if (!_isEnabled || _quotaAlertsEnabled == enabled)
        {
            LastChangeRestoredInvalidThresholds = false;
            return false;
        }

        var restored = !enabled && RestoreInvalidCategory(isResource: false);
        _quotaAlertsEnabled = enabled;
        ResetRequested = false;
        LastChangeRestoredInvalidThresholds = restored;
        RefreshAll();
        RaiseStateProperties();
        return true;
    }

    public bool SetThresholdText(NotificationThresholdKind kind, string? text)
    {
        var threshold = this[kind];
        var sanitized = NotificationThresholdDraft.SanitizeText(kind, text);
        var changed = !string.Equals(threshold.RawText, sanitized, StringComparison.Ordinal);
        if (changed)
        {
            threshold.SetRawText(sanitized, ParseOrNull(kind, sanitized));
            ResetRequested = false;
        }

        RefreshAll();
        RaiseStateProperties();
        return changed;
    }

    public bool SetThresholdFromSlider(NotificationThresholdKind kind, double value)
    {
        var threshold = this[kind];
        var clamped = double.IsFinite(value)
            ? Math.Clamp(
                Math.Round(value, MidpointRounding.AwayFromZero),
                threshold.Minimum,
                threshold.Maximum)
            : threshold.Minimum;
        var formatted = NotificationThresholdDraft.Format((int)clamped);
        var changed = !string.Equals(threshold.RawText, formatted, StringComparison.Ordinal);
        if (changed)
        {
            threshold.SetRawText(formatted, ParseOrNull(kind, formatted));
            ResetRequested = false;
        }

        RefreshAll();
        RaiseStateProperties();
        return changed;
    }

    public bool NormalizeThreshold(NotificationThresholdKind kind)
    {
        var threshold = this[kind];
        var normalized = NormalizeText(kind, threshold.RawText);
        var changed = !string.Equals(threshold.RawText, normalized, StringComparison.Ordinal);
        if (changed)
        {
            threshold.SetRawText(normalized, ParseOrNull(kind, normalized));
            ResetRequested = false;
        }

        RefreshAll();
        RaiseStateProperties();
        return changed;
    }

    public void ResetToDefaults()
    {
        _isEnabled = false;
        _resourceAlertsEnabled = false;
        _quotaAlertsEnabled = false;
        SetThresholdRaw(
            ResourceHigh,
            NotificationPreferences.DefaultResourceHighPercent);
        SetThresholdRaw(
            ResourceClear,
            NotificationPreferences.DefaultResourceClearPercent);
        SetThresholdRaw(
            QuotaLow,
            NotificationThresholdDraft.DefaultValue(NotificationThresholdKind.QuotaLow));
        SetThresholdRaw(
            QuotaClear,
            NotificationThresholdDraft.DefaultValue(NotificationThresholdKind.QuotaClear));
        SetLastValidDefaults();
        ResetRequested = true;
        RefreshAll();
        RaiseStateProperties();
        Raise(nameof(ResetRequested));
    }

    public void ResetToApplied(NotificationPreferences applied)
    {
        ArgumentNullException.ThrowIfNull(applied);

        _applied = applied;
        ApplyValues(
            applied.IsEnabled,
            applied.ResourceAlertsEnabled,
            applied.QuotaAlertsEnabled,
            applied.ResourceHighPercent,
            applied.ResourceClearPercent,
            NotificationThresholdDraft.InvertPercent(applied.QuotaLowRemainingPercent),
            NotificationThresholdDraft.InvertPercent(applied.QuotaClearRemainingPercent));
        ResetRequested = false;
        RefreshAll();
        RaiseStateProperties();
        Raise(nameof(ResetRequested));
    }

    public void AcceptApplied(NotificationPreferences applied)
    {
        ArgumentNullException.ThrowIfNull(applied);

        _applied = applied;
        RecoveryPending = false;
        ApplyValues(
            applied.IsEnabled,
            applied.ResourceAlertsEnabled,
            applied.QuotaAlertsEnabled,
            applied.ResourceHighPercent,
            applied.ResourceClearPercent,
            NotificationThresholdDraft.InvertPercent(applied.QuotaLowRemainingPercent),
            NotificationThresholdDraft.InvertPercent(applied.QuotaClearRemainingPercent));
        ResetRequested = false;
        RefreshAll();
        RaiseStateProperties();
        Raise(nameof(RecoveryPending));
    }

    public bool TryBuild(
        out NotificationPreferences? preferences,
        out string? error)
    {
        var validation = NotificationPreferences.TryCreate(
            _isEnabled,
            _resourceAlertsEnabled,
            _quotaAlertsEnabled,
            ResourceHigh.ParsedValue ?? -1,
            ResourceClear.ParsedValue ?? -1,
            QuotaLow.ParsedValue is int low ? NotificationThresholdDraft.InvertPercent(low) : -1,
            QuotaClear.ParsedValue is int clear ? NotificationThresholdDraft.InvertPercent(clear) : -1);
        if (validation.Preferences is { } built)
        {
            preferences = built;
            error = null;
            return true;
        }

        preferences = null;
        error = FirstValidationMessage() ?? validation.Error ?? "The notification thresholds are not valid.";
        return false;
    }

    private bool RestoreInvalidCategory(bool isResource)
    {
        if (isResource && !_resourcePairInvalid)
        {
            return false;
        }

        if (!isResource && !_quotaPairInvalid)
        {
            return false;
        }

        if (isResource)
        {
            SetThresholdRaw(ResourceHigh, LastValid(NotificationThresholdKind.ResourceHigh));
            SetThresholdRaw(ResourceClear, LastValid(NotificationThresholdKind.ResourceClear));
        }
        else
        {
            SetThresholdRaw(QuotaLow, LastValid(NotificationThresholdKind.QuotaLow));
            SetThresholdRaw(QuotaClear, LastValid(NotificationThresholdKind.QuotaClear));
        }

        RefreshAll();
        return true;
    }

    private void RefreshAll()
    {
        var high = ResourceHigh.ParsedValue;
        var clear = ResourceClear.ParsedValue;
        var low = QuotaLow.ParsedValue;
        var quotaClear = QuotaClear.ParsedValue;

        var resourceValid = high is int resourceHigh &&
            clear is int resourceClear &&
            resourceHigh > resourceClear;
        var quotaValid = low is int quotaLow &&
            quotaClear is int quotaClearValue &&
            quotaLow > quotaClearValue;

        if (resourceValid)
        {
            _lastValid[NotificationThresholdKind.ResourceHigh] = high.GetValueOrDefault();
            _lastValid[NotificationThresholdKind.ResourceClear] = clear.GetValueOrDefault();
        }

        if (quotaValid)
        {
            _lastValid[NotificationThresholdKind.QuotaLow] = low.GetValueOrDefault();
            _lastValid[NotificationThresholdKind.QuotaClear] = quotaClear.GetValueOrDefault();
        }

        _resourcePairInvalid = !resourceValid;
        _quotaPairInvalid = !quotaValid;
        UpdateCategoryThreshold(
            NotificationThresholdKind.ResourceHigh,
            high,
            resourceValid);
        UpdateCategoryThreshold(
            NotificationThresholdKind.ResourceClear,
            clear,
            resourceValid);
        UpdateCategoryThreshold(
            NotificationThresholdKind.QuotaLow,
            low,
            quotaValid);
        UpdateCategoryThreshold(
            NotificationThresholdKind.QuotaClear,
            quotaClear,
            quotaValid);
    }

    private void UpdateCategoryThreshold(
        NotificationThresholdKind kind,
        int? parsed,
        bool pairValid)
    {
        var threshold = this[kind];
        var partnerKind = NotificationThresholdDraft.Partner(kind);
        var partnerValue = ParseOrNull(partnerKind, this[partnerKind].RawText) ?? LastValid(partnerKind);
        var (minimum, maximum) = SliderBounds(kind, partnerValue);
        var sliderSource = parsed ?? LastValid(kind);
        var sliderValue = Math.Clamp(sliderSource, minimum, maximum);
        var validation = pairValid
            ? string.Empty
            : parsed is null
                ? NotificationThresholdDraft.BoundsMessage(kind)
                : NotificationThresholdDraft.OrderingMessage(kind);
        threshold.UpdateView(
            parsed,
            !pairValid,
            validation,
            minimum,
            maximum,
            sliderValue);
    }

    private static (double Minimum, double Maximum) SliderBounds(
        NotificationThresholdKind kind,
        int partnerValue)
    {
        return kind switch
        {
            NotificationThresholdKind.ResourceHigh => (Math.Min(100, partnerValue + 1), 100),
            NotificationThresholdKind.ResourceClear => (0, Math.Max(0, partnerValue - 1)),
            NotificationThresholdKind.QuotaLow => (Math.Min(100, partnerValue + 1), 100),
            NotificationThresholdKind.QuotaClear => (0, Math.Max(0, partnerValue - 1)),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }

    private string NormalizeText(NotificationThresholdKind kind, string rawText)
    {
        if (rawText.Length == 0)
        {
            var partnerKind = NotificationThresholdDraft.Partner(kind);
            var partnerValue = ParseOrNull(partnerKind, this[partnerKind].RawText) ?? LastValid(partnerKind);
            var filled = kind switch
            {
                NotificationThresholdKind.ResourceHigh => partnerValue + 1,
                NotificationThresholdKind.ResourceClear => partnerValue - 1,
                NotificationThresholdKind.QuotaLow => partnerValue + 1,
                NotificationThresholdKind.QuotaClear => partnerValue - 1,
                _ => NotificationThresholdDraft.DefaultValue(kind),
            };
            return NotificationThresholdDraft.Format(Math.Clamp(
                filled,
                NotificationThresholdDraft.IntrinsicMinimum(kind),
                NotificationThresholdDraft.IntrinsicMaximum(kind)));
        }

        if (int.TryParse(rawText, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var value))
        {
            value = Math.Clamp(
                value,
                NotificationThresholdDraft.IntrinsicMinimum(kind),
                NotificationThresholdDraft.IntrinsicMaximum(kind));
            return NotificationThresholdDraft.Format(value);
        }

        return NotificationThresholdDraft.Format(LastValid(kind));
    }

    private void ApplyValues(
        bool isEnabled,
        bool resourceAlertsEnabled,
        bool quotaAlertsEnabled,
        int resourceHighPercent,
        int resourceClearPercent,
        int quotaLowUsedPercent,
        int quotaClearUsedPercent)
    {
        _isEnabled = isEnabled;
        _resourceAlertsEnabled = resourceAlertsEnabled;
        _quotaAlertsEnabled = quotaAlertsEnabled;
        SetThresholdRaw(ResourceHigh, resourceHighPercent);
        SetThresholdRaw(ResourceClear, resourceClearPercent);
        SetThresholdRaw(QuotaLow, quotaLowUsedPercent);
        SetThresholdRaw(QuotaClear, quotaClearUsedPercent);
        _lastValid[NotificationThresholdKind.ResourceHigh] = resourceHighPercent;
        _lastValid[NotificationThresholdKind.ResourceClear] = resourceClearPercent;
        _lastValid[NotificationThresholdKind.QuotaLow] = quotaLowUsedPercent;
        _lastValid[NotificationThresholdKind.QuotaClear] = quotaClearUsedPercent;
        RefreshAll();
    }

    private void SetLastValidDefaults()
    {
        _lastValid[NotificationThresholdKind.ResourceHigh] =
            NotificationPreferences.DefaultResourceHighPercent;
        _lastValid[NotificationThresholdKind.ResourceClear] =
            NotificationPreferences.DefaultResourceClearPercent;
        _lastValid[NotificationThresholdKind.QuotaLow] =
            NotificationThresholdDraft.DefaultValue(NotificationThresholdKind.QuotaLow);
        _lastValid[NotificationThresholdKind.QuotaClear] =
            NotificationThresholdDraft.DefaultValue(NotificationThresholdKind.QuotaClear);
    }

    private static void SetThresholdRaw(NotificationThresholdDraft threshold, int value)
    {
        var formatted = NotificationThresholdDraft.Format(value);
        threshold.SetRawText(formatted, ParseOrNull(threshold.Kind, formatted));
    }

    private int LastValid(NotificationThresholdKind kind) =>
        _lastValid.TryGetValue(kind, out var value)
            ? value
            : NotificationThresholdDraft.DefaultValue(kind);

    private static int? ParseOrNull(NotificationThresholdKind kind, string rawText) =>
        NotificationThresholdDraft.TryParse(kind, rawText, out var value)
            ? value
            : null;

    private static bool Matches(NotificationThresholdDraft threshold, int expected) =>
        !threshold.IsInvalid &&
        threshold.ParsedValue == expected &&
        string.Equals(
            threshold.RawText,
            NotificationThresholdDraft.Format(expected),
            StringComparison.Ordinal);

    private string? FirstValidationMessage()
    {
        if (_resourcePairInvalid)
        {
            return CategoryValidationMessage(ResourceHigh, ResourceClear);
        }

        return _quotaPairInvalid
            ? CategoryValidationMessage(QuotaLow, QuotaClear)
            : null;
    }

    private static string CategoryValidationMessage(
        NotificationThresholdDraft first,
        NotificationThresholdDraft second)
    {
        if (first.ParsedValue is null && !string.IsNullOrEmpty(first.ValidationMessage))
        {
            return first.ValidationMessage;
        }

        if (second.ParsedValue is null && !string.IsNullOrEmpty(second.ValidationMessage))
        {
            return second.ValidationMessage;
        }

        return first.IsInvalid
            ? first.ValidationMessage
            : second.ValidationMessage;
    }

    private void RaiseStateProperties()
    {
        Raise(nameof(IsEnabled));
        Raise(nameof(ResourceAlertsEnabled));
        Raise(nameof(QuotaAlertsEnabled));
        Raise(nameof(CategoryTogglesEnabled));
        Raise(nameof(ResourceThresholdsEnabled));
        Raise(nameof(QuotaThresholdsEnabled));
        Raise(nameof(HeadIconMuted));
        Raise(nameof(ResourceBodyDimmed));
        Raise(nameof(QuotaBodyDimmed));
        Raise(nameof(ResourcePairInvalid));
        Raise(nameof(QuotaPairInvalid));
        Raise(nameof(HasInvalidThresholds));
        Raise(nameof(IsValid));
        Raise(nameof(ResetRequested));
        Raise(nameof(RecoveryPending));
        Raise(nameof(IsDirty));
        Raise(nameof(ApplyTooltip));
        Raise(nameof(LastChangeRestoredInvalidThresholds));
    }

    private void Raise(string propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
