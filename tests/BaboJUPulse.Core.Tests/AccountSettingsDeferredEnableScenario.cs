using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

internal sealed record DeferredEnableResult(
    AccountOperationResult Result,
    bool EnabledPersisted,
    bool RuntimeEnabled,
    QuotaRefreshStatus? CurrentStatus,
    int ProviderCalls);

internal static class AccountSettingsDeferredEnableScenario
{
    internal static async Task<DeferredEnableResult> RunAsync()
    {
        using var context = new AccountSettingsTestContext(
            new QuotaRefreshPolicy(cleanupGrace: TimeSpan.FromMilliseconds(100)));
        var provider = CreateBlockingProvider();
        await StartBlockedReadAsync(context, provider);
        var enable = context.Settings.EnableAsync(CancellationToken.None);
        await AdvanceToDeferralAsync(context);
        var result = await enable.WaitAsync(TimeSpan.FromSeconds(5));
        provider.ReleaseSuccess();
        var reloaded = await context.Binding.LoadAsync();

        return new DeferredEnableResult(
            result,
            reloaded?.Enabled ?? false,
            context.Runtime.IsEnabled,
            context.Runtime.GetCurrentState()?.Status,
            provider.Calls);
    }

    private static QuotaRefreshFakeProvider CreateBlockingProvider()
    {
        var account = ProviderAgnosticActivationData.CreateAccount();
        var provider = new QuotaRefreshFakeProvider(
            account.ProviderId,
            ProviderAgnosticActivationData.CreateObservation(account));
        provider.Blocks();
        return provider;
    }

    private static async Task StartBlockedReadAsync(
        AccountSettingsTestContext context,
        QuotaRefreshFakeProvider provider)
    {
        context.Composition.ProviderFactory = (_, _) => provider;
        var bind = await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None);
        Assert.True(bind.IsSuccess);
        await provider.WaitForCallsAsync(1);
        var configuration = await context.Binding.LoadAsync();
        Assert.NotNull(configuration);
        context.SetLocalAccount(configuration with { Enabled = false });
    }

    private static async Task AdvanceToDeferralAsync(AccountSettingsTestContext context)
    {
        await WaitForPendingTimerAsync(context, TimeSpan.FromSeconds(2));
        context.Advance(TimeSpan.FromSeconds(2));
        await WaitForPendingTimerAsync(context, TimeSpan.FromSeconds(2));
        context.Advance(TimeSpan.FromSeconds(2));
    }

    private static async Task WaitForPendingTimerAsync(AccountSettingsTestContext context, TimeSpan dueIn)
    {
        for (var attempt = 0; attempt < 1000; attempt++)
        {
            if (context.HasPendingTimer(dueIn))
            {
                return;
            }

            await Task.Delay(1);
        }

        throw new TimeoutException("The expected activation timer did not become observable.");
    }
}
