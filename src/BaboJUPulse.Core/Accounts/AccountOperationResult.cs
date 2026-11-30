using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Accounts;

public sealed record AccountOperationResult
{
    private AccountOperationResult(
        bool isSuccess,
        QuotaReadFailure? failure,
        bool isStorageFailure,
        bool isLocalBindingFailure)
    {
        IsSuccess = isSuccess;
        Failure = failure;
        IsStorageFailure = isStorageFailure;
        IsLocalBindingFailure = isLocalBindingFailure;
    }

    public bool IsSuccess { get; }

    public QuotaReadFailure? Failure { get; }

    public bool IsStorageFailure { get; }

    public bool IsLocalBindingFailure { get; }

    public static AccountOperationResult Success { get; } = new(true, null, false, false);

    public static AccountOperationResult ProviderFailure(QuotaReadFailure failure) =>
        new(false, failure, false, false);

    public static AccountOperationResult StorageFailure { get; } = new(false, null, true, false);

    public static AccountOperationResult LocalBindingFailure { get; } = new(false, null, false, true);
}

public sealed record CodexEnrollmentInput(
    string ExecutablePath,
    string? CodexHome,
    string Alias,
    bool ConsentGranted);
