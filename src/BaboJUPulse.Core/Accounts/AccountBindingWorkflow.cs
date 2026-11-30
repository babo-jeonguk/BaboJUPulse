using System.Security.Cryptography;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Accounts;

/// <summary>
/// Activation boundary used by the account binding workflow. The production
/// implementation owns the refresh runtime; tests can observe or fail activation
/// without starting a provider process.
/// </summary>
public interface IAccountActivation
{
    Task ActivateAsync(AccountConfiguration configuration, byte[] key);
}

/// <summary>
/// Persists a verified enrollment as a local account. New accounts and rebinds write
/// the new key and configuration before activation. A failed activation removes the new
/// key and restores the previous configuration when one existed.
/// </summary>
public sealed class AccountBindingWorkflow
{
    private readonly LocalAccountStore _store;
    private readonly AccountBindingService _binding;
    private readonly IAccountActivation _activation;

    public AccountBindingWorkflow(
        LocalAccountStore store,
        AccountBindingService binding,
        IAccountActivation activation)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(activation);

        _store = store;
        _binding = binding;
        _activation = activation;
    }

    public async Task<AccountOperationResult> BindNewAsync(
        CodexEnrollmentInput input,
        QuotaEnrollment enrollment,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(enrollment);

        var accountId = QuotaAccountId.New();
        var secret = AccountBindingService.CreateSecret(accountId, enrollment.BindingMaterial);
        try
        {
            _binding.WriteKey(secret);
            var configuration = _binding.CreateConfiguration(input, accountId, secret);
            if (!await AccountBindingService.TrySaveAsync(_store, configuration, cancellationToken).ConfigureAwait(false))
            {
                AccountBindingService.DeleteTargetQuietly(KeyStore, secret.Target);
                return AccountOperationResult.StorageFailure;
            }

            try
            {
                await _activation.ActivateAsync(configuration, secret.KeyData).ConfigureAwait(false);
            }
            catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
            {
                AccountBindingService.DeleteTargetQuietly(KeyStore, secret.Target);
                _ = await AccountBindingService.TrySaveAsync(_store, null, cancellationToken).ConfigureAwait(false);
                return AccountOperationResult.StorageFailure;
            }

            return AccountOperationResult.Success;
        }
        catch (OperationCanceledException)
        {
            AccountBindingService.DeleteTargetQuietly(KeyStore, secret.Target);
            _ = await AccountBindingService.TrySaveAsync(_store, null, CancellationToken.None).ConfigureAwait(false);
            throw;
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            AccountBindingService.DeleteTargetQuietly(KeyStore, secret.Target);
            return AccountOperationResult.StorageFailure;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret.KeyData);
        }
    }

    public async Task<AccountOperationResult> RebindAsync(
        AccountConfiguration configuration,
        QuotaEnrollment enrollment,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(enrollment);

        var accountId = new QuotaAccountId(configuration.AccountId);
        var secret = AccountBindingService.CreateSecret(accountId, enrollment.BindingMaterial);
        var oldTarget = AccountKeyTarget.Create(configuration.AccountId, configuration.BindingKeyId);
        try
        {
            var updated = await TryStoreRebindAsync(configuration, secret, cancellationToken).ConfigureAwait(false);
            if (updated is null)
            {
                return AccountOperationResult.StorageFailure;
            }

            if (!await TryActivateRebindAsync(configuration, updated, secret, cancellationToken).ConfigureAwait(false))
            {
                return AccountOperationResult.StorageFailure;
            }

            AccountBindingService.DeleteTargetQuietly(KeyStore, oldTarget);
            return AccountOperationResult.Success;
        }
        catch (OperationCanceledException)
        {
            AccountBindingService.DeleteTargetQuietly(KeyStore, secret.Target);
            _ = await AccountBindingService.TrySaveAsync(_store, configuration, CancellationToken.None).ConfigureAwait(false);
            throw;
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            AccountBindingService.DeleteTargetQuietly(KeyStore, secret.Target);
            return AccountOperationResult.StorageFailure;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret.KeyData);
        }
    }

    private async Task<AccountConfiguration?> TryStoreRebindAsync(
        AccountConfiguration configuration,
        BindingSecret secret,
        CancellationToken cancellationToken)
    {
        _binding.WriteKey(secret);
        var updated = configuration with
        {
            Enabled = true,
            BindingKeyId = secret.KeyId,
            BindingFingerprint = secret.Fingerprint,
            LastVerifiedAt = _binding.GetUtcNow(),
        };
        if (await AccountBindingService.TrySaveAsync(_store, updated, cancellationToken).ConfigureAwait(false))
        {
            return updated;
        }

        AccountBindingService.DeleteTargetQuietly(KeyStore, secret.Target);
        return null;
    }

    private async Task<bool> TryActivateRebindAsync(
        AccountConfiguration previous,
        AccountConfiguration updated,
        BindingSecret secret,
        CancellationToken cancellationToken)
    {
        try
        {
            await _activation.ActivateAsync(updated, secret.KeyData).ConfigureAwait(false);
            return true;
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            AccountBindingService.DeleteTargetQuietly(KeyStore, secret.Target);
            _ = await AccountBindingService.TrySaveAsync(_store, previous, cancellationToken).ConfigureAwait(false);
            return false;
        }
    }

    public async Task<AccountOperationResult> RemoveAsync(
        AccountConfiguration configuration,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        try
        {
            _binding.DeleteKey(configuration);
            if (!await AccountBindingService.TrySaveAsync(_store, null, cancellationToken).ConfigureAwait(false))
            {
                return AccountOperationResult.StorageFailure;
            }

            return AccountOperationResult.Success;
        }
        catch (OperationCanceledException)
        {
            _ = await AccountBindingService.TrySaveAsync(_store, null, CancellationToken.None).ConfigureAwait(false);
            throw;
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            return AccountOperationResult.StorageFailure;
        }
    }

    private IAccountKeyStore KeyStore => _binding.KeyStore;
}
