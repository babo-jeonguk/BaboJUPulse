using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountRemovalTests
{
    private readonly List<string> _explanations = [];
    private readonly List<AccountRemovalPresentation> _questions = [];
    private readonly List<string> _notices = [];

    [Fact]
    public async Task ASavedAccountThatIsNotLoadedIsExplainedAndNeitherConfirmedNorRemoved()
    {
        using var previous = new AccountManagerTestContext("codex");
        var accountId = await previous.EnrollAsync("codex", "Work");
        using var context = new AccountManagerTestContext("codex");
        File.Copy(previous.Store.FilePath, context.Store.FilePath);

        await RemoveAsync(context, accountId, () => true, CancellationToken.None);

        Assert.Equal(["This account is no longer available."], _explanations);
        Assert.Empty(_questions);
        Assert.Empty(_notices);
        Assert.Equal([accountId.Value], await SavedAsync(context));
        Assert.Empty(context.Manager.AccountIds);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OnlyAConfirmedRemovalRemovesTheAccount(bool confirmed)
    {
        using var context = new AccountManagerTestContext("codex");
        var accountId = await context.EnrollAsync("codex", "Work");

        await RemoveAsync(context, accountId, () => confirmed, CancellationToken.None);

        Assert.Equal(
            [new AccountRemovalPresentation("Work", "Codex", "Local settings and credentials", "Your Codex sign-in")],
            _questions);
        Assert.Empty(_explanations);
        Assert.Empty(_notices);
        Assert.Equal(confirmed ? [] : [accountId.Value], await SavedAsync(context));
    }

    [Fact]
    public async Task AShutdownDuringTheQuestionStartsNoRemovalAndShowsNothing()
    {
        using var context = new AccountManagerTestContext("codex");
        using var cancellation = new CancellationTokenSource();
        var accountId = await context.EnrollAsync("codex", "Work");
        var stopping = Task.CompletedTask;

        await RemoveAsync(
            context,
            accountId,
            () =>
            {
                stopping = context.Manager.StopAsync();
                cancellation.Cancel();
                return true;
            },
            cancellation.Token);
        await stopping;

        Assert.Single(_questions);
        Assert.Empty(_notices);
        Assert.Equal([accountId.Value], await SavedAsync(context));
    }

    [Fact]
    public async Task AFailedRemovalShowsItsNotice()
    {
        using var context = new AccountManagerTestContext("codex");
        var accountId = await context.EnrollAsync("codex", "Work");
        context.WriteUnreadableStore();

        await RemoveAsync(context, accountId, () => true, CancellationToken.None);

        Assert.Equal(
            ["The local account configuration or protected credential could not be updated."],
            _notices);
    }

    private Task RemoveAsync(
        AccountManagerTestContext context,
        QuotaAccountId accountId,
        Func<bool> answer,
        CancellationToken cancellationToken) =>
        AccountRemoval.RunAsync(
            context.Manager,
            accountId,
            _explanations.Add,
            removal =>
            {
                _questions.Add(removal);
                return answer();
            },
            notice => _notices.Add(notice.Text),
            cancellationToken);

    private static async Task<Guid[]> SavedAsync(AccountManagerTestContext context) =>
        [.. (await context.Manager.ReadSavedCollectionAsync(CancellationToken.None)).Accounts
            .Select(account => account.AccountId)];
}
