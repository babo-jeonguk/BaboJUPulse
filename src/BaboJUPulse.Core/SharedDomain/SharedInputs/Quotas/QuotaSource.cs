namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// A passive source updates only while another program is active, so its time can be older than the
/// receipt. It must not be presented as a fresh backend read.
/// </summary>
public enum QuotaDeliveryMode
{
    OnDemand,
    Passive,
}

public sealed record QuotaSource
{
    public const int MaximumInterfaceNameLength = 96;
    public const int MaximumVersionLength = 128;

    public QuotaSource(string interfaceName, string? interfaceVersion, QuotaDeliveryMode deliveryMode)
    {
        if (string.IsNullOrWhiteSpace(interfaceName))
        {
            throw new ArgumentException("A source interface name is required.", nameof(interfaceName));
        }

        var trimmedName = interfaceName.Trim();
        if (trimmedName.Length > MaximumInterfaceNameLength)
        {
            throw new ArgumentException("The source interface name is too long.", nameof(interfaceName));
        }

        var trimmedVersion = string.IsNullOrWhiteSpace(interfaceVersion) ? null : interfaceVersion.Trim();
        if (trimmedVersion is { Length: > MaximumVersionLength })
        {
            throw new ArgumentException("The source interface version is too long.", nameof(interfaceVersion));
        }

        InterfaceName = trimmedName;
        InterfaceVersion = trimmedVersion;
        DeliveryMode = deliveryMode;
    }

    public string InterfaceName { get; }

    public string? InterfaceVersion { get; }

    public QuotaDeliveryMode DeliveryMode { get; }
}
