namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

public enum QuotaRefreshTrigger
{
    Startup,
    Scheduled,
    Manual,
    PopupOpen,
}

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
