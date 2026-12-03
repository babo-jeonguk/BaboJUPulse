using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Accounts;

/// <summary>
/// The small shared admission boundary for a new Account: the stage capacity, the
/// Provider-local single/multiple rule, and an optional Provider context collision check.
/// It performs no provider request and owns no persisted state.
/// </summary>
internal static class EnrollmentAdmission
{
    internal static bool CanReserveSlot(LocalAccountLoadResult load, ProviderId providerId)
    {
        ArgumentNullException.ThrowIfNull(load);
        return load.Accounts.Count < LocalAccountStore.MaximumEnrollmentSlots &&
            (ProviderEnrollmentPolicy.AllowsMultipleAccounts(providerId.Value) ||
                !load.Accounts.Any(account => string.Equals(
                    account.ProviderId,
                    providerId.Value,
                    StringComparison.Ordinal)));
    }

    internal static AccountOperationResult EnrollmentLimitFailure() =>
        AccountOperationResult.ProviderFailure(
            new QuotaReadFailure(QuotaFailureKind.EnrollmentLimitReached));

    internal static QuotaReadFailure? ValidateContext(
        IQuotaProviderComposition composition,
        AccountEnrollmentRequest request,
        IReadOnlyList<AccountConfiguration> existingAccounts,
        QuotaAccountId? rebindAccountId)
    {
        ArgumentNullException.ThrowIfNull(composition);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(existingAccounts);

        return composition is IProviderEnrollmentContextValidator validator
            ? validator.ValidateEnrollmentContext(request, existingAccounts, rebindAccountId)
            : null;
    }

    /// <summary>
    /// A callback evaluated inside the collection write lease, so a concurrent process
    /// cannot add a colliding Provider context between the pre-check and the durable write.
    /// </summary>
    internal static AccountStoreDurableValidator?
        CreateDurableValidator(
            IQuotaProviderComposition composition,
            AccountEnrollmentRequest request,
            QuotaAccountId? rebindAccountId)
    {
        ArgumentNullException.ThrowIfNull(composition);
        ArgumentNullException.ThrowIfNull(request);

        if (composition is not IProviderEnrollmentContextValidator validator)
        {
            return null;
        }

        return accounts =>
        {
            var failure = validator.ValidateEnrollmentContext(request, accounts, rebindAccountId);
            if (failure is null)
            {
                return null;
            }

            return failure.Kind switch
            {
                QuotaFailureKind.DuplicateContext => AccountStoreOutcome.ContextConflict,
                QuotaFailureKind.ContextRequired => AccountStoreOutcome.ContextRequired,
                _ => AccountStoreOutcome.ContextUnavailable,
            };
        };
    }
}
