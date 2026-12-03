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
        return await BindNewTransactionAsync(
            request,
            enrollment,
            accountId,
            secrets,
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<AccountOperationResult> BindNewTransactionAsync(
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        QuotaAccountId accountId,
        AccountSecretSet secrets,
        CancellationToken cancellationToken)
    {
        var localStateAttempted = false;
        AccountConfiguration? storedConfiguration = null;
        try
        {
            var stored = await TryStoreNewAsync(
                request,
                enrollment,
                accountId,
                secrets,
                cancellationToken).ConfigureAwait(false);
            if (!stored.Result.IsSuccess)
            {
                return RejectNew(stored);
            }

            storedConfiguration = stored.Configuration;
            localStateAttempted = true;
            if (!await TryCreateLocalStateAsync(enrollment, cancellationToken).ConfigureAwait(false))
            {
                return await TryDeleteFailedNewAsync(
                    accountId.Value,
                    secrets,
                    enrollment,
                    removeLocalState: true,
                    expected: storedConfiguration).ConfigureAwait(false)
                    ? AccountOperationResult.StorageFailure
                    : AccountOperationResult.CleanupIncomplete;
            }

            return await TryActivateNewAsync(
                stored.Configuration,
                secrets,
                cancellationToken).ConfigureAwait(false) ??
                AccountOperationResult.Success;
        }
        catch (OperationCanceledException exception)
        {
            if (!await TryDeleteFailedNewAsync(
                accountId.Value,
                secrets,
                enrollment,
                localStateAttempted,
                expected: storedConfiguration).ConfigureAwait(false))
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
                accountId.Value,
                secrets,
                enrollment,
                localStateAttempted,
                expected: storedConfiguration).ConfigureAwait(false)
                ? AccountOperationResult.StorageFailure
                : AccountOperationResult.CleanupIncomplete;
        }
    }

    private static AccountOperationResult RejectNew(StoredNewAccount stored) =>
        stored.Result.Outcome is AccountStoreOutcome.DuplicateProvider or AccountStoreOutcome.LimitReached
            ? AccountOperationResult.ProviderFailure(new QuotaReadFailure(QuotaFailureKind.Unsupported))
            : AccountOperationResult.StorageFailure;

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

    private async Task<StoredNewAccount> TryStoreNewAsync(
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
        var result = await AccountBindingService
            .TryAddAsync(_store, configuration, cancellationToken)
            .ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            return new StoredNewAccount(result, configuration);
        }

        secrets.Write(_binding);
        return new StoredNewAccount(result, configuration);
    }

    private readonly record struct StoredNewAccount(
        AccountStoreResult Result,
        AccountConfiguration Configuration);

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
        Guid accountId,
        AccountSecretSet secrets,
        QuotaEnrollment enrollment,
        bool removeLocalState,
        AccountConfiguration? expected)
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

        var removed = expected is null
            ? await AccountBindingService
                .TryRemoveAsync(_store, accountId, CancellationToken.None)
                .ConfigureAwait(false)
            : await AccountBindingService
                .TryRemoveAsync(_store, expected, CancellationToken.None)
                .ConfigureAwait(false);
        return removed.IsSuccess;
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

        var removed = await AccountBindingService
            .TryRemoveAsync(_store, configuration, CancellationToken.None)
            .ConfigureAwait(false);
        return removed.IsSuccess;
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
        AccountConfiguration? storedRebind = null;
        try
        {
            storedRebind = await TryStoreRebindAsync(
                configuration,
                request,
                enrollment,
                secrets,
                cancellationToken).ConfigureAwait(false);
            if (storedRebind is null)
            {
                return AccountOperationResult.StorageFailure;
            }

            var failure = await TryActivateRebindAsync(
                configuration,
                storedRebind,
                secrets,
                cancellationToken).ConfigureAwait(false);
            if (failure is not null)
            {
                return failure;
            }

            return await TryCompleteRebindCleanupAsync(
                storedRebind,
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
                storedRebind,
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
                storedRebind,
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

        var saved = await AccountBindingService
            .TryUpdateAsync(
                _store,
                updated,
                updated with { PendingCleanupTargets = null },
                CancellationToken.None)
            .ConfigureAwait(false);
        return saved.IsSuccess;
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
        var saved = await AccountBindingService
            .TryUpdateAsync(_store, configuration, updated, cancellationToken)
            .ConfigureAwait(false);
        if (!saved.IsSuccess)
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

            return await TryRollBackRebindAsync(
                secrets,
                updated,
                previous,
                CancellationToken.None).ConfigureAwait(false)
                ? AccountOperationResult.DeferredActivation
                : AccountOperationResult.CleanupIncomplete;
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            return await TryRollBackRebindAsync(
                secrets,
                updated,
                previous,
                CancellationToken.None).ConfigureAwait(false)
                ? AccountOperationResult.StorageFailure
                : AccountOperationResult.CleanupIncomplete;
        }
    }

    private async Task<bool> TryRollBackRebindAsync(
        AccountSecretSet secrets,
        AccountConfiguration? storedRebind,
        AccountConfiguration previous,
        CancellationToken cancellationToken)
    {
        if (!secrets.TryDeleteTargets(_binding, out _))
        {
            return false;
        }

        if (storedRebind is null)
        {
            return true;
        }

        var saved = await AccountBindingService
            .TryUpdateAsync(_store, storedRebind, previous, cancellationToken)
            .ConfigureAwait(false);
        return saved.IsSuccess;
    }

    public async Task<AccountOperationResult> RemoveAsync(
        AccountConfiguration configuration,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var cleanupVerified = false;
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

            cleanupVerified = true;
            var removed = await AccountBindingService
                .TryRemoveAsync(_store, configuration, cancellationToken)
                .ConfigureAwait(false);
            if (!removed.IsSuccess)
            {
                return AccountOperationResult.CleanupIncomplete;
            }

            return AccountOperationResult.Success;
        }
        catch (OperationCanceledException exception)
        {
            if (!cleanupVerified)
            {
                // The durable record still names the unfinished cleanup targets. Keep it
                // recoverable even when the caller's token was already canceled.
                throw CleanupFailure("The account removal cleanup did not complete.", exception);
            }

            // Cleanup was already verified. Commit the durable removal without the
            // canceled token, but do not claim success for a canceled operation.
            var removed = await AccountBindingService
                .TryRemoveAsync(_store, configuration, CancellationToken.None)
                .ConfigureAwait(false);
            if (!removed.IsSuccess)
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
