using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountSettingsServiceTests
{
    [Fact]
    public async Task DisableThenRenameKeepsThePersistedDisabledState()
    {
        using var context = new AccountBindingTestContext();
        _ = await context.Workflow.BindNewAsync(
            context.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None);
        var configuration = await context.LoadAsync();
        Assert.NotNull(configuration);
        context.Runtime.SetLocalAccount(configuration);

        Assert.True((await context.Settings.DisableAsync(CancellationToken.None)).IsSuccess);
        Assert.True((await context.Settings.UpdateAliasAsync("Renamed", CancellationToken.None)).IsSuccess);

        var reloaded = await context.LoadAsync();
        Assert.NotNull(reloaded);
        Assert.False(reloaded.Enabled);
        Assert.Equal("Renamed", reloaded.Alias);
    }

    [Fact]
    public async Task FailedEnableAfterDisableLeavesTheAccountDisabled()
    {
        using var context = new AccountBindingTestContext();
        _ = await context.Workflow.BindNewAsync(
            context.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None);
        var configuration = await context.LoadAsync();
        Assert.NotNull(configuration);
        context.Runtime.SetLocalAccount(configuration);
        Assert.True((await context.Settings.DisableAsync(CancellationToken.None)).IsSuccess);

        var result = await context.Settings.EnableAsync(CancellationToken.None);

        Assert.False(result.IsSuccess);
        var reloaded = await context.LoadAsync();
        Assert.NotNull(reloaded);
        Assert.False(reloaded.Enabled);
    }

    [Fact]
    public async Task CorruptBindingKeyIsAnExplicitLocalBindingFailure()
    {
        using var context = new AccountBindingTestContext();
        _ = await context.Workflow.BindNewAsync(
            context.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None);
        var configuration = await context.LoadAsync();
        Assert.NotNull(configuration);
        context.Runtime.SetLocalAccount(configuration);
        var target = AccountKeyTarget.Create(configuration.AccountId, configuration.BindingKeyId);
        context.Keys.Write(target, new byte[] { 1, 2, 3 });

        var result = await context.Settings.EnableAsync(CancellationToken.None);

        Assert.True(result.IsLocalBindingFailure);
        Assert.Equal(QuotaRefreshStatus.BindingUnavailable, context.Runtime.GetCurrentState()?.Status);
    }
}
