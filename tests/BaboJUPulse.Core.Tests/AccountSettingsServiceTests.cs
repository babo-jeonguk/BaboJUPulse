using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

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
        context.SetLocalAccount(configuration);

        Assert.True((await context.Settings.DisableAsync(CancellationToken.None)).IsSuccess);
        Assert.True((await context.Settings.UpdateAliasAsync("Renamed", CancellationToken.None)).IsSuccess);

        var reloaded = await context.Binding.LoadAsync();
        Assert.NotNull(reloaded);
        Assert.False(reloaded.Enabled);
        Assert.Equal("Renamed", reloaded.Alias);
    }

    [Fact]
    public async Task DisableRetainsTheLastVerifiedSnapshot()
    {
        using var context = new AccountSettingsTestContext();
        AccountSettingsTestSupport.UseFixedProvider(context);
        Assert.True((await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None)).IsSuccess);
        for (var attempt = 0; attempt < 500 && context.Runtime.GetCurrentState()?.Observation is null; attempt++)
        {
            await Task.Delay(10);
        }

        Assert.NotNull(context.Runtime.GetCurrentState()?.Observation);
        Assert.True((await context.Settings.DisableAsync(CancellationToken.None)).IsSuccess);

        var state = context.Runtime.GetCurrentState();

        Assert.NotNull(state);
        Assert.NotNull(state.Observation);
        Assert.Equal(QuotaRefreshStatus.Waiting, state.Status);
    }

    [Fact]
    public async Task RenameWhileDisabledWithRetainedCoordinatorUpdatesAuthoritativeState()
    {
        using var context = new AccountSettingsTestContext();
        AccountSettingsTestSupport.UseFixedProvider(context);
        var bind = await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None);
        Assert.True(bind.IsSuccess);
        var configuration = await context.Binding.LoadAsync();
        Assert.NotNull(configuration);
        context.SetLocalAccount(configuration with { Enabled = false });

        var result = await context.Settings.UpdateAliasAsync("Renamed", CancellationToken.None);
        var state = context.Runtime.GetCurrentState();
        var persisted = await context.Binding.LoadAsync();

        Assert.True(result.IsSuccess);
        Assert.NotNull(state);
        Assert.Equal("Renamed", state.Account.Alias);
        Assert.Equal(QuotaRefreshStatus.Waiting, state.Status);
        Assert.Equal("Renamed", persisted?.Alias);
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
        context.SetLocalAccount(configuration);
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
    public async Task RebindValidationWaitsForTheOwnedReadBeforeReadingTheProvider()
    {
        var result = await CodexRebindValidationGateScenario.RunAsync();

        Assert.True(result.First.IsDeferredActivation);
        Assert.Equal(0, result.EnrollmentReadsWhileRunning);
        Assert.True(result.Second.IsSuccess);
        Assert.Equal(1, result.EnrollmentReadsAfterCompletion);
    }

    [Fact]
    public async Task RemovalDefersUntilTheOwnedReadCompletesAndThenRetriesSafely()
    {
        var result = await AccountRemovalSafeRetryScenario.RunAsync();

        Assert.True(result.First.IsDeferredActivation);
        Assert.True(result.Second.IsSuccess);
        Assert.Equal(1, result.KeysAfterFirst);
        Assert.True(result.ConfigurationAfterFirst);
        Assert.Equal(0, result.KeysAfterSecond);
        Assert.False(result.ConfigurationAfterSecond);
    }

    [Fact]
    public async Task SharedEnrollmentUsesTheInjectedProviderComposition()
    {
        using var context = new AccountSettingsTestContext();
        AccountSettingsTestSupport.UseFixedProvider(context);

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
        _ = await AccountSettingsTestSupport.BindAndSetLocalAsync(context);
        AccountSettingsTestSupport.UseFixedProvider(context);

        Assert.True(await context.RunDisableEnableCyclesAsync(3));
    }

    [Fact]
    public async Task CorruptBindingKeyIsAnExplicitLocalBindingFailure()
    {
        using var context = new AccountSettingsTestContext();
        var configuration = await AccountSettingsTestSupport.BindAndSetLocalAsync(context);
        context.WriteCorruptKey(configuration);

        var result = await context.Settings.EnableAsync(CancellationToken.None);

        Assert.True(result.IsLocalBindingFailure);
        Assert.Equal(QuotaRefreshStatus.BindingUnavailable, context.Runtime.GetCurrentState()?.Status);
    }

    [Fact]
    public async Task StoppedRuntimeSetRejectsNewAccountOperations()
    {
        using var context = new AccountSettingsTestContext();
        var configuration = await AccountSettingsTestSupport.BindAndSetLocalAsync(context);
        var accountId = new QuotaAccountId(configuration.AccountId);
        Assert.False(await context.Runtimes.StopAllAsync());

        var rename = await context.Settings.UpdateAliasAsync(accountId, "Late", CancellationToken.None);
        var removal = await context.Settings.RemoveAsync(accountId, CancellationToken.None);
        var enrollment = await context.Enrollment.EnrollAsync(
            AccountBindingTestContext.Input,
            CancellationToken.None);

        Assert.True(rename.IsStorageFailure);
        Assert.True(removal.IsStorageFailure);
        Assert.True(enrollment.IsStorageFailure);
        Assert.NotNull(await context.Binding.LoadAsync());
    }
}
