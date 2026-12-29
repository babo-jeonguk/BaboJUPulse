namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// Stable, non-secret identifier for a <see cref="Provider"/> implementation. It is
/// not a provider account, workspace, or subscription identifier.
/// </summary>
public readonly record struct ProviderId
{
    public const int MaximumLength = 64;

    public ProviderId(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("A provider identifier is required.", nameof(value));
        }

        var trimmed = value.Trim();
        if (trimmed.Length > MaximumLength)
        {
            throw new ArgumentException("The provider identifier is too long.", nameof(value));
        }

        Value = trimmed;
    }

    public string Value { get; }

    public override string ToString() => Value;
}
