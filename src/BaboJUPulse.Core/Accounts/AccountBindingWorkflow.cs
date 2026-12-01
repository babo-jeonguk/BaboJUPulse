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
    Task<QuotaActivationOutcome> ActivateAsync(
        AccountConfiguration configuration,
        byte[] key,
        CancellationToken cancellationToken);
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
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(enrollment);

        var accountId = QuotaAccountId.New();
        var secret = AccountBindingService.CreateSecret(enrollment.ProviderId, accountId, enrollment.BindingMaterial);
        try
        {
            var configuration = await TryStoreNewAsync(
                request,
                enrollment,
                accountId,
                secret,
                cancellationToken).ConfigureAwait(false);
            if (configuration is null)
            {
                return AccountOperationResult.StorageFailure;
            }

            var failure = await TryActivateNewAsync(configuration, secret, cancellationToken).ConfigureAwait(false);
            return failure ?? AccountOperationResult.Success;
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

    private async Task<AccountConfiguration?> TryStoreNewAsync(
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        QuotaAccountId accountId,
        BindingSecret secret,
        CancellationToken cancellationToken)
    {
        _binding.WriteKey(secret);
        var configuration = _binding.CreateConfiguration(request, enrollment, accountId, secret);
        if (await AccountBindingService.TrySaveAsync(_store, configuration, cancellationToken).ConfigureAwait(false))
        {
            return configuration;
        }

        AccountBindingService.DeleteTargetQuietly(KeyStore, secret.Target);
        return null;
    }

    private async Task<AccountOperationResult?> TryActivateNewAsync(
        AccountConfiguration configuration,
        BindingSecret secret,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await _activation
                .ActivateAsync(configuration, secret.KeyData, cancellationToken)
                .ConfigureAwait(false);
            if (result == QuotaActivationOutcome.Activated)
            {
                return null;
            }

            AccountBindingService.DeleteTargetQuietly(KeyStore, secret.Target);
            _ = await AccountBindingService.TrySaveAsync(_store, null, cancellationToken).ConfigureAwait(false);
            return AccountOperationResult.DeferredActivation;
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            AccountBindingService.DeleteTargetQuietly(KeyStore, secret.Target);
            _ = await AccountBindingService.TrySaveAsync(_store, null, cancellationToken).ConfigureAwait(false);
            return AccountOperationResult.StorageFailure;
        }
    }

    public async Task<AccountOperationResult> RebindAsync(
        AccountConfiguration configuration,
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(enrollment);

        var accountId = new QuotaAccountId(configuration.AccountId);
        var secret = AccountBindingService.CreateSecret(enrollment.ProviderId, accountId, enrollment.BindingMaterial);
        var oldTarget = AccountKeyTarget.Create(configuration.ProviderId, configuration.AccountId, configuration.BindingKeyId);
        try
        {
            var updated = await TryStoreRebindAsync(
                configuration,
                request,
                enrollment,
                secret,
                cancellationToken).ConfigureAwait(false);
            if (updated is null)
            {
                return AccountOperationResult.StorageFailure;
            }

            var failure = await TryActivateRebindAsync(
                configuration,
                updated,
                secret,
                cancellationToken).ConfigureAwait(false);
            if (failure is not null)
            {
                return failure;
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
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        BindingSecret secret,
        CancellationToken cancellationToken)
    {
        _binding.WriteKey(secret);
        var updated = CreateRebindConfiguration(configuration, request, enrollment, secret);
        if (await AccountBindingService.TrySaveAsync(_store, updated, cancellationToken).ConfigureAwait(false))
        {
            return updated;
        }

        AccountBindingService.DeleteTargetQuietly(KeyStore, secret.Target);
        return null;
    }

    private AccountConfiguration CreateRebindConfiguration(
        AccountConfiguration configuration,
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        BindingSecret secret) =>
        configuration with
        {
            Enabled = true,
            ProviderId = enrollment.ProviderId.Value,
            Alias = request.Alias,
            ProviderSettings = new Dictionary<string, string>(
                enrollment.ProviderSettings,
                StringComparer.Ordinal),
            BindingKeyId = secret.KeyId,
            BindingFingerprint = secret.Fingerprint,
            AuthorizationKind = enrollment.AuthorizationKind,
            LastVerifiedAt = _binding.GetUtcNow(),
        };

    private async Task<AccountOperationResult?> TryActivateRebindAsync(
        AccountConfiguration previous,
        AccountConfiguration updated,
        BindingSecret secret,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await _activation
                .ActivateAsync(updated, secret.KeyData, cancellationToken)
                .ConfigureAwait(false);
            if (result == QuotaActivationOutcome.Activated)
            {
                return null;
            }

            AccountBindingService.DeleteTargetQuietly(KeyStore, secret.Target);
            _ = await AccountBindingService.TrySaveAsync(_store, previous, cancellationToken).ConfigureAwait(false);
            return AccountOperationResult.DeferredActivation;
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            AccountBindingService.DeleteTargetQuietly(KeyStore, secret.Target);
            _ = await AccountBindingService.TrySaveAsync(_store, previous, cancellationToken).ConfigureAwait(false);
            return AccountOperationResult.StorageFailure;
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
