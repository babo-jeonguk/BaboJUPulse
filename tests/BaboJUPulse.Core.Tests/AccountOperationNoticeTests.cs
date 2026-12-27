using System.ComponentModel;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.ClaudeCode;
using BaboJUPulse.Core.Quotas.Codex;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountOperationNoticeTests
{
    private const string CleanupText =
        "The account operation did not clean up all local or protected state. Retry removal before re-enrolling, and follow the provider guidance if retry cannot complete.";

    private const string StorageText =
        "The local account configuration or protected credential could not be updated.";

    private const string UnknownText = "The account operation could not be completed.";

    private static readonly Dictionary<QuotaFailureKind, string> FailureTexts = new()
    {
        [QuotaFailureKind.AuthRequired] = "The provider rejected or lost the saved authorization. Sign in with the provider CLI, or replace the key, then try again.",
        [QuotaFailureKind.PermissionDenied] = "The provider denied quota access. Check the account permissions or subscription, then replace or remove the account.",
        [QuotaFailureKind.Unsupported] = "This account does not expose a supported subscription quota.",
        [QuotaFailureKind.Transient] = "The provider did not respond. Try again later.",
        [QuotaFailureKind.Malformed] = "The provider returned an unsupported response.",
        [QuotaFailureKind.AccountMismatch] = "The saved credential no longer matches this account. Rebind or replace the key, then try again.",
        [QuotaFailureKind.BindingUnavailable] = "The protected provider key is missing or invalid. Rebind, replace the key, or remove the account.",
        [QuotaFailureKind.Deferred] = "The provider asked to wait longer than the supported retry window. Quota monitoring is paused; re-enable it later to retry.",
        [QuotaFailureKind.NotAvailable] = "The passive source has not provided data yet. Run the forwarding command in the intended application, then refresh.",
        [QuotaFailureKind.IdentityUnavailable] = UnknownText,
        [QuotaFailureKind.Conflict] = "Conflicting passive values were received. Wait for a consistent update before trusting the displayed quota.",
        [QuotaFailureKind.DuplicateContext] = "Another account already uses this local context directory. Select a distinct existing directory for the new account.",
        [QuotaFailureKind.ContextRequired] = "Select an existing local context directory for this account.",
        [QuotaFailureKind.ContextUnavailable] = "The local context directory could not be resolved safely. Select an existing directory and try again.",
        [QuotaFailureKind.EnrollmentLimitReached] = "The account was not added because the local limit, the provider's one-account limit, or another in-flight add prevented it. Remove an account or wait for the other operation, then try again.",
        [QuotaFailureKind.NoSubscriptionQuota] = UnknownText,
        [QuotaFailureKind.ProviderError] = UnknownText,
        [QuotaFailureKind.ExecutableRejected] = "The selected Antigravity executable was rejected. Choose a Google-signed Windows x64 antigravity.exe or agy.exe. Scripts, shims, and files with untrusted or unreadable metadata are not accepted.",
    };

    [Fact]
    public async Task EveryProviderFailureHasItsExactCautionText()
    {
        foreach (var kind in Enum.GetValues<QuotaFailureKind>())
        {
            var notice = await RunAsync(AccountOperationResult.ProviderFailure(new QuotaReadFailure(kind)));

            Assert.Equal(new AccountOperationNotice(FailureTexts[kind], IsInformation: false), notice);
        }
    }

    [Fact]
    public async Task EveryLocalOutcomeHasItsExactTextAndTone()
    {
        Assert.Equal(
            new AccountOperationNotice(CleanupText, IsInformation: false),
            await RunAsync(AccountOperationResult.CleanupIncomplete));
        Assert.Equal(
            new AccountOperationNotice(
                "The previous quota read is still finishing. Quota monitoring was not started; try again after it completes.",
                IsInformation: true),
            await RunAsync(AccountOperationResult.DeferredActivation));
        Assert.Equal(
            new AccountOperationNotice(StorageText, IsInformation: false),
            await RunAsync(AccountOperationResult.StorageFailure));
        Assert.Equal(
            new AccountOperationNotice(
                "The local account binding is missing. Rebind, replace the key, or remove the account.",
                IsInformation: false),
            await RunAsync(AccountOperationResult.LocalBindingFailure));
    }

    [Fact]
    public async Task AProviderSentenceReplacesTheSharedOneOnlyForThatProvider()
    {
        var failure = AccountOperationResult.ProviderFailure(new QuotaReadFailure(QuotaFailureKind.AuthRequired));

        Assert.Equal(
            "Sign in to Claude Code with this folder.",
            (await RunAsync(failure, ClaudeCodeDescription.Value))?.Text);
        Assert.Equal(
            FailureTexts[QuotaFailureKind.AuthRequired],
            (await RunAsync(failure, CodexDescription.Value))?.Text);
    }

    [Fact]
    public async Task SuccessAndCancellationNeedNoNotice()
    {
        Assert.Null(await RunAsync(AccountOperationResult.Success));
        Assert.Null(await RunAsync(AccountOperationResult.SuccessFor(QuotaAccountId.New())));
        Assert.Null(await TextAfterAsync(new OperationCanceledException("secret")));
    }

    [Fact]
    public async Task AnExpectedExceptionShowsTheFixedTextWithoutItsDetail()
    {
        Assert.Equal(CleanupText, await TextAfterAsync(new AccountCleanupException("secret")));
        Assert.Equal(StorageText, await TextAfterAsync(new IOException("secret")));
        Assert.Equal(StorageText, await TextAfterAsync(new UnauthorizedAccessException("secret")));
        Assert.Equal(StorageText, await TextAfterAsync(new Win32Exception("secret")));
        Assert.Equal(StorageText, await TextAfterAsync(new ArgumentException("secret")));
        await Assert.ThrowsAsync<InvalidOperationException>(() => TextAfterAsync(new InvalidOperationException()));
    }

    [Fact]
    public async Task AFailureToShowTheNoticeIsHandledLikeAFailureOfTheOperation()
    {
        Assert.Equal(["The provider did not respond. Try again later."], await ShownWhenShowingFailsAsync(new OperationCanceledException()));
        Assert.Equal(
            ["The provider did not respond. Try again later.", StorageText],
            await ShownWhenShowingFailsAsync(new UnauthorizedAccessException()));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => ShownWhenShowingFailsAsync(new InvalidOperationException()));
    }

    [Fact]
    public async Task ASecondFailureToShowIsNotRetried()
    {
        var calls = 0;

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => AccountOperationNotice.RunAsync(
            () => Task.FromResult(AccountOperationResult.StorageFailure),
            _ =>
            {
                calls++;
                throw new UnauthorizedAccessException();
            }));

        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task TheNoticeIsShownInTheContextOfTheCaller()
    {
        var context = new MarkedContext();
        var operation = new TaskCompletionSource<AccountOperationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        SynchronizationContext? shownIn = null;

        var run = context.Start(() => AccountOperationNotice.RunAsync(
            () => operation.Task,
            _ => shownIn = SynchronizationContext.Current));
        operation.SetResult(AccountOperationResult.StorageFailure);
        await run;

        Assert.Same(context, shownIn);
    }

    private static async Task<IReadOnlyList<string>> ShownWhenShowingFailsAsync(Exception exception)
    {
        var shown = new List<string>();
        await AccountOperationNotice.RunAsync(
            () => Task.FromResult(AccountOperationResult.ProviderFailure(new QuotaReadFailure(QuotaFailureKind.Transient))),
            notice =>
            {
                shown.Add(notice.Text);
                if (shown.Count == 1)
                {
                    throw exception;
                }
            });
        return shown;
    }

    private static async Task<AccountOperationNotice?> RunAsync(
        AccountOperationResult result,
        ProviderDescription? provider = null)
    {
        var shown = new List<AccountOperationNotice>();
        await AccountOperationNotice.RunAsync(() => Task.FromResult(result), shown.Add, provider);
        return shown.SingleOrDefault();
    }

    private static async Task<string?> TextAfterAsync(Exception exception)
    {
        var shown = new List<AccountOperationNotice>();
        await AccountOperationNotice.RunAsync(() => Task.FromException<AccountOperationResult>(exception), shown.Add);
        return shown.SingleOrDefault()?.Text;
    }

    /// <summary>Runs posted work on the thread pool with itself as the current context.</summary>
    private sealed class MarkedContext : SynchronizationContext
    {
        internal Task Start(Func<Task> action)
        {
            var previous = Current;
            SetSynchronizationContext(this);
            try
            {
                return action();
            }
            finally
            {
                SetSynchronizationContext(previous);
            }
        }

        public override void Post(SendOrPostCallback d, object? state) =>
            ThreadPool.QueueUserWorkItem(_ =>
            {
                SetSynchronizationContext(this);
                try
                {
                    d(state);
                }
                finally
                {
                    SetSynchronizationContext(null);
                }
            });
    }
}
