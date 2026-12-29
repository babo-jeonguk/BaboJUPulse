using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>
/// The rebind transaction for a delegated-login Account. It owns the persisted update,
/// activation, rollback, and old-binding cleanup, but not the caller's lifecycle gate.
/// Keeping it separate from new-account binding keeps both modules within the repository
/// coupling threshold.
/// </summary>
internal sealed class AccountRebindTransaction
{
    private readonly LocalAccountStore _store;
    private readonly AccountBindingService _binding;
    private readonly IAccountActivation _activation;

    internal AccountRebindTransaction(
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

    internal async Task<AccountOperationResult> RebindAsync(
        AccountConfiguration configuration,
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        AccountStoreDurableValidator? durableValidator,
        AccountStoreDurableValidator? rollbackValidator,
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
            var stored = await TryStoreRebindAsync(
                configuration,
                request,
                enrollment,
                secrets,
                durableValidator,
                cancellationToken).ConfigureAwait(false);
            if (stored.Configuration is null)
            {
                return stored.Result.ToAccountOperationResult();
            }

            storedRebind = stored.Configuration;
            secrets.Write(_binding);

            var failure = await TryActivateRebindAsync(
                configuration,
                storedRebind,
                secrets,
                rollbackValidator,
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
                ? AccountOperationResult.SuccessFor(new QuotaAccountId(configuration.AccountId))
                : AccountOperationResult.CleanupIncomplete;
        }
        catch (OperationCanceledException exception)
        {
            if (!await TryRollBackRebindAsync(
                secrets,
                storedRebind,
                configuration,
                rollbackValidator,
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
                rollbackValidator,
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

    private async Task<StoredRebindAccount> TryStoreRebindAsync(
        AccountConfiguration configuration,
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        AccountSecretSet secrets,
        AccountStoreDurableValidator? durableValidator,
        CancellationToken cancellationToken)
    {
        var updated = AccountRebindConfigurationFactory.Create(
            configuration,
            request,
            enrollment,
            secrets,
            _binding.GetUtcNow());
        var saved = await AccountBindingService
            .TryUpdateAsync(_store, configuration, updated, durableValidator, cancellationToken)
            .ConfigureAwait(false);
        if (!saved.IsSuccess)
        {
            return new StoredRebindAccount(saved, null);
        }

        return new StoredRebindAccount(saved, updated);
    }


    private async Task<AccountOperationResult?> TryActivateRebindAsync(
        AccountConfiguration previous,
        AccountConfiguration updated,
        AccountSecretSet secrets,
        AccountStoreDurableValidator? rollbackValidator,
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
                rollbackValidator,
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
                rollbackValidator,
                CancellationToken.None).ConfigureAwait(false)
                ? AccountOperationResult.StorageFailure
                : AccountOperationResult.CleanupIncomplete;
        }
    }

    private async Task<bool> TryRollBackRebindAsync(
        AccountSecretSet secrets,
        AccountConfiguration? storedRebind,
        AccountConfiguration previous,
        AccountStoreDurableValidator? rollbackValidator,
        CancellationToken cancellationToken)
    {
        if (storedRebind is null)
        {
            return secrets.TryDeleteTargets(_binding, out _);
        }

        var rollbackRecord = previous with
        {
            PendingCleanupTargets = AccountCleanupTargets.Add(
                previous.PendingCleanupTargets,
                secrets.Binding.Target),
        };
        var saved = await AccountBindingService
            .TryUpdateAsync(
                _store,
                storedRebind,
                rollbackRecord,
                rollbackValidator,
                cancellationToken)
            .ConfigureAwait(false);
        if (!saved.IsSuccess)
        {
            if (saved.Outcome is
                AccountStoreOutcome.ContextConflict or
                AccountStoreOutcome.ContextRequired or
                AccountStoreOutcome.ContextUnavailable)
            {
                _ = await TryDisableRebindRecordAsync(storedRebind).ConfigureAwait(false);
            }

            return false;
        }

        if (!secrets.TryDeleteTargets(_binding, out _))
        {
            return false;
        }

        // The deleted target is now absent. Drop its retry reference; a failure here is
        // harmless because removal retries an already-absent target, but the record then
        // keeps a stale cleanup reference until that removal.
        _ = await AccountBindingService
            .TryUpdateAsync(_store, rollbackRecord, previous, CancellationToken.None)
            .ConfigureAwait(false);
        return true;
    }

    private async Task<bool> TryDisableRebindRecordAsync(AccountConfiguration storedRebind)
    {
        if (!storedRebind.Enabled)
        {
            return true;
        }

        var disabled = storedRebind with { Enabled = false };
        var saved = await AccountBindingService
            .TryUpdateAsync(_store, storedRebind, disabled, CancellationToken.None)
            .ConfigureAwait(false);
        return saved.IsSuccess;
    }


    private bool TryDeleteTarget(string target)
    {
        try
        {
            return _binding.KeyStore.Delete(target);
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

    private readonly record struct StoredRebindAccount(
        AccountStoreResult Result,
        AccountConfiguration? Configuration);
}
