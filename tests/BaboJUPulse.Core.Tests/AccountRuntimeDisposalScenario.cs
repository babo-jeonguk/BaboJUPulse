using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

internal sealed record RuntimeDisposalStopResult(bool FirstTimedOut, bool RepeatedTimedOut);

internal static class AccountRuntimeDisposalScenario
{
    internal static async Task<RuntimeDisposalStopResult> RunAsync()
    {
        var account = ProviderAgnosticActivationData.CreateAccount();
        var provider = CreateBlockingProvider(account);
        var composition = new FakeQuotaProviderComposition
        {
            ProviderFactory = (_, _) => provider,
        };
        var runtime = AccountRuntimeFactory.Create(
            TimeProvider.System,
            CreatePolicy(),
            composition,
            (_, _) => { });
        try
        {
            await ActivateAsync(runtime, account);
            await provider.WaitForCallsAsync(1);

            var first = await runtime.StopAsync();
            runtime.Dispose();
            var repeated = await runtime.StopAsync();
            provider.ReleaseSuccess();
            return new RuntimeDisposalStopResult(first, repeated);
        }
        finally
        {
            provider.ReleaseSuccess();
            runtime.Dispose();
        }
    }

    private static QuotaRefreshFakeProvider CreateBlockingProvider(QuotaAccount account)
    {
        var provider = new QuotaRefreshFakeProvider(
            account.ProviderId,
            ProviderAgnosticActivationData.CreateObservation(account));
        provider.Blocks();
        return provider;
    }

    private static async Task ActivateAsync(AccountRuntime runtime, QuotaAccount account)
    {
        var key = new byte[32];
        var activation = await runtime.ActivateAsync(
            ProviderAgnosticActivationData.CreateConfiguration(account, key),
            key,
            CancellationToken.None);
        Assert.Equal(QuotaActivationOutcome.Activated, activation);
    }

    private static QuotaRefreshPolicy CreatePolicy() =>
        new(
            interval: TimeSpan.FromMinutes(10),
            staleAfter: TimeSpan.FromMinutes(30),
            minimumManualRefreshAge: TimeSpan.FromMinutes(2),
            readTimeout: TimeSpan.FromMilliseconds(100),
            cleanupGrace: TimeSpan.FromMilliseconds(100));
}
