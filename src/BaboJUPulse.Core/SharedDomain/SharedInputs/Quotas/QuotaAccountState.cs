namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

public sealed record QuotaAccountState
{
    public required QuotaAccount Account { get; init; }

    public QuotaObservation? Observation { get; init; }

    public QuotaReadFailure? Failure { get; init; }

    public QuotaRefreshStatus Status { get; init; }

    public DateTimeOffset? LastAttemptAt { get; init; }

    public DateTimeOffset? NextRefreshAt { get; init; }

    public bool IsSuspended { get; init; }

    public bool IsStale { get; init; }

    public bool CanRequestManualRefresh { get; init; }

    /// <summary>
    /// A source with an unverified identity is display-only, even when its values are current.
    /// </summary>
    public bool IsNotificationEligible { get; init; } = true;

    /// <summary>A capability of the provider, not a sign that a manual request was admitted.</summary>
    public bool IsExplicitManual { get; init; }

    /// <summary>Captured together with this state.</summary>
    public bool IsEnabled { get; init; }

    /// <summary>
    /// Not persisted. A new value tells a consumer to discard what it kept for the old runtime.
    /// </summary>
    public long? RuntimeGeneration { get; init; }

    /// <summary>
    /// Not persisted. Increases within one <see cref="RuntimeGeneration"/>; versions of different
    /// generations are not comparable. Zero means that the state is not versioned.
    /// </summary>
    public long LifecycleVersion { get; init; }

    public DateTimeOffset? LastSuccessfulSyncAt => Observation?.AcquiredAt;
}
