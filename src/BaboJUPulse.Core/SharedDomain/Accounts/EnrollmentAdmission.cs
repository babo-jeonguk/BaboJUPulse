using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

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
    /// The returned validator runs inside the write lease, so that another process cannot add a colliding
    /// context between the check and the write.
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
