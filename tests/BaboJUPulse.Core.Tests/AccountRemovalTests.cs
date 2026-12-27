using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountRemovalTests
{
    [Fact]
    public async Task AMissingAccountIsExplainedAndNeverConfirmed()
    {
        using var context = new AccountManagerTestContext("codex");
        var messages = new List<string>();

        var notice = await AccountRemoval.RunAsync(
            context.Manager,
            QuotaAccountId.New(),
            messages.Add,
            _ => throw new InvalidOperationException("A missing account must not be confirmed."),
            CancellationToken.None);

        Assert.Null(notice);
        Assert.Equal(["This account is no longer available."], messages);
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    public async Task OnlyAConfirmedAndUncanceledRemovalRemovesTheAccount(
        bool confirmed,
        bool canceledDuringTheQuestion,
        bool stillSaved)
    {
        using var context = new AccountManagerTestContext("codex");
        using var cancellation = new CancellationTokenSource();
        var accountId = await context.EnrollAsync("codex", "Work");
        AccountRemovalPresentation? shown = null;

        var notice = await AccountRemoval.RunAsync(
            context.Manager,
            accountId,
            _ => throw new InvalidOperationException("An existing account needs no explanation."),
            removal =>
            {
                shown = removal;
                if (canceledDuringTheQuestion)
                {
                    cancellation.Cancel();
                }

                return confirmed;
            },
            cancellation.Token);

        Assert.Null(notice);
        Assert.Equal(
            new AccountRemovalPresentation("Work", "Codex", "Local settings and credentials", "Your Codex sign-in"),
            shown);
        var saved = await context.Manager.ReadSavedCollectionAsync(CancellationToken.None);
        Assert.Equal(stillSaved, saved.Accounts.Count == 1);
    }

    [Fact]
    public async Task AFailedRemovalReturnsItsNotice()
    {
        using var context = new AccountManagerTestContext("codex");
        var accountId = await context.EnrollAsync("codex", "Work");
        context.WriteUnreadableStore();

        var notice = await AccountRemoval.RunAsync(
            context.Manager,
            accountId,
            _ => { },
            _ => true,
            CancellationToken.None);

        Assert.Equal(
            "The local account configuration or protected credential could not be updated.",
            notice?.Text);
    }
}
