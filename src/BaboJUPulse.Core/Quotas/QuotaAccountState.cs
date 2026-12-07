namespace BaboJUPulse.Core.Quotas;

/// <summary>
/// One account's current quota refresh state. It carries either the retained
/// observation or the latest explicit failure, plus independent freshness and
/// suspension state.
/// </summary>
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
    /// An opaque object identity for the account runtime generation that produced this
    /// state. It is session-local and not persisted. A consumer that keeps per-account
    /// condition state, such as notification policy, uses reference identity to discard
    /// state when a rebind or replacement starts a different runtime.
    /// </summary>
    public object? RuntimeIdentity { get; init; }

    public DateTimeOffset? LastSuccessfulSyncAt => Observation?.AcquiredAt;
}
