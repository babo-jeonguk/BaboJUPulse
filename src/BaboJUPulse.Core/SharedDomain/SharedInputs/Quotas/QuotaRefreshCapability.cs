namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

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
