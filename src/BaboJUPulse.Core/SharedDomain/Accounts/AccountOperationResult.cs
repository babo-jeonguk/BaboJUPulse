using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

public sealed record AccountOperationResult
{
    private AccountOperationResult(
        bool isSuccess,
        QuotaReadFailure? failure,
        bool isStorageFailure,
        bool isLocalBindingFailure,
        bool isDeferredActivation,
        bool isCleanupIncomplete,
        QuotaAccountId? accountId)
    {
        IsSuccess = isSuccess;
        Failure = failure;
        IsStorageFailure = isStorageFailure;
        IsLocalBindingFailure = isLocalBindingFailure;
        IsDeferredActivation = isDeferredActivation;
        IsCleanupIncomplete = isCleanupIncomplete;
        AccountId = accountId;
    }

    public bool IsSuccess { get; }

    public QuotaReadFailure? Failure { get; }

    public bool IsStorageFailure { get; }

    public bool IsLocalBindingFailure { get; }

    public bool IsDeferredActivation { get; }

    public bool IsCleanupIncomplete { get; }

    /// <summary>
    /// The exact local Account that this successful enrollment created, when one exists.
    /// UI and recovery routing use this identity instead of selecting a Provider's first
    /// or last record.
    /// </summary>
    public QuotaAccountId? AccountId { get; }

    public static AccountOperationResult Success { get; } =
        new(true, null, false, false, false, false, null);

    public static AccountOperationResult SuccessFor(QuotaAccountId accountId) =>
        new(true, null, false, false, false, false, accountId);

    public static AccountOperationResult ProviderFailure(QuotaReadFailure failure) =>
        new(false, failure, false, false, false, false, null);

    public static AccountOperationResult StorageFailure { get; } =
        new(false, null, true, false, false, false, null);

    public static AccountOperationResult LocalBindingFailure { get; } =
        new(false, null, false, true, false, false, null);

    public static AccountOperationResult DeferredActivation { get; } =
        new(false, null, false, false, true, false, null);

    public static AccountOperationResult CleanupIncomplete { get; } =
        new(false, null, false, false, false, true, null);

    internal static AccountOperationResult FailedEnrollment(QuotaEnrollmentResult result) =>
        ProviderFailure(result.Failure ?? new QuotaReadFailure(QuotaFailureKind.Malformed));

    internal static AccountOperationResult UnsupportedProvider() =>
        ProviderFailure(new QuotaReadFailure(QuotaFailureKind.Unsupported));

    internal static AccountOperationResult MissingProviderSecret() =>
        ProviderFailure(new QuotaReadFailure(QuotaFailureKind.BindingUnavailable));
}
