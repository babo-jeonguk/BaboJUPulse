namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// The provider-independent refresh policy for one Account. Automatic providers keep
/// their existing startup, scheduled, and popup-open behavior. An explicit manual source
/// admits only a direct manual request and never becomes eligible for a quota or
/// recovery alert while its identity is unverified.
/// </summary>
public sealed record QuotaRefreshCapability
{
    public static QuotaRefreshCapability Automatic { get; } = new(
        allowsAutomaticRefresh: true,
        isExplicitManual: false,
        allowsNotifications: true);

    public static QuotaRefreshCapability ExplicitManual { get; } = new(
        allowsAutomaticRefresh: false,
        isExplicitManual: true,
        allowsNotifications: false);

    public QuotaRefreshCapability(
        bool allowsAutomaticRefresh,
        bool isExplicitManual,
        bool allowsNotifications)
    {
        AllowsAutomaticRefresh = allowsAutomaticRefresh;
        IsExplicitManual = isExplicitManual;
        AllowsNotifications = allowsNotifications;
    }

    public bool AllowsAutomaticRefresh { get; }

    public bool IsExplicitManual { get; }

    public bool AllowsNotifications { get; }
}
