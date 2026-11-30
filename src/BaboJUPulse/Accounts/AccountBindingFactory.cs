using System.ComponentModel;
using System.IO;
using System.Security.Cryptography;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Infrastructure;

namespace BaboJUPulse.Accounts;

internal sealed record BindingSecret(Guid KeyId, byte[] Key, string Fingerprint, string Target);

/// <summary>
/// Creates and persists the local binding material for one account. Secrets are written
/// to the namespaced Credential Manager target; configuration receives only the keyed
/// fingerprint and the opaque local key identifier.
/// </summary>
internal static class AccountBindingFactory
{
    private const int BindingKeyBytes = 32;

    internal static BindingSecret CreateSecret(QuotaAccountId accountId, QuotaBindingMaterial material)
    {
        var keyId = Guid.NewGuid();
        var key = RandomNumberGenerator.GetBytes(BindingKeyBytes);
        return new BindingSecret(
            keyId,
            key,
            QuotaBindingFingerprint.Create(key, material),
            WindowsCredentialStore.CreateTargetName(accountId.Value, keyId));
    }

    internal static AccountConfiguration CreateConfiguration(
        CodexEnrollmentInput input,
        QuotaAccountId accountId,
        BindingSecret secret,
        TimeProvider timeProvider) =>
        new()
        {
            AccountId = accountId.Value,
            ProviderId = AccountConfiguration.CodexProvider,
            Alias = input.Alias,
            Enabled = true,
            ExecutablePath = Path.GetFullPath(input.ExecutablePath),
            CodexHome = input.CodexHome is null ? null : Path.GetFullPath(input.CodexHome),
            BindingKeyId = secret.KeyId,
            BindingFingerprint = secret.Fingerprint,
            AuthorizationKind = AccountConfiguration.DelegatedAuthorization,
            LastVerifiedAt = timeProvider.GetUtcNow(),
        };

    internal static async Task<bool> TrySaveAsync(
        LocalAccountStore store,
        AccountConfiguration configuration,
        CancellationToken cancellationToken)
    {
        try
        {
            await store.SaveAsync(configuration, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception exception) when (IsExpectedLocalFailure(exception))
        {
            return false;
        }
    }

    internal static byte[]? ReadKey(AccountConfiguration configuration)
    {
        var target = WindowsCredentialStore.CreateTargetName(configuration.AccountId, configuration.BindingKeyId);
        return WindowsCredentialStore.Read(target);
    }

    internal static void DeleteSecretQuietly(string target)
    {
        try
        {
            WindowsCredentialStore.Delete(target);
        }
        catch (Exception exception) when (IsExpectedLocalFailure(exception))
        {
        }
    }

    internal static bool IsExpectedLocalFailure(Exception exception) =>
        exception is IOException or
        UnauthorizedAccessException or
        Win32Exception or
        ArgumentException;
}
