using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

/// <summary>
/// The entry rules that Enable, Disable, and Update Account Alias share.
/// </summary>
public sealed class AccountCommandEntryTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CommandsOnAnUnknownAccountKeepTheirOwnMissingResult(bool unreadable)
    {
        using var context = new AccountSettingsTestContext();
        if (unreadable)
        {
            context.Binding.WriteUnreadableStore();
        }

        var unknown = new QuotaAccountId(Guid.NewGuid());

        var enable = await context.Settings.EnableAsync(unknown, CancellationToken.None);
        var disable = await context.Settings.DisableAsync(unknown, CancellationToken.None);
        var rename = await context.Settings.UpdateAliasAsync(unknown, "Renamed", CancellationToken.None);

        Assert.False(enable.IsSuccess);
        Assert.False(enable.IsStorageFailure);
        Assert.False(enable.IsLocalBindingFailure);
        Assert.True(disable.IsSuccess);
        Assert.False(rename.IsSuccess);
        Assert.False(rename.IsStorageFailure);
        Assert.False(rename.IsLocalBindingFailure);
        Assert.Empty(context.Runtimes.Runtimes);
    }

    [Fact]
    public async Task CommandsOnALoadedAccountFailClosedWhenTheCollectionIsUnreadable()
    {
        using var context = new AccountSettingsTestContext();
        var configuration = await AccountSettingsTestSupport.BindAndSetLocalAsync(context);
        var accountId = new QuotaAccountId(configuration.AccountId);
        context.Binding.WriteUnreadableStore();

        Assert.True((await context.Settings.EnableAsync(accountId, CancellationToken.None)).IsStorageFailure);
        Assert.True((await context.Settings.DisableAsync(accountId, CancellationToken.None)).IsStorageFailure);
        Assert.True((await context.Settings
            .UpdateAliasAsync(accountId, "Renamed", CancellationToken.None)).IsStorageFailure);
    }

    [Fact]
    public async Task ACanceledWaiterLeavesTheAccountGateToTheNextCommand()
    {
        using var context = new AccountSettingsTestContext();
        var configuration = await AccountSettingsTestSupport.BindAndSetLocalAsync(context);
        var accountId = new QuotaAccountId(configuration.AccountId);
        using var cancellation = new CancellationTokenSource();
        var gate = context.Runtimes.GetLifecycleGate(accountId);
        await gate.WaitAsync(CancellationToken.None);
        var canceled = context.Settings.UpdateAliasAsync(accountId, "Canceled", cancellation.Token);
        var next = context.Settings.UpdateAliasAsync(accountId, "Next", CancellationToken.None);

        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => canceled);
        var nextWaited = !next.IsCompleted;
        gate.Release();

        Assert.True(nextWaited);
        Assert.True((await next).IsSuccess);
        Assert.False(context.Runtimes.IsLifecycleGateHeld(accountId));
        Assert.Equal("Next", (await context.Binding.LoadAsync())?.Alias);
    }
}
