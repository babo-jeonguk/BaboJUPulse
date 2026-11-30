using System.Security.Cryptography;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Infrastructure;

namespace BaboJUPulse.Accounts;

/// <summary>
/// Persists a verified enrollment as a local account. A new account writes the
/// credential before configuration; a rebind writes the new credential, swaps the
/// configuration reference, and only then removes the previous key.
/// </summary>
internal static class AccountBinder
{
    internal static async Task<AccountOperationResult> BindNewAsync(
        LocalAccountStore store,
        CodexEnrollmentInput input,
        PreparedEnrollment prepared,
        TimeProvider timeProvider,
        AccountRuntime runtime,
        CancellationToken cancellationToken)
    {
        var accountId = QuotaAccountId.New();
        var secret = AccountBindingFactory.CreateSecret(accountId, prepared.Enrollment.BindingMaterial);
        try
        {
            var configuration = await TryWriteNewAsync(store, input, accountId, secret, timeProvider, cancellationToken)
                .ConfigureAwait(false);
            if (configuration is null)
            {
                return AccountOperationResult.StorageFailure;
            }

            await runtime.ActivateAsync(configuration, secret.Key).ConfigureAwait(false);
            return AccountOperationResult.Success;
        }
        catch (Exception exception) when (AccountBindingFactory.IsExpectedLocalFailure(exception))
        {
            AccountBindingFactory.DeleteSecretQuietly(secret.Target);
            return AccountOperationResult.StorageFailure;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret.Key);
        }
    }

    internal static async Task<AccountOperationResult> RebindAsync(
        LocalAccountStore store,
        AccountConfiguration configuration,
        PreparedEnrollment prepared,
        TimeProvider timeProvider,
        AccountRuntime runtime,
        CancellationToken cancellationToken)
    {
        var accountId = new QuotaAccountId(configuration.AccountId);
        var secret = AccountBindingFactory.CreateSecret(accountId, prepared.Enrollment.BindingMaterial);
        try
        {
            var updated = await TryWriteRebindAsync(store, configuration, secret, timeProvider, cancellationToken)
                .ConfigureAwait(false);
            if (updated is null)
            {
                return AccountOperationResult.StorageFailure;
            }

            await runtime.ActivateAsync(updated, secret.Key).ConfigureAwait(false);
            return AccountOperationResult.Success;
        }
        catch (Exception exception) when (AccountBindingFactory.IsExpectedLocalFailure(exception))
        {
            AccountBindingFactory.DeleteSecretQuietly(secret.Target);
            return AccountOperationResult.StorageFailure;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret.Key);
        }
    }

    private static async Task<AccountConfiguration?> TryWriteNewAsync(
        LocalAccountStore store,
        CodexEnrollmentInput input,
        QuotaAccountId accountId,
        BindingSecret secret,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        WindowsCredentialStore.Write(secret.Target, secret.Key);
        var configuration = AccountBindingFactory.CreateConfiguration(input, accountId, secret, timeProvider);
        if (await AccountBindingFactory.TrySaveAsync(store, configuration, cancellationToken).ConfigureAwait(false))
        {
            return configuration;
        }

        AccountBindingFactory.DeleteSecretQuietly(secret.Target);
        return null;
    }

    private static async Task<AccountConfiguration?> TryWriteRebindAsync(
        LocalAccountStore store,
        AccountConfiguration configuration,
        BindingSecret secret,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        WindowsCredentialStore.Write(secret.Target, secret.Key);
        var updated = configuration with
        {
            Enabled = true,
            BindingKeyId = secret.KeyId,
            BindingFingerprint = secret.Fingerprint,
            LastVerifiedAt = timeProvider.GetUtcNow(),
        };
        if (await AccountBindingFactory.TrySaveAsync(store, updated, cancellationToken).ConfigureAwait(false))
        {
            var oldTarget = WindowsCredentialStore.CreateTargetName(
                configuration.AccountId,
                configuration.BindingKeyId);
            AccountBindingFactory.DeleteSecretQuietly(oldTarget);
            return updated;
        }

        AccountBindingFactory.DeleteSecretQuietly(secret.Target);
        return null;
    }
}
