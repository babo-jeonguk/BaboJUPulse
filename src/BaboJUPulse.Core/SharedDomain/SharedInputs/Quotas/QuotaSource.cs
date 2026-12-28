namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// How the provider's quota state reaches BaboJUPulse. A passive source may only
/// update while another program is active, so the source time can be older than the
/// receipt time and must not be presented as a fresh backend read.
/// </summary>
public enum QuotaDeliveryMode
{
    OnDemand,
    Passive,
}

/// <summary>
/// The provider interface that produced a quota observation. It is descriptive
/// provenance, not a provider request or response.
/// </summary>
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
