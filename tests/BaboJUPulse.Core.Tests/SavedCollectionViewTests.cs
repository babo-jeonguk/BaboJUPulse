using BaboJUPulse.Core.Presentation.Enrollment;
using BaboJUPulse.Core.Presentation.Settings;

namespace BaboJUPulse.Core.Tests;

/// <summary>What the application shows from one read of the saved **Account Collection**.</summary>
public sealed class SavedCollectionViewTests
{
    [Fact]
    public async Task AvailabilityJoinsTheSavedCollectionWithTheSupportedProviders()
    {
        using var context = new AccountManagerTestContext("antigravity", "codex");
        _ = await context.EnrollAsync("antigravity", "Work");

        var availability = await AddAccountAvailabilityProjector.ReadAsync(context.Manager, CancellationToken.None);

        Assert.Equal(
            [
                ("Codex", true, string.Empty),
                ("Claude Code", false, "Provider unavailable"),
                ("OpenCode Go", false, "Provider unavailable"),
                ("Antigravity", false, "Already added"),
            ],
            availability.Options
                .Select(option => (option.Presentation.DisplayName, option.CanSelect, option.Reason))
                .ToArray());
        Assert.Null(availability.StatusMessage);
    }

    [Fact]
    public async Task AvailabilityOfAnUnreadableCollectionExplainsTheRecovery()
    {
        using var context = new AccountManagerTestContext("codex");
        context.WriteUnreadableStore();

        var availability = await AddAccountAvailabilityProjector.ReadAsync(context.Manager, CancellationToken.None);

        Assert.True(availability.IsReadOnlyCollection);
        Assert.Equal(
            "The saved account collection needs recovery. Quota monitoring is paused; no account was changed. Exit BaboJUPulse and follow the account recovery guide in the README.",
            availability.StatusMessage);
        Assert.Equal("Account collection unavailable", availability.Options[0].Reason);
    }

    [Fact]
    public async Task AccountOrderShowsTheSavedAccountsWithTheirProviderLabels()
    {
        using var context = new AccountManagerTestContext("codex", "claude-code");
        var first = await context.EnrollAsync("codex", "Work");
        var second = await context.EnrollAsync("claude-code", "Home");
        Assert.True((await context.Manager.DisableAsync(second, CancellationToken.None)).IsSuccess);
        await context.MarkCleanupPendingAsync(second);

        var order = await AccountOrderSnapshotFactory.ReadAsync(context.Manager, CancellationToken.None);

        Assert.True(order.IsAuthoritative);
        Assert.Equal(
            [
                (first.Value, "Codex", "Work", true, false),
                (second.Value, "Claude Code (unverified local context)", "Home", false, true),
            ],
            order.Accounts
                .Select(account => (account.AccountId, account.ProviderName, account.Alias, account.Enabled, account.IsRecoverable))
                .ToArray());
    }

    [Fact]
    public async Task AccountOrderOfAnUnreadableCollectionIsNotAuthoritative()
    {
        using var context = new AccountManagerTestContext("codex");
        context.WriteUnreadableStore();

        var order = await AccountOrderSnapshotFactory.ReadAsync(context.Manager, CancellationToken.None);

        Assert.False(order.IsAuthoritative);
        Assert.Empty(order.Accounts);
    }

    [Fact]
    public async Task TheTrayExplainsARecoveryAndAnEmptyCollectionAndClearsBothForASavedAccount()
    {
        using var context = new AccountManagerTestContext("codex");
        var popup = TestProviders.Popup(new ManualTimeProvider(DateTimeOffset.UnixEpoch), TimeSpan.FromSeconds(10));

        popup.ShowLoadedCollection(await context.Manager.LoadAsync(CancellationToken.None));
        Assert.Equal("No accounts configured. Add an account to monitor provider quota.", popup.AccountCollectionNoticeText);

        _ = await context.EnrollAsync("codex", "Work");
        popup.ShowLoadedCollection(await context.Manager.LoadAsync(CancellationToken.None));
        Assert.False(popup.HasAccountCollectionNotice);

        context.WriteUnreadableStore();
        popup.ShowLoadedCollection(await context.Manager.LoadAsync(CancellationToken.None));
        Assert.StartsWith("The saved account collection needs recovery.", popup.AccountCollectionNoticeText, StringComparison.Ordinal);
    }
}
