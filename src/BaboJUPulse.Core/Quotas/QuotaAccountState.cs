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
    /// Whether this source may participate in quota and recovery notifications. A source
    /// whose account identity is unverified stays display-only even when its values are
    /// current. The default preserves existing provider behavior.
    /// </summary>
    public bool IsNotificationEligible { get; init; } = true;

    /// <summary>
    /// Whether every read requires a fresh user confirmation of the current unverified
    /// CLI sign-in and the sessions-closed prerequisite. This is provider capability
    /// state, not evidence that a confirmation was granted.
    /// </summary>
    public bool RequiresManualRefreshConfirmation { get; init; }

    /// <summary>
    /// The enablement captured with this immutable state. It lets a freshness read publish
    /// one coherent state/enablement pair rather than combining two separate reads.
    /// </summary>
    public bool IsEnabled { get; init; }

    /// <summary>
    /// The account runtime generation that produced this state. It is session-local and not
    /// persisted. A consumer that keeps per-account condition state, such as notification
    /// policy, uses it to discard state when a rebind or replacement starts a different
    /// runtime.
    /// </summary>
    public long? RuntimeGeneration { get; init; }

    /// <summary>
    /// A session-local lifecycle version assigned when one runtime captures a coherent
    /// state/enablement snapshot. It increases within that runtime instance, is not
    /// persisted, and does not replace <see cref="RuntimeGeneration"/>; a consumer orders it
    /// only within the same generation so an in-flight read cannot predate a later local
    /// invalidation. A replacement runtime starts a new baseline. Zero means the publication
    /// is not versioned.
    /// </summary>
    public long LifecycleVersion { get; init; }

    public DateTimeOffset? LastSuccessfulSyncAt => Observation?.AcquiredAt;
}
