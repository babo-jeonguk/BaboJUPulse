namespace BaboJUPulse.Core.Quotas;

/// <summary>
/// One coherent read of an Account runtime's current state and enablement. The state and
/// enablement are captured together so a freshness read cannot pair one moment's state
/// with another moment's lifecycle flag while a provider publication is running. This is
/// a point-in-time observation, not a lock held across provider or UI work.
/// </summary>
public sealed record QuotaAccountLifecycleSnapshot(
    QuotaAccountState? State,
    bool IsEnabled);
