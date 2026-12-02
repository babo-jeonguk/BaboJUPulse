using System.Security.Cryptography;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Accounts;

/// <summary>
/// Handles loading, enabling, disabling, alias changes, and removal for the local
/// account. These operations change local state only; activation starts a provider
/// refresh runtime, and a failed activation leaves the saved state disabled or
/// unchanged.
/// </summary>
public sealed class AccountSettingsService
{
    private readonly LocalAccountStore _store;
    private readonly AccountRuntime _runtime;
    private readonly AccountBindingService _binding;
    private readonly AccountBindingWorkflow _bindingWorkflow;
    private readonly Action<string> _showMessage;
    private readonly SemaphoreSlim _operationGate;

    public AccountSettingsService(
        LocalAccountStore store,
        AccountRuntime runtime,
        AccountBindingService binding,
        AccountBindingWorkflow bindingWorkflow,
        Action<string> showMessage,
        SemaphoreSlim operationGate)
    {
        _store = store;
        _runtime = runtime;
        _binding = binding;
        _bindingWorkflow = bindingWorkflow;
        _showMessage = showMessage;
        _operationGate = operationGate;
    }

    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var load = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
            if (load.Configuration is not { } configuration)
            {
                await _runtime.RemoveAsync().ConfigureAwait(false);
                if (load.RequiresReconfirmation)
                {
                    _showMessage("The saved account configuration is unreadable. Add the account again.");
                }

                return;
            }

            _runtime.SetLocalAccount(configuration);
            if (!configuration.Enabled)
            {
                _runtime.PublishDisabled();
                return;
            }

            var key = _binding.ReadKey(configuration);
            if (key is null || !AccountBindingService.IsValidKey(key))
            {
                if (key is not null)
                {
                    CryptographicOperations.ZeroMemory(key);
                }

                _runtime.PublishBindingFailure();
                _showMessage(FormatBindingFailureMessage(configuration));
                return;
            }

            try
            {
                var activation = await _runtime
                    .ActivateAsync(configuration, key, cancellationToken)
                    .ConfigureAwait(false);
                if (activation != QuotaActivationOutcome.Activated)
                {
                    _showMessage("A previous quota read is still finishing. Quota monitoring is deferred; try again after it completes.");
                }
            }
            catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
            {
                _runtime.PublishBindingFailure();
                _showMessage("The saved account could not be started. Rebind or remove the account.");
            }
            finally
            {
                CryptographicOperations.ZeroMemory(key);
            }
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            _runtime.PublishBindingFailure();
            _showMessage("The saved account could not be started. Rebind or remove the account.");
        }
        finally
        {
            _operationGate.Release();
        }
    }

    public async Task<AccountOperationResult> EnableAsync(CancellationToken cancellationToken)
    {
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (await ReconcileBeforeOperationAsync(cancellationToken).ConfigureAwait(false) is { } failure)
            {
                return failure;
            }

            if (_runtime.Configuration is not { } configuration)
            {
                return AccountOperationResult.ProviderFailure(new QuotaReadFailure(QuotaFailureKind.Unsupported));
            }

            var key = _binding.ReadKey(configuration);
            if (key is null || !AccountBindingService.IsValidKey(key))
            {
                if (key is not null)
                {
                    CryptographicOperations.ZeroMemory(key);
                }

                _runtime.PublishBindingFailure();
                return AccountOperationResult.LocalBindingFailure;
            }

            try
            {
                var updated = configuration with { Enabled = true };
                if (!await AccountBindingService.TrySaveAsync(_store, updated, cancellationToken).ConfigureAwait(false))
                {
                    return AccountOperationResult.StorageFailure;
                }

                try
                {
                    var activation = await _runtime
                        .ActivateAsync(updated, key, cancellationToken)
                        .ConfigureAwait(false);
                    if (activation != QuotaActivationOutcome.Activated)
                    {
                        _ = await AccountBindingService.TrySaveAsync(
                            _store,
                            configuration,
                            CancellationToken.None).ConfigureAwait(false);
                        return AccountOperationResult.DeferredActivation;
                    }
                }
                catch (OperationCanceledException)
                {
                    _ = await AccountBindingService.TrySaveAsync(
                        _store,
                        configuration,
                        CancellationToken.None).ConfigureAwait(false);
                    throw;
                }
                catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
                {
                    _ = await AccountBindingService.TrySaveAsync(
                        _store,
                        configuration,
                        CancellationToken.None).ConfigureAwait(false);
                    return AccountOperationResult.ProviderFailure(new QuotaReadFailure(QuotaFailureKind.Unsupported));
                }

                return AccountOperationResult.Success;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(key);
            }
        }
        finally
        {
            _operationGate.Release();
        }
    }

    public async Task<AccountOperationResult> DisableAsync(CancellationToken cancellationToken)
    {
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (await ReconcileBeforeOperationAsync(cancellationToken).ConfigureAwait(false) is { } failure)
            {
                return failure;
            }

            if (_runtime.Configuration is not { } configuration)
            {
                return AccountOperationResult.Success;
            }

            var updated = configuration with { Enabled = false };
            if (!await AccountBindingService.TrySaveAsync(_store, updated, cancellationToken).ConfigureAwait(false))
            {
                return AccountOperationResult.StorageFailure;
            }

            _ = await _runtime.StopAsync().ConfigureAwait(false);
            _runtime.UpdateConfiguration(updated);
            _runtime.PublishDisabled();
            return AccountOperationResult.Success;
        }
        finally
        {
            _operationGate.Release();
        }
    }

    public async Task<AccountOperationResult> UpdateAliasAsync(string alias, CancellationToken cancellationToken)
    {
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (await ReconcileBeforeOperationAsync(cancellationToken).ConfigureAwait(false) is { } failure)
            {
                return failure;
            }

            if (_runtime.Configuration is not { } configuration || _runtime.Account is not { } account)
            {
                return AccountOperationResult.ProviderFailure(new QuotaReadFailure(QuotaFailureKind.Unsupported));
            }

            QuotaAccount updatedAccount;
            try
            {
                updatedAccount = new QuotaAccount(account.AccountId, account.ProviderId, alias, account.AuthorizationKind);
            }
            catch (ArgumentException)
            {
                return AccountOperationResult.ProviderFailure(new QuotaReadFailure(QuotaFailureKind.Unsupported));
            }

            var updated = configuration with { Alias = updatedAccount.Alias };
            if (!await AccountBindingService.TrySaveAsync(_store, updated, cancellationToken).ConfigureAwait(false))
            {
                return AccountOperationResult.StorageFailure;
            }

            _runtime.UpdateConfiguration(updated);
            _runtime.UpdateAccount(updatedAccount);
            return AccountOperationResult.Success;
        }
        finally
        {
            _operationGate.Release();
        }
    }

    public async Task<AccountOperationResult> RemoveAsync(CancellationToken cancellationToken)
    {
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var load = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
            var outcome = await AccountRuntimeReconciliation
                .ReconcileAsync(load, _runtime, cancellationToken)
                .ConfigureAwait(false);
            if (outcome == AccountReconciliationOutcome.Unreadable)
            {
                return await RemoveUnreadableConfigurationAsync(cancellationToken).ConfigureAwait(false);
            }

            if (outcome == AccountReconciliationOutcome.Deferred)
            {
                return AccountOperationResult.DeferredActivation;
            }

            var configuration = load.Configuration ?? _runtime.Configuration;
            if (configuration is null)
            {
                await _runtime.RemoveAsync().ConfigureAwait(false);
                return AccountOperationResult.Success;
            }

            if (!await _runtime.PrepareForEnrollmentAsync(cancellationToken).ConfigureAwait(false))
            {
                return AccountOperationResult.DeferredActivation;
            }

            var result = await _bindingWorkflow.RemoveAsync(configuration, cancellationToken).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                _runtime.PublishDisabled();
                return result;
            }

            await _runtime.RemoveAsync().ConfigureAwait(false);
            return AccountOperationResult.Success;
        }
        finally
        {
            _operationGate.Release();
        }
    }

    /// <summary>
    /// An unreadable record cannot name its protected entries, so the best available
    /// recovery is to remove the known runtime account and delete the record itself.
    /// Explicit enrollment may then replace the unreadable record.
    /// </summary>
    private async Task<AccountOperationResult> RemoveUnreadableConfigurationAsync(
        CancellationToken cancellationToken)
    {
        if (_runtime.Configuration is { } configuration)
        {
            if (!await _runtime.PrepareForEnrollmentAsync(cancellationToken).ConfigureAwait(false))
            {
                return AccountOperationResult.DeferredActivation;
            }

            var result = await _bindingWorkflow.RemoveAsync(configuration, cancellationToken).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                _runtime.PublishDisabled();
                return result;
            }

            await _runtime.RemoveAsync().ConfigureAwait(false);
            return AccountOperationResult.Success;
        }

        if (!await AccountBindingService
            .TrySaveAsync(_store, null, cancellationToken)
            .ConfigureAwait(false))
        {
            return AccountOperationResult.StorageFailure;
        }

        await _runtime.RemoveAsync().ConfigureAwait(false);
        return AccountOperationResult.Success;
    }

    private async Task<AccountOperationResult?> ReconcileBeforeOperationAsync(
        CancellationToken cancellationToken)
    {
        var load = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        var outcome = await AccountRuntimeReconciliation
            .ReconcileAsync(load, _runtime, cancellationToken)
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
}
