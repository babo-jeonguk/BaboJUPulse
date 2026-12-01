using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountSettingsServiceTests
{
    [Fact]
    public async Task DisableThenRenameKeepsThePersistedDisabledState()
    {
        using var context = new AccountSettingsTestContext();
        _ = await context.Binding.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None);
        var configuration = await context.Binding.LoadAsync();
        Assert.NotNull(configuration);
        context.Runtime.SetLocalAccount(configuration);

        Assert.True((await context.Settings.DisableAsync(CancellationToken.None)).IsSuccess);
        Assert.True((await context.Settings.UpdateAliasAsync("Renamed", CancellationToken.None)).IsSuccess);

        var reloaded = await context.Binding.LoadAsync();
        Assert.NotNull(reloaded);
        Assert.False(reloaded.Enabled);
        Assert.Equal("Renamed", reloaded.Alias);
    }

    [Fact]
    public async Task FailedEnableAfterDisableLeavesTheAccountDisabled()
    {
        using var context = new AccountSettingsTestContext();
        _ = await context.Binding.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None);
        var configuration = await context.Binding.LoadAsync();
        Assert.NotNull(configuration);
        context.Runtime.SetLocalAccount(configuration);
        Assert.True((await context.Settings.DisableAsync(CancellationToken.None)).IsSuccess);

        var result = await context.Settings.EnableAsync(CancellationToken.None);

        Assert.False(result.IsSuccess);
        var reloaded = await context.Binding.LoadAsync();
        Assert.NotNull(reloaded);
        Assert.False(reloaded.Enabled);
    }

    [Fact]
    public async Task DeferredEnableRollsBackToDisabledWithoutAReplacementRead()
    {
        var result = await AccountSettingsDeferredEnableScenario.RunAsync();

        Assert.True(result.Result.IsDeferredActivation);
        Assert.False(result.Result.IsSuccess);
        Assert.False(result.EnabledPersisted);
        Assert.False(result.RuntimeEnabled);
        Assert.Equal(QuotaRefreshStatus.ActivationDeferred, result.CurrentStatus);
        Assert.Equal(1, result.ProviderCalls);
    }

    [Fact]
    public async Task SharedEnrollmentUsesTheInjectedProviderComposition()
    {
        using var context = new AccountSettingsTestContext();
        context.UseFixedProvider();

        var result = await context.Enrollment.EnrollAsync(
            AccountBindingTestContext.Input,
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        var configuration = await context.Binding.LoadAsync();
        Assert.NotNull(configuration);
        Assert.Equal("fake", configuration.ProviderId);
        Assert.True(context.Runtime.IsEnabled);
        await context.Settings.DisableAsync(CancellationToken.None);
    }

    [Fact]
    public async Task RepeatedDisableAndEnableCyclesUseFreshRuntimeState()
    {
        using var context = new AccountSettingsTestContext();
        _ = await context.BindAndSetLocalAsync();
        context.UseFixedProvider();

        Assert.True(await context.RunDisableEnableCyclesAsync(3));
    }

    [Fact]
    public async Task CorruptBindingKeyIsAnExplicitLocalBindingFailure()
    {
        using var context = new AccountSettingsTestContext();
        var configuration = await context.BindAndSetLocalAsync();
        context.WriteCorruptKey(configuration);

        var result = await context.Settings.EnableAsync(CancellationToken.None);

        Assert.True(result.IsLocalBindingFailure);
        Assert.Equal(QuotaRefreshStatus.BindingUnavailable, context.Runtime.GetCurrentState()?.Status);
    }
}
