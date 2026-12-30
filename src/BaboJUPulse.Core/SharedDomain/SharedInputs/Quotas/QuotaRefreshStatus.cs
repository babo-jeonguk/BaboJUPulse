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
    Refreshing,
    Ready,
    Stale,
    AuthRequired,
    PermissionDenied,
    Unsupported,
    TransientFailure,
    Malformed,
    AccountMismatch,
    BindingUnavailable,
    ActivationDeferred,
    Deferred,
    ContextUnavailable,
    NoSubscriptionQuota,
    ProviderError,
}
