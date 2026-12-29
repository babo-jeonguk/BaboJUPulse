using BaboJUPulse.Core.Presentation.Enrollment;
using BaboJUPulse.Core.Providers.ClaudeCode;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AddAccountSubmissionBoundaryTests
{
    [Fact]
    public async Task AProviderWithoutAKeyIsEnrolledFromItsRequest()
    {
        using var context = new AccountManagerTestContext("claude-code");
        var form = new SubmissionTestForm();

        var result = await SubmitWithoutKeyAsync(context.Manager, form);

        var saved = Assert.Single((await context.Store.LoadAsync(CancellationToken.None)).Accounts);
        Assert.Equal(saved.AccountId, result.AccountId?.Value);
        Assert.Equal("folder", saved.ProviderSettings[ClaudeCodeProviderComposition.ConfigDirectoryKey]);
        Assert.Equal(0, form.Resets);
    }

    [Fact]
    public async Task TheFormIsResetInTheContextOfTheCaller()
    {
        using var accounts = new KeyAccountTestContext();
        var caller = new MarkedSynchronizationContext();
        var form = new SubmissionTestForm();
        var answer = new TaskCompletionSource<QuotaEnrollmentResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        accounts.Provider.Answer = answer.Task;

        var run = caller.Start(() => form.SubmitAsync(accounts));
        answer.SetResult(KeyProviderComposition.Failure(QuotaFailureKind.Transient));
        await run;

        Assert.Equal(1, form.Resets);
        Assert.Same(caller, form.ResetContext);
    }

    [Fact]
    public void ACommittedOutcomeNeedsNoAccountIdentifier() =>
        Assert.Equal(
            AddAccountSubmissionResult.CommittedWithoutAccountId(),
            AddAccountSubmission.ResultOf(AccountOperationResult.Success));

    [Fact]
    public async Task AFailureUsesTheSentenceOfItsProvider()
    {
        using var accounts = new KeyAccountTestContext("claude-code");
        accounts.Provider.Fail(QuotaFailureKind.AuthRequired);

        Assert.Equal(
            AddAccountSubmissionResult.Failed("Sign in to Claude Code with this folder."),
            await new SubmissionTestForm().SubmitAsync(accounts));
    }

    private static Task<AddAccountSubmissionResult> SubmitWithoutKeyAsync(
        AccountManager accounts,
        SubmissionTestForm form) =>
        AddAccountSubmission.RunAsync(
            accounts,
            ClaudeCodeQuotaProvider.ClaudeCodeProviderId,
            new ClaudeCodeEnrollmentInput("Home", "folder"),
            keySource: null,
            form.Reset,
            CancellationToken.None);
}
