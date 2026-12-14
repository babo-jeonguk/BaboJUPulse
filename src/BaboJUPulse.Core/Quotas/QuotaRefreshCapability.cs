namespace BaboJUPulse.Core.Quotas;

/// <summary>
/// The provider-independent refresh policy for one Account. Automatic providers keep
/// their existing startup, scheduled, and popup-open behavior. An explicit manual source
/// admits only a confirmed manual acquisition and never becomes eligible for a quota or
/// recovery alert while its identity is unverified.
/// </summary>
public sealed record QuotaRefreshCapability
{
    public static QuotaRefreshCapability Automatic { get; } = new(
        allowsAutomaticRefresh: true,
        requiresPerAcquisitionConfirmation: false,
        allowsNotifications: true);

    public static QuotaRefreshCapability ExplicitManual { get; } = new(
        allowsAutomaticRefresh: false,
        requiresPerAcquisitionConfirmation: true,
        allowsNotifications: false);

    public QuotaRefreshCapability(
        bool allowsAutomaticRefresh,
        bool requiresPerAcquisitionConfirmation,
        bool allowsNotifications)
    {
        AllowsAutomaticRefresh = allowsAutomaticRefresh;
        RequiresPerAcquisitionConfirmation = requiresPerAcquisitionConfirmation;
        AllowsNotifications = allowsNotifications;
    }

    public bool AllowsAutomaticRefresh { get; }

    public bool RequiresPerAcquisitionConfirmation { get; }

    public bool AllowsNotifications { get; }
}
