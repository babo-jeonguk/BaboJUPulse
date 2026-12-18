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

internal enum EnrollmentFlowOutcome
{
    Canceled,
    Back,
    Completed,
}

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

    internal async Task<EnrollmentFlowOutcome> EnrollFromChooserAsync(
        ProviderId providerId,
        AddAccountSession session,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (providerId == AntigravityQuotaProvider.AntigravityProviderId)
        {
            return await EnrollAntigravityFromChooserAsync(providerId, session, cancellationToken).ConfigureAwait(true);
        }

        if (providerId == ClaudeCodeQuotaProvider.ClaudeCodeProviderId)
        {
            return await EnrollClaudeCodeFromChooserAsync(providerId, session, cancellationToken).ConfigureAwait(true);
        }

        if (providerId == CodexQuotaProvider.CodexProviderId)
        {
            return await EnrollCodexFromChooserAsync(providerId, session, cancellationToken).ConfigureAwait(true);
        }

        if (providerId == OpenCodeGoProvider.ProviderId)
        {
            return await EnrollOpenCodeGoFromChooserAsync(providerId, session, cancellationToken).ConfigureAwait(true);
        }

        return EnrollmentFlowOutcome.Canceled;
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
        ((IEnrollmentDialog)dialog).PrepareForShow();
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

        if (!EnrollmentDialogMessages.ConfirmReplaceKey(_owner))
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

    private static EnrollmentFlowOutcome ResolveCancelOutcome(IEnrollmentDialog dialog) =>
        dialog.Exit == EnrollmentExit.Back
            ? EnrollmentFlowOutcome.Back
            : EnrollmentFlowOutcome.Canceled;

    private async Task<EnrollmentFlowOutcome> EnrollAntigravityFromChooserAsync(
        ProviderId providerId,
        AddAccountSession session,
        CancellationToken cancellationToken)
    {
        var dialog = session.GetOrCreate(
            providerId,
            () => new AntigravityAccountDialog(allowBack: true));
        _attachDialogTheme(dialog);
        ((IEnrollmentDialog)dialog).PrepareForShow();
        if (dialog.ShowDialog() != true)
        {
            return ResolveCancelOutcome((IEnrollmentDialog)dialog);
        }

        var result = await RequestAntigravityEnrollmentAsync(
            providerId,
            dialog,
            cancellationToken).ConfigureAwait(true);
        if (result is null)
        {
            return EnrollmentFlowOutcome.Canceled;
        }

        await HandleAntigravityResultAsync(result).ConfigureAwait(true);
        return EnrollmentFlowOutcome.Completed;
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
        ((IEnrollmentDialog)dialog).PrepareForShow();
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var result = await RequestAntigravityEnrollmentAsync(
            providerId,
            dialog,
            cancellationToken).ConfigureAwait(true);
        if (result is not null)
        {
            await HandleAntigravityResultAsync(result).ConfigureAwait(true);
        }
    }

    private async Task<AccountOperationResult?> RequestAntigravityEnrollmentAsync(
        ProviderId providerId,
        AntigravityAccountDialog dialog,
        CancellationToken cancellationToken)
    {
        try
        {
            return await _accountManager.EnrollAsync(
                providerId,
                AntigravityAccountEnrollmentRequests.Create(
                    dialog.Alias,
                    dialog.ExecutablePath,
                    consentGranted: true),
                cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return null;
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

    private async Task HandleAntigravityResultAsync(AccountOperationResult result)
    {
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

        EnrollmentDialogMessages.ShowAntigravityEnrollment(_owner, configuration);
    }

    private async Task<EnrollmentFlowOutcome> EnrollClaudeCodeFromChooserAsync(
        ProviderId providerId,
        AddAccountSession session,
        CancellationToken cancellationToken)
    {
        var dialog = session.GetOrCreate(
            providerId,
            () => new ClaudeCodeAccountDialog(allowBack: true));
        _attachDialogTheme(dialog);
        ((IEnrollmentDialog)dialog).PrepareForShow();
        if (dialog.ShowDialog() != true)
        {
            return ResolveCancelOutcome((IEnrollmentDialog)dialog);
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
            return EnrollmentFlowOutcome.Canceled;
        }

        await HandleClaudeCodeResultAsync(result).ConfigureAwait(true);
        return EnrollmentFlowOutcome.Completed;
    }

    private async Task EnrollClaudeCodeAsync(ProviderId providerId, CancellationToken cancellationToken)
    {
        var dialog = new ClaudeCodeAccountDialog
        {
            Owner = _owner,
        };
        _attachDialogTheme(dialog);
        ((IEnrollmentDialog)dialog).PrepareForShow();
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

        await HandleClaudeCodeResultAsync(result).ConfigureAwait(true);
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

    private async Task HandleClaudeCodeResultAsync(AccountOperationResult result)
    {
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

    private void ShowClaudeCodeInstallation(QuotaAccountId accountId)
    {
        if (_accountManager.GetConfiguration(accountId) is not { } configuration)
        {
            return;
        }

        EnrollmentDialogMessages.ShowClaudeCodeInstallation(_owner, configuration);
    }

    private async Task<EnrollmentFlowOutcome> EnrollCodexFromChooserAsync(
        ProviderId providerId,
        AddAccountSession session,
        CancellationToken cancellationToken)
    {
        var dialog = session.GetOrCreate(
            providerId,
            () => new CodexAccountDialog(isRebind: false, allowBack: true));
        _attachDialogTheme(dialog);
        ((IEnrollmentDialog)dialog).PrepareForShow();
        if (dialog.ShowDialog() != true)
        {
            return ResolveCancelOutcome((IEnrollmentDialog)dialog);
        }

        await RequestCodexEnrollmentAsync(providerId, dialog, cancellationToken).ConfigureAwait(true);
        return EnrollmentFlowOutcome.Completed;
    }

    private async Task EnrollCodexAsync(ProviderId providerId, CancellationToken cancellationToken)
    {
        var dialog = new CodexAccountDialog(isRebind: false)
        {
            Owner = _owner,
        };
        _attachDialogTheme(dialog);
        ((IEnrollmentDialog)dialog).PrepareForShow();
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        await RequestCodexEnrollmentAsync(providerId, dialog, cancellationToken).ConfigureAwait(true);
    }

    private async Task RequestCodexEnrollmentAsync(
        ProviderId providerId,
        CodexAccountDialog dialog,
        CancellationToken cancellationToken)
    {
        await _runOperation(() => _accountManager.EnrollAsync(
            providerId,
            CodexAccountEnrollmentRequests.Create(
                dialog.ExecutablePath,
                dialog.CodexHome,
                dialog.Alias,
                consentGranted: true),
            cancellationToken)).ConfigureAwait(true);
    }

    private async Task<EnrollmentFlowOutcome> EnrollOpenCodeGoFromChooserAsync(
        ProviderId providerId,
        AddAccountSession session,
        CancellationToken cancellationToken)
    {
        var dialog = session.GetOrCreate(
            providerId,
            () => new OpenCodeGoAccountDialog(allowBack: true));
        _attachDialogTheme(dialog);
        ((IEnrollmentDialog)dialog).PrepareForShow();
        if (dialog.ShowDialog() != true)
        {
            return ResolveCancelOutcome((IEnrollmentDialog)dialog);
        }

        await RequestOpenCodeGoEnrollmentAsync(providerId, dialog, cancellationToken).ConfigureAwait(true);
        return EnrollmentFlowOutcome.Completed;
    }

    private async Task EnrollOpenCodeGoAsync(ProviderId providerId, CancellationToken cancellationToken)
    {
        var dialog = new OpenCodeGoAccountDialog
        {
            Owner = _owner,
        };
        _attachDialogTheme(dialog);
        ((IEnrollmentDialog)dialog).PrepareForShow();
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        await RequestOpenCodeGoEnrollmentAsync(providerId, dialog, cancellationToken).ConfigureAwait(true);
    }

    private async Task RequestOpenCodeGoEnrollmentAsync(
        ProviderId providerId,
        OpenCodeGoAccountDialog dialog,
        CancellationToken cancellationToken)
    {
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
