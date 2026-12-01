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

    public DateTimeOffset? LastSuccessfulSyncAt => Observation?.AcquiredAt;
}
