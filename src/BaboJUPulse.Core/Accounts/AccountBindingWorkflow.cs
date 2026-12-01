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

    public Task<AccountOperationResult> BindNewAsync(
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        CancellationToken cancellationToken) =>
        BindNewCoreAsync(request, enrollment, providerSecretValue: null, cancellationToken);

    public Task<AccountOperationResult> BindNewAsync(
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        ReadOnlyMemory<byte> providerSecret,
        CancellationToken cancellationToken) =>
        BindNewCoreAsync(request, enrollment, providerSecret, cancellationToken);

    private async Task<AccountOperationResult> BindNewCoreAsync(
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        ReadOnlyMemory<byte>? providerSecretValue,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(enrollment);

        if (NeedsMissingProviderSecret(enrollment, providerSecretValue))
        {
            return MissingProviderSecretResult();
        }

        var accountId = QuotaAccountId.New();
        using var secrets = AccountSecretSet.Create(
            enrollment.ProviderId,
            accountId,
            enrollment.BindingMaterial,
            providerSecretValue);
        try
        {
            var configuration = await TryStoreNewAsync(
                request,
                enrollment,
                accountId,
                secrets,
                cancellationToken).ConfigureAwait(false);
            if (configuration is null)
            {
                return AccountOperationResult.StorageFailure;
            }

            return await TryActivateNewAsync(configuration, secrets, cancellationToken).ConfigureAwait(false) ??
                AccountOperationResult.Success;
        }
        catch (OperationCanceledException)
        {
            await DeleteFailedNewAsync(secrets).ConfigureAwait(false);
            throw;
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            await DeleteFailedNewAsync(secrets).ConfigureAwait(false);
            return AccountOperationResult.StorageFailure;
        }
    }

    private static bool NeedsMissingProviderSecret(
        QuotaEnrollment enrollment,
        ReadOnlyMemory<byte>? providerSecret) =>
        enrollment.AuthorizationKind == QuotaAuthorizationKind.UserSuppliedKey &&
        providerSecret is not { Length: > 0 };

    private static AccountOperationResult MissingProviderSecretResult() =>
        AccountOperationResult.ProviderFailure(
            new QuotaReadFailure(QuotaFailureKind.BindingUnavailable));

    private async Task<AccountConfiguration?> TryStoreNewAsync(
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        QuotaAccountId accountId,
        AccountSecretSet secrets,
        CancellationToken cancellationToken)
    {
        secrets.Write(_binding);
        var configuration = _binding.CreateConfiguration(
            request,
            enrollment,
            accountId,
            secrets.Binding,
            secrets.ProviderSecretKeyId);
        if (await AccountBindingService.TrySaveAsync(_store, configuration, cancellationToken).ConfigureAwait(false))
        {
            return configuration;
        }

        secrets.DeleteTargets(_binding);
        return null;
    }

    private async Task<AccountOperationResult?> TryActivateNewAsync(
        AccountConfiguration configuration,
        AccountSecretSet secrets,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await _activation
                .ActivateAsync(configuration, secrets.KeyData, cancellationToken)
                .ConfigureAwait(false);
            if (result == QuotaActivationOutcome.Activated)
            {
                return null;
            }

            DeleteStoredSecrets(configuration);
            _ = await AccountBindingService.TrySaveAsync(_store, null, cancellationToken).ConfigureAwait(false);
            return AccountOperationResult.DeferredActivation;
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            DeleteStoredSecrets(configuration);
            _ = await AccountBindingService.TrySaveAsync(_store, null, cancellationToken).ConfigureAwait(false);
            return AccountOperationResult.StorageFailure;
        }
    }

    private async Task DeleteFailedNewAsync(AccountSecretSet secrets)
    {
        secrets.DeleteTargets(_binding);
        _ = await AccountBindingService
            .TrySaveAsync(_store, null, CancellationToken.None)
            .ConfigureAwait(false);
    }

    private void DeleteStoredSecrets(AccountConfiguration configuration)
    {
        AccountBindingService.DeleteTargetQuietly(
            KeyStore,
            AccountKeyTarget.Create(configuration.ProviderId, configuration.AccountId, configuration.BindingKeyId));
        if (configuration.ProviderSecretKeyId is { } providerSecretKeyId &&
            providerSecretKeyId != Guid.Empty)
        {
            AccountBindingService.DeleteTargetQuietly(
                KeyStore,
                AccountKeyTarget.CreateProviderSecret(
                    configuration.ProviderId,
                    configuration.AccountId,
                    providerSecretKeyId));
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

        if (RejectUserSuppliedRebind(configuration) is { } rejected)
        {
            return rejected;
        }

        using var secrets = CreateRebindSecrets(configuration, enrollment);
        try
        {
            var updated = await TryStoreRebindAsync(
                configuration,
                request,
                enrollment,
                secrets,
                cancellationToken).ConfigureAwait(false);
            if (updated is null)
            {
                return AccountOperationResult.StorageFailure;
            }

            var failure = await TryActivateRebindAsync(
                configuration,
                updated,
                secrets,
                cancellationToken).ConfigureAwait(false);
            if (failure is not null)
            {
                return failure;
            }

            DeleteOldBindingKey(configuration);
            return AccountOperationResult.Success;
        }
        catch (OperationCanceledException)
        {
            await RollBackRebindAsync(secrets, configuration, CancellationToken.None).ConfigureAwait(false);
            throw;
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            await RollBackRebindAsync(secrets, configuration, CancellationToken.None).ConfigureAwait(false);
            return AccountOperationResult.StorageFailure;
        }
    }

    private static AccountOperationResult? RejectUserSuppliedRebind(AccountConfiguration configuration) =>
        configuration.AuthorizationKind == QuotaAuthorizationKind.UserSuppliedKey
            ? AccountOperationResult.ProviderFailure(
                new QuotaReadFailure(QuotaFailureKind.Unsupported))
            : null;

    private static AccountSecretSet CreateRebindSecrets(
        AccountConfiguration configuration,
        QuotaEnrollment enrollment) =>
        AccountSecretSet.Create(
            enrollment.ProviderId,
            new QuotaAccountId(configuration.AccountId),
            enrollment.BindingMaterial,
            providerSecret: null);

    private void DeleteOldBindingKey(AccountConfiguration configuration) =>
        AccountBindingService.DeleteTargetQuietly(
            KeyStore,
            AccountKeyTarget.Create(
                configuration.ProviderId,
                configuration.AccountId,
                configuration.BindingKeyId));

    private async Task<AccountConfiguration?> TryStoreRebindAsync(
        AccountConfiguration configuration,
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        AccountSecretSet secrets,
        CancellationToken cancellationToken)
    {
        secrets.Write(_binding);
        var updated = CreateRebindConfiguration(configuration, request, enrollment, secrets);
        if (await AccountBindingService.TrySaveAsync(_store, updated, cancellationToken).ConfigureAwait(false))
        {
            return updated;
        }

        secrets.DeleteTargets(_binding);
        return null;
    }

    private AccountConfiguration CreateRebindConfiguration(
        AccountConfiguration configuration,
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        AccountSecretSet secrets) =>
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
            AuthorizationKind = enrollment.AuthorizationKind,
            LastVerifiedAt = _binding.GetUtcNow(),
        };

    private async Task<AccountOperationResult?> TryActivateRebindAsync(
        AccountConfiguration previous,
        AccountConfiguration updated,
        AccountSecretSet secrets,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await _activation
                .ActivateAsync(updated, secrets.KeyData, cancellationToken)
                .ConfigureAwait(false);
            if (result == QuotaActivationOutcome.Activated)
            {
                return null;
            }

            await RollBackRebindAsync(secrets, previous, cancellationToken).ConfigureAwait(false);
            return AccountOperationResult.DeferredActivation;
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            await RollBackRebindAsync(secrets, previous, cancellationToken).ConfigureAwait(false);
            return AccountOperationResult.StorageFailure;
        }
    }

    private async Task RollBackRebindAsync(
        AccountSecretSet secrets,
        AccountConfiguration previous,
        CancellationToken cancellationToken)
    {
        secrets.DeleteTargets(_binding);
        _ = await AccountBindingService.TrySaveAsync(_store, previous, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AccountOperationResult> RemoveAsync(
        AccountConfiguration configuration,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        try
        {
            _binding.DeleteKey(configuration);
            _binding.DeleteProviderSecret(configuration);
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
