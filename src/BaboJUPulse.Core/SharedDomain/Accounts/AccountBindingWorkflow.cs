using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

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
    private readonly AccountRebindTransaction _rebind;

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
        _rebind = new AccountRebindTransaction(store, binding, activation);
    }

    internal Task<LocalAccountLoadResult> LoadAsync(CancellationToken cancellationToken) =>
        _store.LoadAsync(cancellationToken);

    public Task<AccountOperationResult> BindNewAsync(
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        CancellationToken cancellationToken) =>
        BindNewCoreAsync(request, enrollment, providerSecretValue: null, accountId: null, cancellationToken);

    public Task<AccountOperationResult> BindNewAsync(
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        ReadOnlyMemory<byte> providerSecret,
        CancellationToken cancellationToken) =>
        BindNewCoreAsync(request, enrollment, providerSecret, accountId: null, cancellationToken);

    /// <summary>
    /// Binds a new Account with the exact local identity reserved by the caller. The
    /// enrollment workflow uses this so cleanup and recovery can name that record even
    /// when the Provider already has sibling Accounts.
    /// </summary>
    public Task<AccountOperationResult> BindNewAsync(
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        QuotaAccountId accountId,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(accountId.Value, Guid.Empty, nameof(accountId));
        return BindNewCoreAsync(
            request,
            enrollment,
            providerSecretValue: null,
            accountId,
            cancellationToken);
    }

    public Task<AccountOperationResult> BindNewAsync(
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        QuotaAccountId accountId,
        ReadOnlyMemory<byte> providerSecret,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(accountId.Value, Guid.Empty, nameof(accountId));
        return BindNewCoreAsync(request, enrollment, providerSecret, accountId, cancellationToken);
    }

    internal Task<AccountOperationResult> BindNewAsync(
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        QuotaAccountId accountId,
        AccountStoreDurableValidator durableValidator,
        AccountDurableCommit onDurableCommit,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(accountId.Value, Guid.Empty, nameof(accountId));
        ArgumentNullException.ThrowIfNull(durableValidator);
        ArgumentNullException.ThrowIfNull(onDurableCommit);
        return BindNewCoreAsync(
            request,
            enrollment,
            providerSecretValue: null,
            accountId,
            durableValidator,
            onDurableCommit,
            cancellationToken);
    }

    internal Task<AccountOperationResult> BindNewAsync(
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        QuotaAccountId accountId,
        ReadOnlyMemory<byte> providerSecret,
        AccountStoreDurableValidator durableValidator,
        AccountDurableCommit onDurableCommit,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(accountId.Value, Guid.Empty, nameof(accountId));
        ArgumentNullException.ThrowIfNull(durableValidator);
        ArgumentNullException.ThrowIfNull(onDurableCommit);
        return BindNewCoreAsync(
            request,
            enrollment,
            providerSecret,
            accountId,
            durableValidator,
            onDurableCommit,
            cancellationToken);
    }

    internal Task<AccountOperationResult> BindNewAsync(
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        QuotaAccountId accountId,
        AccountDurableCommit onDurableCommit,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(accountId.Value, Guid.Empty, nameof(accountId));
        ArgumentNullException.ThrowIfNull(onDurableCommit);
        return BindNewCoreAsync(
            request,
            enrollment,
            providerSecretValue: null,
            accountId,
            durableValidator: null,
            onDurableCommit,
            cancellationToken);
    }

    internal Task<AccountOperationResult> BindNewAsync(
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        QuotaAccountId accountId,
        ReadOnlyMemory<byte> providerSecret,
        AccountDurableCommit onDurableCommit,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(accountId.Value, Guid.Empty, nameof(accountId));
        ArgumentNullException.ThrowIfNull(onDurableCommit);
        return BindNewCoreAsync(
            request,
            enrollment,
            providerSecret,
            accountId,
            durableValidator: null,
            onDurableCommit,
            cancellationToken);
    }

    private async Task<AccountOperationResult> BindNewCoreAsync(
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        ReadOnlyMemory<byte>? providerSecretValue,
        QuotaAccountId? accountId,
        CancellationToken cancellationToken) =>
        await BindNewCoreAsync(
            request,
            enrollment,
            providerSecretValue,
            accountId,
            durableValidator: null,
            onDurableCommit: null,
            cancellationToken).ConfigureAwait(false);

    private async Task<AccountOperationResult> BindNewCoreAsync(
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        ReadOnlyMemory<byte>? providerSecretValue,
        QuotaAccountId? accountId,
        AccountStoreDurableValidator? durableValidator,
        AccountDurableCommit? onDurableCommit,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(enrollment);

        if (NeedsMissingProviderSecret(enrollment, providerSecretValue))
        {
            return AccountOperationResult.MissingProviderSecret();
        }

        var reservedAccountId = accountId ?? QuotaAccountId.New();
        using var secrets = AccountSecretSet.Create(
            enrollment.ProviderId,
            reservedAccountId,
            enrollment.BindingMaterial,
            providerSecretValue);
        return await BindNewTransactionAsync(
            request,
            enrollment,
            reservedAccountId,
            secrets,
            durableValidator,
            onDurableCommit,
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<AccountOperationResult> BindNewTransactionAsync(
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        QuotaAccountId accountId,
        AccountSecretSet secrets,
        AccountStoreDurableValidator? durableValidator,
        AccountDurableCommit? onDurableCommit,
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
                durableValidator,
                cancellationToken).ConfigureAwait(false);
            if (!stored.Result.IsSuccess)
            {
                return RejectNew(stored);
            }

            storedConfiguration = RequireStoredConfiguration(stored);
            await NotifyCommittedAsync(onDurableCommit).ConfigureAwait(false);
            localStateAttempted = true;
            return await CompleteBindNewAsync(
                enrollment,
                accountId,
                secrets,
                storedConfiguration,
                cancellationToken).ConfigureAwait(false);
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

    private static AccountConfiguration RequireStoredConfiguration(StoredAccount stored) =>
        stored.Configuration ??
        throw new InvalidOperationException(
            "A successful account store result must carry its configuration.");

    private static async Task NotifyCommittedAsync(AccountDurableCommit? onDurableCommit)
    {
        if (onDurableCommit is not null)
        {
            await onDurableCommit.NotifyAsync().ConfigureAwait(false);
        }
    }

    private async Task<AccountOperationResult> CompleteBindNewAsync(
        QuotaEnrollment enrollment,
        QuotaAccountId accountId,
        AccountSecretSet secrets,
        AccountConfiguration storedConfiguration,
        CancellationToken cancellationToken)
    {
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
            storedConfiguration,
            secrets,
            cancellationToken).ConfigureAwait(false) ??
            AccountOperationResult.SuccessFor(accountId);
    }

    private static AccountOperationResult RejectNew(StoredAccount stored) =>
        stored.Result.ToAccountOperationResult();

    private readonly record struct StoredAccount(
        AccountStoreResult Result,
        AccountConfiguration? Configuration);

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

    private async Task<StoredAccount> TryStoreNewAsync(
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        QuotaAccountId accountId,
        AccountSecretSet secrets,
        AccountStoreDurableValidator? durableValidator,
        CancellationToken cancellationToken)
    {
        var configuration = _binding.CreateConfiguration(
            request,
            enrollment,
            accountId,
            secrets.Binding,
            secrets.ProviderSecretKeyId);
        var result = await AccountBindingService
            .TryAddAsync(_store, configuration, durableValidator, cancellationToken)
            .ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            return new StoredAccount(result, configuration);
        }

        secrets.Write(_binding);
        return new StoredAccount(result, configuration);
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

    public Task<AccountOperationResult> RebindAsync(
        AccountConfiguration configuration,
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        CancellationToken cancellationToken) =>
        RebindCoreAsync(
            configuration,
            request,
            enrollment,
            durableValidator: null,
            rollbackValidator: null,
            cancellationToken);

    internal Task<AccountOperationResult> RebindAsync(
        AccountConfiguration configuration,
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        AccountStoreDurableValidator durableValidator,
        AccountStoreDurableValidator? rollbackValidator,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(durableValidator);
        return RebindCoreAsync(
            configuration,
            request,
            enrollment,
            durableValidator,
            rollbackValidator,
            cancellationToken);
    }

    private Task<AccountOperationResult> RebindCoreAsync(
        AccountConfiguration configuration,
        AccountEnrollmentRequest request,
        QuotaEnrollment enrollment,
        AccountStoreDurableValidator? durableValidator,
        AccountStoreDurableValidator? rollbackValidator,
        CancellationToken cancellationToken) =>
        _rebind.RebindAsync(
            configuration,
            request,
            enrollment,
            durableValidator,
            rollbackValidator,
            cancellationToken);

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

}
