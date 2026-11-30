using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Accounts;

public sealed record AccountOperationResult
{
    private AccountOperationResult(bool isSuccess, QuotaReadFailure? failure, bool isStorageFailure)
    {
        IsSuccess = isSuccess;
        Failure = failure;
        IsStorageFailure = isStorageFailure;
    }

    public bool IsSuccess { get; }

    public QuotaReadFailure? Failure { get; }

    public bool IsStorageFailure { get; }

    public static AccountOperationResult Success { get; } = new(true, null, false);

    public static AccountOperationResult ProviderFailure(QuotaReadFailure failure) => new(false, failure, false);

    public static AccountOperationResult StorageFailure { get; } = new(false, null, true);
}

public sealed record CodexEnrollmentInput(
    string ExecutablePath,
    string? CodexHome,
    string Alias,
    bool ConsentGranted);
