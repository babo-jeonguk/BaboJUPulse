using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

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
        using var context = new AccountSettingsTestContext();
        var provider = CreateBlockingProvider();
        await StartBlockedReadAsync(context, provider);
        var timersBefore = context.TimersCreated;
        var enable = context.Settings.EnableAsync(CancellationToken.None);
        await AdvanceToDeferralAsync(context, timersBefore);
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
        context.Runtime.SetLocalAccount(configuration with { Enabled = false });
    }

    private static async Task AdvanceToDeferralAsync(AccountSettingsTestContext context, int timersBefore)
    {
        await WaitForTimersAsync(context, timersBefore + 1);
        context.Advance(TimeSpan.FromSeconds(2));
        await WaitForTimersAsync(context, timersBefore + 2);
        context.Advance(TimeSpan.FromSeconds(2));
    }

    private static async Task WaitForTimersAsync(AccountSettingsTestContext context, int count)
    {
        for (var attempt = 0; attempt < 1000; attempt++)
        {
            if (context.TimersCreated >= count)
            {
                return;
            }

            await Task.Delay(1);
        }

        throw new TimeoutException("The activation timers did not become observable.");
    }
}
