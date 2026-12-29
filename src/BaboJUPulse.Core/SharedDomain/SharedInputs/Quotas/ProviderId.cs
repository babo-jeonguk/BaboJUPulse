namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// Names a provider implementation, not an account, workspace, or subscription. It is not secret, and
/// it must stay the same across versions.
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
