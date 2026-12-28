namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// The refresh reason. Manual and popup-open requests share the same minimum age and
/// cannot bypass a suspended or backoff state.
/// </summary>
public enum QuotaRefreshTrigger
{
    Startup,
    Scheduled,
    Manual,
    PopupOpen,
}

/// <summary>
/// The provider-independent refresh state rendered by the shared presentation layer.
/// A retained observation keeps its original observation and acquisition times.
/// </summary>
public enum QuotaRefreshStatus
{
    Waiting,
    NotChecked,
    WaitingForData,
    Refreshing,
    Ready,
    Stale,
    Conflict,
    AuthRequired,
    PermissionDenied,
    Unsupported,
    TransientFailure,
    Malformed,
    AccountMismatch,
    BindingUnavailable,
    ActivationDeferred,
    Deferred,
    IdentityUnavailable,
    ContextUnavailable,
    NoSubscriptionQuota,
    ProviderError,
}
