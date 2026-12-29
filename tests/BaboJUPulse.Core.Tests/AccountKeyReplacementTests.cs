using System.Text;
using BaboJUPulse.Core.Presentation.Enrollment;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountKeyReplacementTests : IDisposable
{
    private readonly KeyAccountTestContext _context = new();
    private readonly byte[] _key = Encoding.UTF8.GetBytes("new-key");
    private readonly List<string> _steps = [];

    [Fact]
    public async Task AConfirmedReplacementRemovesThenAsksThenEnrollsANewAccount()
    {
        var old = await _context.EnrollAsync("Work", "old-key");

        await ReplaceAsync(old, () => true, NewKey);

        var saved = Assert.Single(await _context.SavedAsync());
        Assert.NotEqual(old.Value, saved.AccountId);
        Assert.Equal("Personal", saved.Alias);
        Assert.Equal(["old-key", "new-key"], _context.Provider.Keys);
        Assert.Equal(["confirm with 1 account", "ask opencode-go with 0 accounts"], _steps);
        Assert.All(_key, value => Assert.Equal(0, value));
    }

    [Fact]
    public async Task ADeclinedReplacementRemovesNothing()
    {
        var old = await _context.EnrollAsync("Work", "old-key");

        await ReplaceAsync(old, () => false, NewKey);

        Assert.Equal(["confirm with 1 account"], _steps);
        Assert.Equal(old.Value, Assert.Single(await _context.SavedAsync()).AccountId);
    }

    [Fact]
    public async Task AShutdownDuringTheQuestionRemovesNothingAndShowsNothing()
    {
        var old = await _context.EnrollAsync("Work", "old-key");
        using var cancellation = new CancellationTokenSource();
        var stopping = Task.CompletedTask;

        await ReplaceAsync(
            old,
            () =>
            {
                stopping = _context.Manager.StopAsync();
                cancellation.Cancel();
                return true;
            },
            NewKey,
            cancellation.Token);
        await stopping;

        Assert.Equal(["confirm with 1 account"], _steps);
        Assert.Equal(old.Value, Assert.Single(await _context.SavedAsync()).AccountId);
    }

    [Fact]
    public async Task AFailedRemovalShowsItsNoticeAndAsksForNoKey()
    {
        var old = await _context.EnrollAsync("Work", "old-key");
        _context.WriteUnreadableStore();

        await ReplaceAsync(old, () => true, NewKey);

        Assert.Equal(
            [
                "confirm with 1 account",
                "notice: The local account configuration or protected credential could not be updated.",
            ],
            _steps);
    }

    [Fact]
    public async Task ARemovalWithAFailedCleanupShowsItsNoticeAndAsksForNoKey()
    {
        var old = await _context.EnrollAsync("Work", "old-key");
        _context.Provider.Cleanup = Task.FromException<bool>(new AccountCleanupException("secret"));

        await ReplaceAsync(old, () => true, NewKey);

        Assert.Equal(
            [
                "confirm with 1 account",
                "notice: The account operation did not clean up all local or protected state. Retry removal before re-enrolling, and follow the provider guidance if retry cannot complete.",
            ],
            _steps);
    }

    [Fact]
    public async Task WithoutANewKeyTheRemovedAccountIsNotCreatedAgain()
    {
        var old = await _context.EnrollAsync("Work", "old-key");

        await ReplaceAsync(old, () => true, () => null);

        Assert.Empty(await _context.SavedAsync());
        Assert.Equal(["old-key"], _context.Provider.Keys);
        Assert.Equal(["confirm with 1 account", "ask opencode-go with 0 accounts"], _steps);
    }

    [Fact]
    public async Task AFailedEnrollmentShowsItsNoticeAndTheKeyIsZeroed()
    {
        var old = await _context.EnrollAsync("Work", "old-key");
        _context.Provider.Fail();

        await ReplaceAsync(old, () => true, NewKey);

        Assert.Equal("notice: The provider did not respond. Try again later.", _steps[^1]);
        Assert.Empty(await _context.SavedAsync());
        Assert.All(_key, value => Assert.Equal(0, value));
    }

    [Fact]
    public async Task TheNewKeyIsKeptUntilThePendingEnrollmentIsCanceled()
    {
        var old = await _context.EnrollAsync("Work", "old-key");
        var settle = _context.Provider.Hold();

        var replacement = ReplaceAsync(old, () => true, NewKey);
        await WaitForTheNewKeyAsync(replacement);
        Assert.Equal("new-key", Encoding.UTF8.GetString(_key));
        settle.SetCanceled(CancellationToken.None);
        await replacement;

        Assert.Equal(["confirm with 1 account", "ask opencode-go with 0 accounts"], _steps);
        AssertTheNewKeyEnded();
    }

    [Fact]
    public async Task AnUnexpectedFailurePropagatesAfterTheNewKeyIsZeroed()
    {
        var old = await _context.EnrollAsync("Work", "old-key");
        var settle = _context.Provider.Hold();

        var replacement = ReplaceAsync(old, () => true, NewKey);
        await WaitForTheNewKeyAsync(replacement);
        Assert.Equal("new-key", Encoding.UTF8.GetString(_key));
        settle.SetException(new InvalidOperationException());
        await Assert.ThrowsAsync<InvalidOperationException>(() => replacement);

        Assert.Equal(["confirm with 1 account", "ask opencode-go with 0 accounts"], _steps);
        AssertTheNewKeyEnded();
    }

    [Fact]
    public async Task OnlyAnAccountWithAUserSuppliedKeyIsReplaced()
    {
        using var other = new AccountManagerTestContext("codex");
        var account = await other.EnrollAsync("codex", "Work");

        foreach (var accountId in new[] { account, QuotaAccountId.New() })
        {
            await AccountKeyReplacement.RunAsync(
                other.Manager,
                accountId,
                () => throw new InvalidOperationException("The question was asked."),
                _ => throw new InvalidOperationException("The key was requested."),
                notice => _steps.Add(notice.Text),
                CancellationToken.None);
        }

        Assert.Empty(_steps);
        Assert.Equal([account], other.Manager.AccountIds);
    }

    [Fact]
    public void ADisposedSubmissionHasNoKeyAndCanBeDisposedAgain()
    {
        var submission = new KeyReplacementSubmission(AccountManagerTestContext.Request("Work"), _key);
        Assert.Equal("new-key", Encoding.UTF8.GetString(submission.Key.Span));

        submission.Dispose();
        submission.Dispose();

        Assert.True(submission.Key.IsEmpty);
        Assert.All(_key, value => Assert.Equal(0, value));
    }

    public void Dispose() => _context.Dispose();

    private async Task WaitForTheNewKeyAsync(Task replacement)
    {
        await _context.Provider.Entered;
        Assert.False(replacement.IsCompleted);
    }

    private void AssertTheNewKeyEnded()
    {
        Assert.Equal(["old-key", "new-key"], _context.Provider.Keys);
        Assert.All(_key, value => Assert.Equal(0, value));
    }

    private KeyReplacementSubmission NewKey() => new(AccountManagerTestContext.Request("Personal"), _key);

    private Task ReplaceAsync(
        QuotaAccountId accountId,
        Func<bool> answer,
        Func<KeyReplacementSubmission?> newKey,
        CancellationToken cancellationToken = default) =>
        AccountKeyReplacement.RunAsync(
            _context.Manager,
            accountId,
            () =>
            {
                _steps.Add($"confirm with {_context.Manager.AccountIds.Count} account");
                return answer();
            },
            provider =>
            {
                _steps.Add($"ask {provider.Value} with {_context.Manager.AccountIds.Count} accounts");
                return newKey();
            },
            notice => _steps.Add($"notice: {notice.Text}"),
            cancellationToken);
}
