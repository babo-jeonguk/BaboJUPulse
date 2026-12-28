using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountManagerTests
{
    [Fact]
    public async Task ReadingTheSavedCollectionStartsNoAccount()
    {
        using var context = new AccountManagerTestContext("codex");
        var saved = await context.EnrollAsync("codex", "Work");
        using var restarted = new AccountManagerTestContext("codex");
        File.Copy(context.Store.FilePath, restarted.Store.FilePath);

        var load = await restarted.Manager.ReadSavedCollectionAsync(CancellationToken.None);

        Assert.Equal(saved.Value, Assert.Single(load.Accounts).AccountId);
        Assert.Empty(restarted.Manager.AccountIds);
        Assert.Null(restarted.Reads.Provider);
    }

    [Fact]
    public async Task EnrollmentRoutesToTheRequestedProviderOnly()
    {
        using var context = new AccountManagerTestContext("codex", "claude-code");

        var accountId = await context.EnrollAsync("claude-code", "Home");

        Assert.Equal([0, 1], context.Compositions.Select(composition => composition.EnrollCalls).ToArray());
        Assert.Equal("claude-code", context.Manager.GetConfiguration(accountId)?.ProviderId);
        Assert.Equal([accountId], context.Manager.AccountIds);
    }

    [Fact]
    public async Task AnUnsupportedProviderIsRejectedAndNothingIsSaved()
    {
        using var context = new AccountManagerTestContext("codex");

        var result = await context.TryEnrollAsync("claude-code", "Home");

        Assert.Equal(QuotaFailureKind.Unsupported, result.Failure?.Kind);
        Assert.Empty((await context.Manager.ReadSavedCollectionAsync(CancellationToken.None)).Accounts);
    }

    [Fact]
    public async Task RebindOfAMissingAccountIsRejectedWithoutAProviderCall()
    {
        using var context = new AccountManagerTestContext("codex");

        var result = await context.Manager.RebindAsync(
            QuotaAccountId.New(),
            AccountManagerTestContext.Request("Work"),
            CancellationToken.None);

        Assert.Equal(QuotaFailureKind.Unsupported, result.Failure?.Kind);
        Assert.Equal(0, context.Compositions[0].EnrollCalls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARefreshIsRoutedByItsAccount(bool fromRow)
    {
        using var context = new AccountManagerTestContext("codex", "claude-code");
        var accounts = new[]
        {
            await EnrollAndReadAsync(context, "codex"),
            await EnrollAndReadAsync(context, "claude-code"),
        };
        context.Reads.Clock.Advance(TimeSpan.FromMinutes(2));

        Assert.False(Request(QuotaAccountId.New()));
        foreach (var (accountId, provider) in accounts)
        {
            await RuntimeIsolationSupport.WaitUntilAsync(() => Request(accountId));
            await provider.WaitForCallsAsync(2);
        }

        bool Request(QuotaAccountId accountId) => fromRow
            ? context.Manager.TryRequestRowRefresh(accountId, out _)
            : context.Manager.TryRequestRefresh(accountId, QuotaRefreshTrigger.PopupOpen);
    }

    /// <summary>Enrolls one Account and waits until its first read has ended.</summary>
    private static async Task<(QuotaAccountId AccountId, QuotaRefreshFakeProvider Provider)> EnrollAndReadAsync(
        AccountManagerTestContext context,
        string providerId)
    {
        var accountId = await context.EnrollAsync(providerId, providerId);
        Assert.NotNull(context.Reads.Provider);
        await RuntimeIsolationSupport.WaitUntilAsync(() =>
            context.Manager.TryReadQuotaState(accountId, out var state) && state?.Observation is not null);
        return (accountId, context.Reads.Provider);
    }
}
