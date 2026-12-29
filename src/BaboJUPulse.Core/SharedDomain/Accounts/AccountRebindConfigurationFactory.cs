using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>
/// Builds the persisted rebind record and its pending protected-entry cleanup list. It
/// stays outside the binding transaction so the transaction remains readable and its
/// type coupling stays bounded.
/// </summary>
internal static class AccountRebindConfigurationFactory
{
    internal static AccountConfiguration Create(
        AccountConfiguration configuration,
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        AccountSecretSet secrets,
        DateTimeOffset verifiedAt) =>
        configuration with
        {
            Enabled = true,
            ProviderId = enrollment.ProviderId.Value,
            Alias = request.Alias,
            ProviderSettings = new Dictionary<string, string>(
                enrollment.ProviderSettings,
                StringComparer.Ordinal),
            BindingKeyId = secrets.Binding.KeyId,
            BindingFingerprint = secrets.Binding.Fingerprint,
            PendingCleanupTargets = CreatePendingCleanupTargets(configuration),
            AuthorizationKind = enrollment.AuthorizationKind,
            LastVerifiedAt = verifiedAt,
        };

    private static List<string> CreatePendingCleanupTargets(AccountConfiguration configuration) =>
        AccountCleanupTargets.Add(
            configuration.PendingCleanupTargets,
            AccountKeyTarget.Create(
                configuration.ProviderId,
                configuration.AccountId,
                configuration.BindingKeyId));
}
