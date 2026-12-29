namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

public enum QuotaFailureKind
{
    AuthRequired,
    PermissionDenied,
    Unsupported,
    Transient,
    Malformed,
    AccountMismatch,
    BindingUnavailable,
    Deferred,
    NotAvailable,
    IdentityUnavailable,
    Conflict,
    DuplicateContext,
    ContextRequired,
    ContextUnavailable,
    EnrollmentLimitReached,
    NoSubscriptionQuota,
    ProviderError,
    ExecutableRejected,
}

/// <summary>Contains no raw provider response, token, account identifier, or process detail.</summary>
public sealed record QuotaReadFailure
{
    public QuotaReadFailure(QuotaFailureKind kind, TimeSpan? retryAfter = null)
    {
        if (retryAfter is { } delay && delay < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(retryAfter), "A retry delay cannot be negative.");
        }

        Kind = kind;
        RetryAfter = retryAfter;
    }

    public QuotaFailureKind Kind { get; }

    public TimeSpan? RetryAfter { get; }
}
