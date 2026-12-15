using System.Security.Cryptography;
using System.Windows;
using BaboJUPulse.Accounts;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.Antigravity;
using BaboJUPulse.Core.Quotas.ClaudeCode;
using BaboJUPulse.Core.Quotas.Codex;
using BaboJUPulse.Core.Quotas.OpenCodeGo;

namespace BaboJUPulse.Tray;

/// <summary>
/// Provider-specific local enrollment dialogs. The shared controller forwards user
/// intent here; the flow returns only the provider-independent account request and
/// keeps a provider secret out of fields, logs, and persisted settings.
/// </summary>
internal sealed class ProviderEnrollmentFlow
{
    private readonly AccountManager _accountManager;
    private readonly Window _owner;
    private readonly Func<Func<Task<AccountOperationResult>>, Task> _runOperation;
    private readonly Action<string> _showMessage;
    private readonly Action<Window> _attachDialogTheme;

    internal ProviderEnrollmentFlow(
        AccountManager accountManager,
        Window owner,
        Func<Func<Task<AccountOperationResult>>, Task> runOperation,
        Action<string> showMessage,
        Action<Window> attachDialogTheme)
    {
        ArgumentNullException.ThrowIfNull(accountManager);
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(runOperation);
        ArgumentNullException.ThrowIfNull(showMessage);
        ArgumentNullException.ThrowIfNull(attachDialogTheme);

        _accountManager = accountManager;
        _owner = owner;
        _runOperation = runOperation;
        _showMessage = showMessage;
        _attachDialogTheme = attachDialogTheme;
    }

    internal async Task EnrollAsync(ProviderId providerId, CancellationToken cancellationToken)
    {
        if (providerId == AntigravityQuotaProvider.AntigravityProviderId)
        {
            await EnrollAntigravityAsync(providerId, cancellationToken).ConfigureAwait(true);
            return;
        }

        if (providerId == ClaudeCodeQuotaProvider.ClaudeCodeProviderId)
        {
            await EnrollClaudeCodeAsync(providerId, cancellationToken).ConfigureAwait(true);
            return;
        }

        if (providerId == CodexQuotaProvider.CodexProviderId)
        {
            await EnrollCodexAsync(providerId, cancellationToken).ConfigureAwait(true);
            return;
        }

        if (providerId == OpenCodeGoProvider.ProviderId)
        {
            await EnrollOpenCodeGoAsync(providerId, cancellationToken).ConfigureAwait(true);
        }
    }

    internal async Task RebindAsync(
        QuotaAccountId accountId,
        AccountConfiguration configuration,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var dialog = new CodexAccountDialog(isRebind: true)
        {
            Owner = _owner,
        };
        dialog.Prefill(
            CodexAccountEnrollmentRequests.GetExecutablePath(configuration) ?? string.Empty,
            CodexAccountEnrollmentRequests.GetCodexHome(configuration),
            configuration.Alias);
        _attachDialogTheme(dialog);
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        await _runOperation(() => _accountManager.RebindAsync(
            accountId,
            CodexAccountEnrollmentRequests.FromConfiguration(configuration),
            cancellationToken)).ConfigureAwait(true);
    }

    internal async Task ReplaceKeyAsync(
        QuotaAccountId accountId,
        AccountConfiguration configuration,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (configuration.AuthorizationKind != QuotaAuthorizationKind.UserSuppliedKey)
        {
            return;
        }

        if (System.Windows.MessageBox.Show(
            _owner,
            "Replace this key? BaboJUPulse removes the current account, its protected key, and its saved observations, then asks for a new key and creates a new local account. To revoke the old provider-side key, delete or revoke it in OpenCode Console; BaboJUPulse never performs that action.",
            "BaboJUPulse",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        AccountOperationResult removed;
        try
        {
            removed = await _accountManager.RemoveAsync(accountId, cancellationToken).ConfigureAwait(true);
        }
        catch (AccountCleanupException)
        {
            removed = AccountOperationResult.CleanupIncomplete;
        }

        if (!removed.IsSuccess)
        {
            await _runOperation(() => Task.FromResult(removed)).ConfigureAwait(true);
            return;
        }

        await EnrollAsync(new ProviderId(configuration.ProviderId), cancellationToken).ConfigureAwait(true);
    }

    private async Task EnrollAntigravityAsync(
        ProviderId providerId,
        CancellationToken cancellationToken)
    {
        var dialog = new AntigravityAccountDialog
        {
            Owner = _owner,
        };
        _attachDialogTheme(dialog);
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        AccountOperationResult result;
        try
        {
            result = await _accountManager.EnrollAsync(
                providerId,
                AntigravityAccountEnrollmentRequests.Create(
                    dialog.Alias,
                    dialog.ExecutablePath,
                    consentGranted: true),
                cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (AccountCleanupException)
        {
            result = AccountOperationResult.CleanupIncomplete;
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            result = AccountOperationResult.StorageFailure;
        }

        if (!result.IsSuccess)
        {
            await _runOperation(() => Task.FromResult(result)).ConfigureAwait(true);
            return;
        }

        if (result.AccountId is { } accountId)
        {
            ShowAntigravityEnrollmentMessage(accountId);
        }
    }

    private void ShowAntigravityEnrollmentMessage(QuotaAccountId accountId)
    {
        if (_accountManager.GetConfiguration(accountId) is not { } configuration)
        {
            return;
        }

        System.Windows.MessageBox.Show(
            _owner,
            AntigravityAccountEnrollmentRequests.CreateEnrollmentMessage(configuration),
            "BaboJUPulse",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private async Task EnrollClaudeCodeAsync(ProviderId providerId, CancellationToken cancellationToken)
    {
        var dialog = new ClaudeCodeAccountDialog
        {
            Owner = _owner,
        };
        _attachDialogTheme(dialog);
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        AccountOperationResult result;
        try
        {
            result = await EnrollClaudeCodeCoreAsync(
                providerId,
                dialog.Alias,
                dialog.ConfigDirectory,
                cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (!result.IsSuccess)
        {
            await _runOperation(() => Task.FromResult(result)).ConfigureAwait(true);
            return;
        }

        if (result.AccountId is { } accountId)
        {
            ShowClaudeCodeInstallation(accountId);
        }
    }

    private async Task<AccountOperationResult> EnrollClaudeCodeCoreAsync(
        ProviderId providerId,
        string alias,
        string configDirectory,
        CancellationToken cancellationToken)
    {
        try
        {
            return await _accountManager.EnrollAsync(
                providerId,
                ClaudeCodeAccountEnrollmentRequests.Create(
                    alias,
                    configDirectory,
                    consentGranted: true),
                cancellationToken).ConfigureAwait(true);
        }
        catch (AccountCleanupException)
        {
            return AccountOperationResult.CleanupIncomplete;
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            return AccountOperationResult.StorageFailure;
        }
    }

    private void ShowClaudeCodeInstallation(QuotaAccountId accountId)
    {
        if (_accountManager.GetConfiguration(accountId) is not { } configuration)
        {
            return;
        }

        System.Windows.MessageBox.Show(
            _owner,
            ClaudeCodeAccountEnrollmentRequests.CreateInstallationMessage(configuration),
            "BaboJUPulse",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private async Task EnrollCodexAsync(ProviderId providerId, CancellationToken cancellationToken)
    {
        var dialog = new CodexAccountDialog(isRebind: false)
        {
            Owner = _owner,
        };
        _attachDialogTheme(dialog);
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        await _runOperation(() => _accountManager.EnrollAsync(
            providerId,
            CodexAccountEnrollmentRequests.Create(
                dialog.ExecutablePath,
                dialog.CodexHome,
                dialog.Alias,
                consentGranted: true),
            cancellationToken)).ConfigureAwait(true);
    }

    private async Task EnrollOpenCodeGoAsync(ProviderId providerId, CancellationToken cancellationToken)
    {
        var dialog = new OpenCodeGoAccountDialog
        {
            Owner = _owner,
        };
        _attachDialogTheme(dialog);
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        if (!dialog.TryCopyKey(out var key))
        {
            _showMessage("Enter the OpenCode Go API key.");
            return;
        }

        try
        {
            await _runOperation(() => _accountManager.EnrollAsync(
                providerId,
                OpenCodeGoAccountEnrollmentRequests.Create(dialog.Alias, consentGranted: true),
                key,
                cancellationToken)).ConfigureAwait(true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }
}
