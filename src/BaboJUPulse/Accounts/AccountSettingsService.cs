using System.Security.Cryptography;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Infrastructure;

namespace BaboJUPulse.Accounts;

/// <summary>
/// Handles loading, enabling, disabling, alias changes, and removal for the local
/// account. These operations change local state only; a provider read happens only when
/// an activation needs a new refresh runtime.
/// </summary>
internal sealed class AccountSettingsService
{
    private readonly LocalAccountStore _store;
    private readonly AccountRuntime _runtime;
    private readonly Action<string> _showMessage;
    private readonly SemaphoreSlim _operationGate;

    internal AccountSettingsService(
        LocalAccountStore store,
        AccountRuntime runtime,
        Action<string> showMessage,
        SemaphoreSlim operationGate)
    {
        _store = store;
        _runtime = runtime;
        _showMessage = showMessage;
        _operationGate = operationGate;
    }

    internal async Task LoadAsync(CancellationToken cancellationToken)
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

            var key = AccountBindingFactory.ReadKey(configuration);
            if (key is null)
            {
                _runtime.PublishBindingFailure();
                _showMessage("The protected account binding key is missing. Rebind or remove the account.");
                return;
            }

            try
            {
                await _runtime.ActivateAsync(configuration, key).ConfigureAwait(false);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(key);
            }
        }
        catch (Exception exception) when (AccountBindingFactory.IsExpectedLocalFailure(exception))
        {
            _runtime.PublishBindingFailure();
            _showMessage("The saved account could not be started. Rebind or remove the account.");
        }
        finally
        {
            _operationGate.Release();
        }
    }

    internal async Task<AccountOperationResult> EnableAsync(CancellationToken cancellationToken)
    {
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_runtime.Configuration is not { } configuration)
            {
                return AccountOperationResult.ProviderFailure(new QuotaReadFailure(QuotaFailureKind.Unsupported));
            }

            var key = AccountBindingFactory.ReadKey(configuration);
            if (key is null)
            {
                _runtime.PublishBindingFailure();
                return AccountOperationResult.ProviderFailure(new QuotaReadFailure(QuotaFailureKind.AccountMismatch));
            }

            try
            {
                var updated = configuration with { Enabled = true };
                if (!await AccountBindingFactory.TrySaveAsync(_store, updated, cancellationToken).ConfigureAwait(false))
                {
                    return AccountOperationResult.StorageFailure;
                }

                await _runtime.ActivateAsync(updated, key).ConfigureAwait(false);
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

    internal async Task<AccountOperationResult> DisableAsync(CancellationToken cancellationToken)
    {
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_runtime.Configuration is not { } configuration)
            {
                return AccountOperationResult.Success;
            }

            var updated = configuration with { Enabled = false };
            if (!await AccountBindingFactory.TrySaveAsync(_store, updated, cancellationToken).ConfigureAwait(false))
            {
                return AccountOperationResult.StorageFailure;
            }

            _ = await _runtime.StopAsync().ConfigureAwait(false);
            _runtime.PublishDisabled();
            return AccountOperationResult.Success;
        }
        finally
        {
            _operationGate.Release();
        }
    }

    internal async Task<AccountOperationResult> UpdateAliasAsync(string alias, CancellationToken cancellationToken)
    {
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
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
            if (!await AccountBindingFactory.TrySaveAsync(_store, updated, cancellationToken).ConfigureAwait(false))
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

    internal async Task<AccountOperationResult> RemoveAsync(CancellationToken cancellationToken)
    {
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_runtime.Configuration is not { } configuration)
            {
                await _runtime.RemoveAsync().ConfigureAwait(false);
                return AccountOperationResult.Success;
            }

            var target = WindowsCredentialStore.CreateTargetName(configuration.AccountId, configuration.BindingKeyId);
            try
            {
                WindowsCredentialStore.Delete(target);
                await _store.SaveAsync(null, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (AccountBindingFactory.IsExpectedLocalFailure(exception))
            {
                return AccountOperationResult.StorageFailure;
            }

            await _runtime.RemoveAsync().ConfigureAwait(false);
            return AccountOperationResult.Success;
        }
        finally
        {
            _operationGate.Release();
        }
    }
}
