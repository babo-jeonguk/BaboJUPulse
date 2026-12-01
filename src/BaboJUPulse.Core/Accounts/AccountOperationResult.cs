using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Accounts;

public sealed record AccountOperationResult
{
    private AccountOperationResult(
        bool isSuccess,
        QuotaReadFailure? failure,
        bool isStorageFailure,
        bool isLocalBindingFailure,
        bool isDeferredActivation)
    {
        IsSuccess = isSuccess;
        Failure = failure;
        IsStorageFailure = isStorageFailure;
        IsLocalBindingFailure = isLocalBindingFailure;
        IsDeferredActivation = isDeferredActivation;
    }

    public bool IsSuccess { get; }

    public QuotaReadFailure? Failure { get; }

    public bool IsStorageFailure { get; }

    public bool IsLocalBindingFailure { get; }

    public bool IsDeferredActivation { get; }

    public static AccountOperationResult Success { get; } = new(true, null, false, false, false);

    public static AccountOperationResult ProviderFailure(QuotaReadFailure failure) =>
        new(false, failure, false, false, false);

    public static AccountOperationResult StorageFailure { get; } = new(false, null, true, false, false);

    public static AccountOperationResult LocalBindingFailure { get; } = new(false, null, false, true, false);

    public static AccountOperationResult DeferredActivation { get; } = new(false, null, false, false, true);
}
