using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

internal sealed record RemovalSafeRetryResult(
    AccountOperationResult First,
    AccountOperationResult Second,
    int KeysAfterFirst,
    bool ConfigurationAfterFirst,
    int KeysAfterSecond,
    bool ConfigurationAfterSecond);

internal static class AccountRemovalSafeRetryScenario
{
    internal static async Task<RemovalSafeRetryResult> RunAsync()
    {
        using var context = new AccountSettingsTestContext(CreatePolicy(), TimeProvider.System);
        var provider = CreateBlockingProvider();
        await BindBlockedAsync(context, provider);

        var first = await context.Settings.RemoveAsync(CancellationToken.None);
        var keysAfterFirst = context.Binding.Keys.Count;
        var configurationAfterFirst = await context.Binding.LoadAsync() is not null;

        provider.ReleaseSuccess();
        await WaitForReleaseAsync(context);
        var second = await context.Settings.RemoveAsync(CancellationToken.None);
        return new RemovalSafeRetryResult(
            first,
            second,
            keysAfterFirst,
            configurationAfterFirst,
            context.Binding.Keys.Count,
            await context.Binding.LoadAsync() is not null);
    }

    private static async Task BindBlockedAsync(
        AccountSettingsTestContext context,
        QuotaRefreshFakeProvider provider)
    {
        context.Composition.ProviderFactory = (_, _) => provider;
        Assert.True((await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None)).IsSuccess);
        await provider.WaitForCallsAsync(1);
    }

    private static QuotaRefreshPolicy CreatePolicy() =>
        new(
            interval: TimeSpan.FromMinutes(10),
            staleAfter: TimeSpan.FromMinutes(30),
            minimumManualRefreshAge: TimeSpan.FromMinutes(2),
            readTimeout: TimeSpan.FromMilliseconds(100),
            cleanupGrace: TimeSpan.FromMilliseconds(100),
            activationCompletionGrace: TimeSpan.FromMilliseconds(100));

    private static QuotaRefreshFakeProvider CreateBlockingProvider()
    {
        var account = ProviderAgnosticActivationData.CreateAccount();
        var provider = new QuotaRefreshFakeProvider(
            account.ProviderId,
            ProviderAgnosticActivationData.CreateObservation(account));
        provider.Blocks();
        return provider;
    }

    private static async Task WaitForReleaseAsync(AccountSettingsTestContext context)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (await context.Runtime.PrepareForEnrollmentAsync(CancellationToken.None))
            {
                return;
            }

            await Task.Delay(10);
        }
    }
}
