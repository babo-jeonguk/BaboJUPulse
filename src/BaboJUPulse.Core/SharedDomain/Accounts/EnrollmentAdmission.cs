using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>
/// The small shared admission boundary for a new Account: the stage capacity, the
/// Provider-local single/multiple rule, and an optional Provider context collision check.
/// It performs no provider request and owns no persisted state.
/// </summary>
internal static class EnrollmentAdmission
{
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

    /// <summary>
    /// Builds the durable validator for restoring an existing record's own context during
    /// rebind rollback. It prevents a rollback from reclaiming a context that a sibling
    /// Account acquired after the rebind commit.
    /// </summary>
    internal static AccountStoreDurableValidator? CreateDurableValidatorForConfiguration(
        IQuotaProviderComposition composition,
        AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(composition);
        ArgumentNullException.ThrowIfNull(configuration);

        var request = new AccountEnrollmentRequest(
            configuration.Alias,
            consentGranted: true,
            configuration.ProviderSettings);
        return CreateDurableValidator(
            composition,
            request,
            new QuotaAccountId(configuration.AccountId));
    }
}
