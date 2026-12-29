using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>
/// Shared adapter between the persisted Account Collection and an optional
/// provider-local activation context validator. It keeps the provider composition
/// resolver and context failure vocabulary out of the settings service.
/// </summary>
internal static class AccountActivationContextGuard
{
    internal static Func<AccountConfiguration, IReadOnlyList<AccountConfiguration>, AccountOperationResult?>?
        CreateValidator(QuotaProviderCompositionResolver? compositions)
    {
        if (compositions is null)
        {
            return null;
        }

        return (configuration, accounts) =>
        {
            var composition = compositions.Find(new ProviderId(configuration.ProviderId));
            if (composition is not IProviderActivationContextValidator validator)
            {
                return null;
            }

            var failure = validator.ValidateActivationContext(configuration, accounts);
            return failure is null
                ? null
                : AccountOperationResult.ProviderFailure(failure);
        };
    }

    internal static string FormatMessage(QuotaReadFailure? failure) =>
        failure?.Kind switch
        {
            QuotaFailureKind.DuplicateContext =>
                "Two saved accounts name the same local context directory. Remove one account and enroll again with a distinct existing directory.",
            QuotaFailureKind.ContextRequired =>
                "An account saved by an earlier version cannot be read any more. Remove it and add it again.",
            _ =>
                "The saved local context directory is unavailable or could not be resolved safely. Restore it, or remove the affected account and enroll again.",
        };
}
