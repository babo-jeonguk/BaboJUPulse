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
    private readonly AccountLocalState? _localState;

    public AccountBindingWorkflow(
        LocalAccountStore store,
        AccountBindingService binding,
        IAccountActivation activation,
        AccountLocalState? localState = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(activation);

        _store = store;
        _binding = binding;
        _activation = activation;
        _localState = localState;
    }

    internal Task<LocalAccountLoadResult> LoadAsync(CancellationToken cancellationToken) =>
        _store.LoadAsync(cancellationToken);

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
        var localStateAttempted = false;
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
                return await TryDeleteFailedNewAsync(
                    secrets,
                    enrollment,
                    removeLocalState: false).ConfigureAwait(false)
                    ? AccountOperationResult.StorageFailure
                    : AccountOperationResult.CleanupIncomplete;
            }

            localStateAttempted = true;
            if (!await TryCreateLocalStateAsync(enrollment, cancellationToken).ConfigureAwait(false))
            {
                return await TryDeleteFailedNewAsync(
                    secrets,
                    enrollment,
                    removeLocalState: true).ConfigureAwait(false)
                    ? AccountOperationResult.StorageFailure
                    : AccountOperationResult.CleanupIncomplete;
            }

            return await TryActivateNewAsync(configuration, secrets, cancellationToken).ConfigureAwait(false) ??
                AccountOperationResult.Success;
        }
        catch (OperationCanceledException exception)
        {
            if (!await TryDeleteFailedNewAsync(
                secrets,
                enrollment,
                localStateAttempted).ConfigureAwait(false))
            {
                throw CleanupFailure("The new account cleanup did not complete.", exception);
            }

            throw;
        }
        catch (AccountCleanupException)
        {
            return AccountOperationResult.CleanupIncomplete;
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            return await TryDeleteFailedNewAsync(
                secrets,
                enrollment,
                localStateAttempted).ConfigureAwait(false)
                ? AccountOperationResult.StorageFailure
                : AccountOperationResult.CleanupIncomplete;
        }
    }

    private async Task<bool> TryCreateLocalStateAsync(
        QuotaEnrollment enrollment,
        CancellationToken cancellationToken) =>
        _localState is not { } localState ||
        await localState.TryCreateAsync(enrollment, cancellationToken).ConfigureAwait(false);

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
        var configuration = _binding.CreateConfiguration(
            request,
            enrollment,
            accountId,
            secrets.Binding,
            secrets.ProviderSecretKeyId);
        if (!await AccountBindingService.TrySaveAsync(_store, configuration, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        secrets.Write(_binding);
        return configuration;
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

            return await TryCleanupNewAfterActivationFailureAsync(
                configuration,
                cancellationToken).ConfigureAwait(false)
                ? AccountOperationResult.DeferredActivation
                : AccountOperationResult.CleanupIncomplete;
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            return await TryCleanupNewAfterActivationFailureAsync(
                configuration,
                cancellationToken).ConfigureAwait(false)
                ? AccountOperationResult.StorageFailure
                : AccountOperationResult.CleanupIncomplete;
        }
    }

    private async Task<bool> TryDeleteFailedNewAsync(
        AccountSecretSet secrets,
        QuotaEnrollment enrollment,
        bool removeLocalState)
    {
        if (removeLocalState &&
            _localState is { } localState &&
            !await localState.TryRemoveAsync(enrollment).ConfigureAwait(false))
        {
            return false;
        }

        if (!secrets.TryDeleteTargets(_binding, out _))
        {
            return false;
        }

        return await AccountBindingService
            .TrySaveAsync(_store, null, CancellationToken.None)
            .ConfigureAwait(false);
    }

    private async Task<bool> TryCleanupNewAfterActivationFailureAsync(
        AccountConfiguration configuration,
        CancellationToken cancellationToken)
    {
        if (_localState is { } localState &&
            !await localState.TryRemoveAsync(configuration).ConfigureAwait(false))
        {
            return false;
        }

        if (!TryDeleteStoredSecrets(configuration))
        {
            return false;
        }

        return await AccountBindingService
            .TrySaveAsync(_store, null, cancellationToken)
            .ConfigureAwait(false);
    }

    private bool TryDeleteStoredSecrets(AccountConfiguration configuration)
    {
        if (!TryDeleteTarget(
            AccountKeyTarget.Create(configuration.ProviderId, configuration.AccountId, configuration.BindingKeyId)))
        {
            return false;
        }

        if (configuration.ProviderSecretKeyId is { } providerSecretKeyId &&
            providerSecretKeyId != Guid.Empty &&
            !TryDeleteTarget(AccountKeyTarget.CreateProviderSecret(
                configuration.ProviderId,
                configuration.AccountId,
                providerSecretKeyId)))
        {
            return false;
        }

        return true;
    }

    private bool TryDeleteTarget(string target)
    {
        try
        {
            return KeyStore.Delete(target);
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            return false;
        }
    }

    private static AccountCleanupException CleanupFailure(
        string message,
        Exception? innerException = null) =>
        new(message, innerException);

    public async Task<AccountOperationResult> RebindAsync(
        AccountConfiguration configuration,
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(enrollment);

        if (RejectNonDelegatedRebind(configuration) is { } rejected)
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

            return await TryCompleteRebindCleanupAsync(
                updated,
                AccountKeyTarget.Create(
                    configuration.ProviderId,
                    configuration.AccountId,
                    configuration.BindingKeyId)).ConfigureAwait(false)
                ? AccountOperationResult.Success
                : AccountOperationResult.CleanupIncomplete;
        }
        catch (OperationCanceledException exception)
        {
            if (!await TryRollBackRebindAsync(
                secrets,
                configuration,
                CancellationToken.None).ConfigureAwait(false))
            {
                throw CleanupFailure("The rebind cleanup did not complete.", exception);
            }

            throw;
        }
        catch (AccountCleanupException)
        {
            return AccountOperationResult.CleanupIncomplete;
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            return await TryRollBackRebindAsync(
                secrets,
                configuration,
                CancellationToken.None).ConfigureAwait(false)
                ? AccountOperationResult.StorageFailure
                : AccountOperationResult.CleanupIncomplete;
        }
    }

    private static AccountOperationResult? RejectNonDelegatedRebind(AccountConfiguration configuration) =>
        configuration.AuthorizationKind is
            QuotaAuthorizationKind.UserSuppliedKey or QuotaAuthorizationKind.LocalCapture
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

    private async Task<bool> TryCompleteRebindCleanupAsync(
        AccountConfiguration updated,
        string oldBindingTarget)
    {
        if (!TryDeleteTarget(oldBindingTarget))
        {
            return false;
        }

        var remaining = AccountCleanupTargets.Remove(
            updated.PendingCleanupTargets,
            oldBindingTarget);
        if (remaining is not null)
        {
            foreach (var target in remaining)
            {
                if (!TryDeleteTarget(target))
                {
                    return false;
                }
            }
        }

        return await AccountBindingService
            .TrySaveAsync(
                _store,
                updated with { PendingCleanupTargets = null },
                CancellationToken.None)
            .ConfigureAwait(false);
    }

    private async Task<AccountConfiguration?> TryStoreRebindAsync(
        AccountConfiguration configuration,
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        AccountSecretSet secrets,
        CancellationToken cancellationToken)
    {
        var updated = AccountRebindConfigurationFactory.Create(
            configuration,
            request,
            enrollment,
            secrets,
            _binding.GetUtcNow());
        if (!await AccountBindingService.TrySaveAsync(_store, updated, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        secrets.Write(_binding);
        return updated;
    }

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

            return await TryRollBackRebindAsync(secrets, previous, cancellationToken).ConfigureAwait(false)
                ? AccountOperationResult.DeferredActivation
                : AccountOperationResult.CleanupIncomplete;
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            return await TryRollBackRebindAsync(secrets, previous, cancellationToken).ConfigureAwait(false)
                ? AccountOperationResult.StorageFailure
                : AccountOperationResult.CleanupIncomplete;
        }
    }

    private async Task<bool> TryRollBackRebindAsync(
        AccountSecretSet secrets,
        AccountConfiguration previous,
        CancellationToken cancellationToken)
    {
        if (!secrets.TryDeleteTargets(_binding, out _))
        {
            return false;
        }

        return await AccountBindingService.TrySaveAsync(_store, previous, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AccountOperationResult> RemoveAsync(
        AccountConfiguration configuration,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        try
        {
            if (_localState is { } localState &&
                !await localState.TryRemoveAsync(configuration).ConfigureAwait(false))
            {
                return AccountOperationResult.CleanupIncomplete;
            }

            if (!TryDeleteTarget(AccountKeyTarget.Create(
                    configuration.ProviderId,
                    configuration.AccountId,
                    configuration.BindingKeyId)))
            {
                return AccountOperationResult.CleanupIncomplete;
            }

            if (configuration.ProviderSecretKeyId is { } providerSecretKeyId &&
                providerSecretKeyId != Guid.Empty &&
                !TryDeleteTarget(AccountKeyTarget.CreateProviderSecret(
                    configuration.ProviderId,
                    configuration.AccountId,
                    providerSecretKeyId)))
            {
                return AccountOperationResult.CleanupIncomplete;
            }

            if (configuration.PendingCleanupTargets is { } pendingCleanupTargets)
            {
                foreach (var target in pendingCleanupTargets)
                {
                    if (!AccountKeyTarget.IsValidAccountTarget(
                        target,
                        configuration.ProviderId,
                        configuration.AccountId))
                    {
                        continue;
                    }

                    if (!TryDeleteTarget(target))
                    {
                        return AccountOperationResult.CleanupIncomplete;
                    }
                }
            }

            if (!await AccountBindingService.TrySaveAsync(_store, null, cancellationToken).ConfigureAwait(false))
            {
                return AccountOperationResult.CleanupIncomplete;
            }

            return AccountOperationResult.Success;
        }
        catch (OperationCanceledException exception)
        {
            if (!await AccountBindingService.TrySaveAsync(_store, null, CancellationToken.None).ConfigureAwait(false))
            {
                throw CleanupFailure("The account removal cleanup did not complete.", exception);
            }

            throw;
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            return AccountOperationResult.StorageFailure;
        }
    }

    private IAccountKeyStore KeyStore => _binding.KeyStore;
}
