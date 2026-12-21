using System.Security.Cryptography;
using BaboJUPulse.Accounts;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.Antigravity;
using BaboJUPulse.Core.Quotas.ClaudeCode;
using BaboJUPulse.Core.Quotas.Codex;
using BaboJUPulse.Core.Quotas.OpenCodeGo;

namespace BaboJUPulse.Tray;

/// <summary>
/// Converts one frozen editor snapshot into the existing provider enrollment request
/// and returns a result-bearing outcome. OpenCode Go key bytes remain operation-local
/// and are zeroed after the awaited call on every outcome.
/// </summary>
internal sealed class AddAccountProviderSubmission
{
    private readonly AccountManager _accountManager;
    private readonly AddAccountResultMapper _mapper;

    internal AddAccountProviderSubmission(AccountManager accountManager)
    {
        ArgumentNullException.ThrowIfNull(accountManager);
        _accountManager = accountManager;
        _mapper = new AddAccountResultMapper(accountManager);
    }

    internal async Task<AddAccountSubmissionResult> SubmitAsync(
        ProviderId providerId,
        IEnrollmentEditor editor,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(editor);
        if (editor.ProviderId != providerId)
        {
            return AddAccountSubmissionResult.NoEligibleTarget(
                "The selected provider changed before submission.");
        }

        var submission = editor.CaptureSubmission();
        return providerId.Value switch
        {
            "codex" => await SubmitCodexAsync(providerId, editor, submission, cancellationToken)
                .ConfigureAwait(true),
            "claude-code" => await SubmitClaudeAsync(providerId, editor, submission, cancellationToken)
                .ConfigureAwait(true),
            "antigravity" => await SubmitAntigravityAsync(providerId, editor, submission, cancellationToken)
                .ConfigureAwait(true),
            "opencode-go" => await SubmitOpenCodeAsync(providerId, editor, submission, cancellationToken)
                .ConfigureAwait(true),
            _ => AddAccountSubmissionResult.NoEligibleTarget(
                "The selected provider is not supported for Add account."),
        };
    }

    private async Task<AddAccountSubmissionResult> SubmitCodexAsync(
        ProviderId providerId,
        IEnrollmentEditor editor,
        EnrollmentEditorSubmission submission,
        CancellationToken cancellationToken)
    {
        if (submission is not CodexEnrollmentSubmission codex)
        {
            return AddAccountSubmissionResult.Failed("The Codex account input is unavailable.");
        }

        return await SubmitCoreAsync(
            providerId,
            editor,
            token => _accountManager.EnrollAsync(
                providerId,
                CodexAccountEnrollmentRequests.Create(
                    codex.ExecutablePath,
                    codex.CodexHome,
                    codex.Alias,
                    consentGranted: true),
                token),
            cancellationToken).ConfigureAwait(true);
    }

    private async Task<AddAccountSubmissionResult> SubmitClaudeAsync(
        ProviderId providerId,
        IEnrollmentEditor editor,
        EnrollmentEditorSubmission submission,
        CancellationToken cancellationToken)
    {
        if (submission is not ClaudeCodeEnrollmentSubmission claude)
        {
            return AddAccountSubmissionResult.Failed(
                "The Claude Code account input is unavailable.");
        }

        return await SubmitCoreAsync(
            providerId,
            editor,
            token => _accountManager.EnrollAsync(
                providerId,
                ClaudeCodeAccountEnrollmentRequests.Create(
                    claude.Alias,
                    claude.ConfigDirectory,
                    consentGranted: true),
                token),
            cancellationToken).ConfigureAwait(true);
    }

    private async Task<AddAccountSubmissionResult> SubmitAntigravityAsync(
        ProviderId providerId,
        IEnrollmentEditor editor,
        EnrollmentEditorSubmission submission,
        CancellationToken cancellationToken)
    {
        if (submission is not AntigravityEnrollmentSubmission antigravity)
        {
            return AddAccountSubmissionResult.Failed(
                "The Antigravity account input is unavailable.");
        }

        return await SubmitCoreAsync(
            providerId,
            editor,
            token => _accountManager.EnrollAsync(
                providerId,
                AntigravityAccountEnrollmentRequests.Create(
                    antigravity.Alias,
                    antigravity.ExecutablePath,
                    consentGranted: true),
                token),
            cancellationToken).ConfigureAwait(true);
    }

    private async Task<AddAccountSubmissionResult> SubmitOpenCodeAsync(
        ProviderId providerId,
        IEnrollmentEditor editor,
        EnrollmentEditorSubmission submission,
        CancellationToken cancellationToken)
    {
        if (submission is not OpenCodeGoEnrollmentSubmission openCode ||
            editor is not OpenCodeGoEnrollmentEditor openCodeEditor)
        {
            return AddAccountSubmissionResult.Failed(
                "The OpenCode Go account input is unavailable.");
        }

        if (!EnrollmentDialogInput.TryCopyOpenCodeKey(
                openCodeEditor.KeyPasswordBoxAccess,
                out var key))
        {
            editor.HandleSubmissionFailure();
            return AddAccountSubmissionResult.Failed("Enter the OpenCode Go API key.");
        }

        try
        {
            return await SubmitCoreAsync(
                providerId,
                editor,
                token => _accountManager.EnrollAsync(
                    providerId,
                    OpenCodeGoAccountEnrollmentRequests.Create(
                        openCode.Alias,
                        consentGranted: true),
                    key,
                    token),
                cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private async Task<AddAccountSubmissionResult> SubmitCoreAsync(
        ProviderId providerId,
        IEnrollmentEditor editor,
        Func<CancellationToken, Task<AccountOperationResult>> enroll,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await enroll(cancellationToken).ConfigureAwait(true);
            var mapped = _mapper.Map(result, providerId);
            if (mapped.Outcome != AddAccountSubmissionOutcome.Committed)
            {
                editor.HandleSubmissionFailure();
            }

            return mapped;
        }
        catch (OperationCanceledException)
        {
            editor.HandleSubmissionFailure();
            return AddAccountSubmissionResult.Cancelled();
        }
        catch (AccountCleanupException)
        {
            editor.HandleSubmissionFailure();
            return AddAccountSubmissionResult.CleanupIncomplete(
                AccountOperationFeedback.Describe(AccountOperationResult.CleanupIncomplete));
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            editor.HandleSubmissionFailure();
            return AddAccountSubmissionResult.Failed(
                AccountOperationFeedback.Describe(AccountOperationResult.StorageFailure));
        }
    }
}
