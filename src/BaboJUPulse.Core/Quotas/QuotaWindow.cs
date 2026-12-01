namespace BaboJUPulse.Core.Quotas;

/// <summary>
/// Whether a quota value is consumed capacity or remaining capacity. The direction is
/// provider data and is never inferred from the window name.
/// </summary>
public enum QuotaWindowDirection
{
    Consumed,
    Remaining,
}

/// <summary>
/// The unit of a <see cref="QuotaWindow"/> value. A percentage and an amount are not
/// interchangeable.
/// </summary>
public enum QuotaWindowValueKind
{
    Percent,
    Amount,
}

/// <summary>
/// One provider-defined quota window. The key is opaque and provider-scoped. Primary
/// and secondary windows are distinct keys; no universal window schedule is assumed.
/// </summary>
public sealed record QuotaWindow
{
    public const int MaximumKeyLength = 128;
    public const int MaximumLabelLength = 120;
    public const int MaximumUnitLength = 48;
    public const decimal MaximumPercent = 100m;
    public static readonly TimeSpan MaximumDuration = TimeSpan.FromDays(366);

    public QuotaWindow(
        string key,
        string? label,
        QuotaWindowDirection direction,
        QuotaWindowValueKind valueKind,
        decimal value,
        string? unit,
        DateTimeOffset? resetsAt,
        TimeSpan? duration)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException("A quota window key is required.", nameof(key));
        }

        var trimmedKey = key.Trim();
        if (trimmedKey.Length > MaximumKeyLength)
        {
            throw new ArgumentException("The quota window key is too long.", nameof(key));
        }

        var trimmedLabel = string.IsNullOrWhiteSpace(label) ? null : label.Trim();
        if (trimmedLabel is { Length: > MaximumLabelLength })
        {
            throw new ArgumentException("The quota window label is too long.", nameof(label));
        }

        if (valueKind == QuotaWindowValueKind.Percent)
        {
            if (value < 0m || value > MaximumPercent)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "A percentage must be between zero and 100.");
            }

            if (!string.IsNullOrWhiteSpace(unit))
            {
                throw new ArgumentException("A percentage window does not carry a unit.", nameof(unit));
            }
        }
        else
        {
            if (value < 0m)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "An amount cannot be negative.");
            }

            if (string.IsNullOrWhiteSpace(unit))
            {
                throw new ArgumentException("An amount window requires a unit.", nameof(unit));
            }
        }

        var trimmedUnit = string.IsNullOrWhiteSpace(unit) ? null : unit.Trim();
        if (trimmedUnit is { Length: > MaximumUnitLength })
        {
            throw new ArgumentException("The quota window unit is too long.", nameof(unit));
        }

        if (duration is { } windowDuration && (windowDuration <= TimeSpan.Zero || windowDuration > MaximumDuration))
        {
            throw new ArgumentOutOfRangeException(nameof(duration), "A window duration must be positive and bounded.");
        }

        Key = trimmedKey;
        Label = trimmedLabel;
        Direction = direction;
        ValueKind = valueKind;
        Value = value;
        Unit = trimmedUnit;
        ResetsAt = resetsAt?.ToUniversalTime();
        Duration = duration;
    }

    public string Key { get; }

    public string? Label { get; }

    public QuotaWindowDirection Direction { get; }

    public QuotaWindowValueKind ValueKind { get; }

    public decimal Value { get; }

    public string? Unit { get; }

    public DateTimeOffset? ResetsAt { get; }

    public TimeSpan? Duration { get; }

    /// <summary>
    /// Returns a remaining percentage only when this is a percentage window whose
    /// direction is consumed. The complement is a display derivation, not a provider
    /// reading, and is never produced for an amount window.
    /// </summary>
    public bool TryGetDerivedRemainingPercent(out decimal remainingPercent)
    {
        if (ValueKind == QuotaWindowValueKind.Percent && Direction == QuotaWindowDirection.Consumed)
        {
            remainingPercent = MaximumPercent - Value;
            return true;
        }

        remainingPercent = 0m;
        return false;
    }
}
