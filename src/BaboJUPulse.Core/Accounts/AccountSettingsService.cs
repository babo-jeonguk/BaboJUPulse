using System.Security.Cryptography;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Accounts;

/// <summary>
/// Loads and changes local state for one explicit **QuotaAccountId**. Operations on
/// different Accounts use independent runtime gates; only the short collection write is
/// serialized. A failed activation leaves the saved state disabled or unchanged.
/// </summary>
public sealed class AccountSettingsService
{
    private readonly LocalAccountStore _store;
    private readonly AccountRuntimeSet _runtimes;
    private readonly AccountBindingService _binding;
    private readonly AccountBindingWorkflow _bindingWorkflow;
    private readonly Func<AccountConfiguration, IReadOnlyList<AccountConfiguration>, AccountOperationResult?>?
        _validateActivationContext;
    private readonly Action<string> _showMessage;

    public AccountSettingsService(
        LocalAccountStore store,
        AccountRuntimeSet runtimes,
        AccountBindingService binding,
        AccountBindingWorkflow bindingWorkflow,
        Action<string> showMessage,
        QuotaProviderCompositionResolver? compositions = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(runtimes);
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(bindingWorkflow);
        ArgumentNullException.ThrowIfNull(showMessage);

        _store = store;
        _runtimes = runtimes;
        _binding = binding;
        _bindingWorkflow = bindingWorkflow;
        _showMessage = showMessage;
        _validateActivationContext = AccountActivationContextGuard.CreateValidator(compositions);
    }

    /// <summary>
    /// Activates every valid enabled record independently. One unreadable record makes
    /// the collection read-only before any record is adopted. A failed account does not
    /// prevent another account from loading.
    /// </summary>
    public async Task<LocalAccountLoadResult> LoadAsync(CancellationToken cancellationToken)
    {
        using var operation = _runtimes.TryBeginOperation();
        if (operation is null)
        {
            return LocalAccountLoadResult.Missing;
        }

        var load = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (load.IsReadOnly)
        {
            if (load.EnvelopeUnreadable)
            {
                _showMessage("The saved account collection is unreadable. Quota monitoring is paused.");
            }
            else
            {
                _showMessage("The saved account collection needs recovery. Quota monitoring is paused; no account was changed. Exit BaboJUPulse and follow the account recovery guide in the README.");
            }

            return load;
        }

        var failures = 0;
        var contextFailures = 0;
        foreach (var configuration in load.Accounts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var outcome = await TryLoadAccountAsync(configuration, load.Accounts, cancellationToken)
                .ConfigureAwait(false);
            if (!outcome.Succeeded)
            {
                failures++;
            }

            if (outcome.IsContextFailure)
            {
                contextFailures++;
            }
        }

        if (failures > 0 && contextFailures == 0)
        {
            _showMessage("One or more saved accounts could not be started. Rebind or remove the affected account.");
        }

        return load;
    }

    private async Task<(bool Succeeded, bool IsContextFailure)> TryLoadAccountAsync(
        AccountConfiguration configuration,
        IReadOnlyList<AccountConfiguration> accounts,
        CancellationToken cancellationToken)
    {
        var accountId = new QuotaAccountId(configuration.AccountId);
        if (!_runtimes.TryGet(accountId, out var runtime))
        {
            runtime = _runtimes.GetOrCreate(configuration);
            runtime.SetLocalAccount(configuration);
        }

        if (!configuration.Enabled)
        {
            runtime.PublishDisabled();
            return (true, false);
        }

        if (ValidateActivationContext(configuration, accounts) is { } contextFailure)
        {
            runtime.PublishContextFailure();
            _showMessage(AccountActivationContextGuard.FormatMessage(contextFailure.Failure));
            return (false, true);
        }

        var key = _binding.ReadKey(configuration);
        if (key is null || !AccountBindingService.IsValidKey(key))
        {
            if (key is not null)
            {
                CryptographicOperations.ZeroMemory(key);
            }

            runtime.PublishBindingFailure();
            _showMessage(FormatBindingFailureMessage(configuration));
            return (false, false);
        }

        try
        {
            var activation = await runtime
                .ActivateAsync(configuration, key, cancellationToken)
                .ConfigureAwait(false);
            if (activation != QuotaActivationOutcome.Activated)
            {
                _showMessage("A previous quota read is still finishing. Quota monitoring is deferred; try again after it completes.");
                return (false, false);
            }

            return (true, false);
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            runtime.PublishBindingFailure();
            return (false, false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>
    /// Single-record compatibility seam used by the existing account lifecycle tests.
    /// Production callers always name an explicit <see cref="QuotaAccountId"/>.
    /// </summary>
    internal async Task<AccountOperationResult> EnableAsync(CancellationToken cancellationToken) =>
        await WithSingleAccountAsync(
            accountId => EnableAsync(accountId, cancellationToken)).ConfigureAwait(false);

    internal async Task<AccountOperationResult> DisableAsync(CancellationToken cancellationToken) =>
        await WithSingleAccountAsync(
            accountId => DisableAsync(accountId, cancellationToken)).ConfigureAwait(false);

    internal async Task<AccountOperationResult> UpdateAliasAsync(
        string alias,
        CancellationToken cancellationToken) =>
        await WithSingleAccountAsync(
            accountId => UpdateAliasAsync(accountId, alias, cancellationToken)).ConfigureAwait(false);

    internal async Task<AccountOperationResult> RemoveAsync(CancellationToken cancellationToken) =>
        await WithSingleAccountAsync(
            accountId => RemoveAsync(accountId, cancellationToken)).ConfigureAwait(false);

    private async Task<AccountOperationResult> WithSingleAccountAsync(
        Func<QuotaAccountId, Task<AccountOperationResult>> operation)
    {
        var load = await _store.LoadAsync(CancellationToken.None).ConfigureAwait(false);
        if (load.IsReadOnly)
        {
            return AccountOperationResult.StorageFailure;
        }

        if (load.Accounts.Count != 1)
        {
            return AccountOperationResult.UnsupportedProvider();
        }

        return await operation(new QuotaAccountId(load.Accounts[0].AccountId)).ConfigureAwait(false);
    }

    public async Task<AccountOperationResult> EnableAsync(
        QuotaAccountId accountId,
        CancellationToken cancellationToken)
    {
        using var operation = _runtimes.TryBeginOperation();
        if (operation is null)
        {
            return AccountOperationResult.StorageFailure;
        }

        var runtime = await FindRuntimeAsync(accountId, cancellationToken).ConfigureAwait(false);
        if (runtime is null)
        {
            return AccountOperationResult.UnsupportedProvider();
        }

        var gate = _runtimes.GetLifecycleGate(accountId);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (await ReconcileBeforeOperationAsync(accountId, runtime, cancellationToken).ConfigureAwait(false)
                is { } failure)
            {
                return failure;
            }

            if (runtime.Configuration is not { } configuration)
            {
                return AccountOperationResult.UnsupportedProvider();
            }

            if (await ValidateContextBeforeEnableAsync(accountId, runtime, cancellationToken)
                .ConfigureAwait(false) is { } contextFailure)
            {
                return contextFailure;
            }

            var key = _binding.ReadKey(configuration);
            if (key is null || !AccountBindingService.IsValidKey(key))
            {
                if (key is not null)
                {
                    CryptographicOperations.ZeroMemory(key);
                }

                runtime.PublishBindingFailure();
                return AccountOperationResult.LocalBindingFailure;
            }

            try
            {
                return await EnableAccountAsync(runtime, configuration, key, cancellationToken)
                    .ConfigureAwait(false);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(key);
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<AccountOperationResult?> ValidateContextBeforeEnableAsync(
        QuotaAccountId accountId,
        AccountRuntime runtime,
        CancellationToken cancellationToken)
    {
        var load = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (load.IsReadOnly)
        {
            return AccountOperationResult.StorageFailure;
        }

        var persisted = load.Accounts.FirstOrDefault(
            account => account.AccountId == accountId.Value);
        if (persisted is null)
        {
            return null;
        }

        var contextFailure = ValidateActivationContext(persisted, load.Accounts);
        if (contextFailure is null)
        {
            return null;
        }

        runtime.PublishContextFailure();
        return contextFailure;
    }

    private async Task<AccountOperationResult> EnableAccountAsync(
        AccountRuntime runtime,
        AccountConfiguration configuration,
        byte[] key,
        CancellationToken cancellationToken)
    {
        var updated = configuration with { Enabled = true };
        var saved = await AccountBindingService
            .TryUpdateAsync(_store, updated, cancellationToken)
            .ConfigureAwait(false);
        if (!saved.IsSuccess)
        {
            return AccountOperationResult.StorageFailure;
        }

        try
        {
            var activation = await runtime
                .ActivateAsync(updated, key, cancellationToken)
                .ConfigureAwait(false);
            if (activation != QuotaActivationOutcome.Activated)
            {
                return await RollBackEnableAsync(configuration, AccountOperationResult.DeferredActivation)
                    .ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            _ = await AccountBindingService
                .TryUpdateAsync(_store, configuration, CancellationToken.None)
                .ConfigureAwait(false);
            throw;
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            return await RollBackEnableAsync(
                configuration,
                AccountOperationResult.UnsupportedProvider())
                .ConfigureAwait(false);
        }

        return AccountOperationResult.Success;
    }

    private async Task<AccountOperationResult> RollBackEnableAsync(
        AccountConfiguration previous,
        AccountOperationResult result)
    {
        _ = await AccountBindingService
            .TryUpdateAsync(_store, previous, CancellationToken.None)
            .ConfigureAwait(false);
        return result;
    }

    public async Task<AccountOperationResult> DisableAsync(
        QuotaAccountId accountId,
        CancellationToken cancellationToken)
    {
        using var operation = _runtimes.TryBeginOperation();
        if (operation is null)
        {
            return AccountOperationResult.StorageFailure;
        }

        var runtime = await FindRuntimeAsync(accountId, cancellationToken).ConfigureAwait(false);
        if (runtime is null)
        {
            return AccountOperationResult.Success;
        }

        var gate = _runtimes.GetLifecycleGate(accountId);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (await ReconcileBeforeOperationAsync(accountId, runtime, cancellationToken).ConfigureAwait(false)
                is { } failure)
            {
                return failure;
            }

            if (runtime.Configuration is not { } configuration)
            {
                return AccountOperationResult.Success;
            }

            var updated = configuration with { Enabled = false };
            var saved = await AccountBindingService
                .TryUpdateAsync(_store, updated, cancellationToken)
                .ConfigureAwait(false);
            if (!saved.IsSuccess)
            {
                return AccountOperationResult.StorageFailure;
            }

            _ = await runtime.StopAsync().ConfigureAwait(false);
            runtime.UpdateConfiguration(updated);
            runtime.PublishDisabled();
            return AccountOperationResult.Success;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<AccountOperationResult> UpdateAliasAsync(
        QuotaAccountId accountId,
        string alias,
        CancellationToken cancellationToken)
    {
        using var operation = _runtimes.TryBeginOperation();
        if (operation is null)
        {
            return AccountOperationResult.StorageFailure;
        }

        var runtime = await FindRuntimeAsync(accountId, cancellationToken).ConfigureAwait(false);
        if (runtime is null)
        {
            return AccountOperationResult.UnsupportedProvider();
        }

        var gate = _runtimes.GetLifecycleGate(accountId);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (await ReconcileBeforeOperationAsync(accountId, runtime, cancellationToken).ConfigureAwait(false)
                is { } failure)
            {
                return failure;
            }

            if (runtime.Configuration is not { } configuration || runtime.Account is not { } account)
            {
                return AccountOperationResult.UnsupportedProvider();
            }

            return await UpdateAliasCoreAsync(runtime, configuration, account, alias, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<AccountOperationResult> UpdateAliasCoreAsync(
        AccountRuntime runtime,
        AccountConfiguration configuration,
        QuotaAccount account,
        string alias,
        CancellationToken cancellationToken)
    {
        QuotaAccount updatedAccount;
        try
        {
            updatedAccount = new QuotaAccount(account.AccountId, account.ProviderId, alias, account.AuthorizationKind);
        }
        catch (ArgumentException)
        {
            return AccountOperationResult.UnsupportedProvider();
        }

        var updated = configuration with { Alias = updatedAccount.Alias };
        var saved = await AccountBindingService
            .TryUpdateAsync(_store, updated, cancellationToken)
            .ConfigureAwait(false);
        if (!saved.IsSuccess)
        {
            return AccountOperationResult.StorageFailure;
        }

        runtime.UpdateConfiguration(updated);
        runtime.UpdateAccount(updatedAccount);
        return AccountOperationResult.Success;
    }

    public async Task<AccountOperationResult> RemoveAsync(
        QuotaAccountId accountId,
        CancellationToken cancellationToken)
    {
        using var operation = _runtimes.TryBeginOperation();
        if (operation is null)
        {
            return AccountOperationResult.StorageFailure;
        }

        var (runtime, readOnly) = await EnsureRuntimeForRemovalAsync(accountId, cancellationToken)
            .ConfigureAwait(false);
        if (readOnly)
        {
            return AccountOperationResult.StorageFailure;
        }

        if (runtime is null)
        {
            _ = await _runtimes.RemoveAsync(accountId).ConfigureAwait(false);
            return AccountOperationResult.Success;
        }

        var gate = _runtimes.GetLifecycleGate(accountId);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await RemoveUnderGateAsync(accountId, runtime, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<AccountOperationResult> RemoveUnderGateAsync(
        QuotaAccountId accountId,
        AccountRuntime runtime,
        CancellationToken cancellationToken)
    {
        var load = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (load.IsReadOnly)
        {
            return AccountOperationResult.StorageFailure;
        }

        var configuration = load.Accounts.FirstOrDefault(
            account => account.AccountId == accountId.Value);
        if (configuration is null)
        {
            _ = await _runtimes.RemoveAsync(accountId).ConfigureAwait(false);
            return AccountOperationResult.Success;
        }

        var outcome = await AccountRuntimeReconciliation
            .ReconcileAsync(load, accountId, runtime, cancellationToken)
            .ConfigureAwait(false);
        if (outcome is AccountReconciliationOutcome.Unreadable)
        {
            return AccountOperationResult.StorageFailure;
        }

        if (outcome is AccountReconciliationOutcome.Deferred)
        {
            return AccountOperationResult.DeferredActivation;
        }

        if (runtime.Configuration is not { } current ||
            !await runtime.PrepareForEnrollmentAsync(cancellationToken).ConfigureAwait(false))
        {
            return AccountOperationResult.DeferredActivation;
        }

        var result = await _bindingWorkflow
            .RemoveAsync(current, cancellationToken)
            .ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            runtime.PublishDisabled();
            return result;
        }

        _ = await _runtimes.RemoveAsync(accountId).ConfigureAwait(false);
        return AccountOperationResult.Success;
    }

    private async Task<(AccountRuntime? Runtime, bool IsReadOnly)> EnsureRuntimeForRemovalAsync(
        QuotaAccountId accountId,
        CancellationToken cancellationToken)
    {
        if (_runtimes.TryGet(accountId, out var runtime))
        {
            return (runtime, false);
        }

        var load = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (load.IsReadOnly)
        {
            return (null, true);
        }

        var configuration = load.Accounts.FirstOrDefault(
            account => account.AccountId == accountId.Value);
        if (configuration is null)
        {
            return (null, false);
        }

        runtime = _runtimes.GetOrCreate(configuration);
        runtime.SetLocalAccount(configuration);
        runtime.PublishDisabled();
        return (runtime, false);
    }

    private async Task<AccountRuntime?> FindRuntimeAsync(
        QuotaAccountId accountId,
        CancellationToken cancellationToken)
    {
        if (_runtimes.TryGet(accountId, out var runtime))
        {
            return runtime;
        }

        var load = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (load.IsReadOnly)
        {
            return null;
        }

        var configuration = load.Accounts.FirstOrDefault(account => account.AccountId == accountId.Value);
        if (configuration is null)
        {
            return null;
        }

        runtime = _runtimes.GetOrCreate(configuration);
        runtime.SetLocalAccount(configuration);
        runtime.PublishDisabled();
        return runtime;
    }

    private async Task<AccountOperationResult?> ReconcileBeforeOperationAsync(
        QuotaAccountId accountId,
        AccountRuntime runtime,
        CancellationToken cancellationToken)
    {
        var load = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        var outcome = await AccountRuntimeReconciliation
            .ReconcileAsync(load, accountId, runtime, cancellationToken)
            .ConfigureAwait(false);
        return outcome switch
        {
            AccountReconciliationOutcome.Unreadable => AccountOperationResult.StorageFailure,
            AccountReconciliationOutcome.Deferred => AccountOperationResult.DeferredActivation,
            _ => null,
        };
    }

    private static string FormatBindingFailureMessage(AccountConfiguration configuration) =>
        configuration.AuthorizationKind == QuotaAuthorizationKind.UserSuppliedKey
            ? "The protected provider key is missing or invalid. Replace the key or remove the account."
            : "The protected account binding key is missing or invalid. Rebind or remove the account.";

    private AccountOperationResult? ValidateActivationContext(
        AccountConfiguration configuration,
        IReadOnlyList<AccountConfiguration> accounts) =>
        _validateActivationContext?.Invoke(configuration, accounts);
}
