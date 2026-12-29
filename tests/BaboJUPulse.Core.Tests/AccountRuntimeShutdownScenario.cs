using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

internal sealed record RuntimeShutdownResult(bool EnabledAfterShutdown, int ReplacementProviderCalls);

internal static class AccountRuntimeShutdownScenario
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    internal static async Task<RuntimeShutdownResult> RunAsync()
    {
        var firstAccount = CreateAccount("first");
        var secondAccount = CreateAccount("second");
        var firstProvider = new QuotaRefreshFakeProvider(
            firstAccount.ProviderId,
            ProviderAgnosticActivationData.CreateObservation(firstAccount));
        firstProvider.Blocks();
        var secondProvider = new FixedTestQuotaProvider(
            secondAccount.ProviderId,
            ProviderAgnosticActivationData.CreateObservation(secondAccount));
        var composition = CreateComposition(firstAccount, firstProvider, secondProvider);
        var runtime = CreateRuntime(composition);
        using (runtime)
        {
            var firstKey = new byte[32];
            var firstConfiguration = ProviderAgnosticActivationData.CreateConfiguration(firstAccount, firstKey);
            var firstActivation = await runtime.ActivateAsync(
                firstConfiguration,
                firstKey,
                CancellationToken.None);
            Assert.Equal(QuotaActivationOutcome.Activated, firstActivation);
            await firstProvider.WaitForCallsAsync(1);

            var secondKey = new byte[32];
            var secondConfiguration = ProviderAgnosticActivationData.CreateConfiguration(secondAccount, secondKey);
            var secondActivation = runtime.ActivateAsync(
                secondConfiguration,
                secondKey,
                CancellationToken.None);
            await Task.Delay(100);
            runtime.Dispose();
            firstProvider.ReleaseSuccess();
            await secondActivation.WaitAsync(TimeSpan.FromSeconds(10));

            return new RuntimeShutdownResult(runtime.IsEnabled, secondProvider.Calls);
        }
    }

    private static QuotaAccount CreateAccount(string suffix) =>
        new(
            QuotaAccountId.New(),
            new ProviderId("fake"),
            suffix,
            QuotaAuthorizationKind.DelegatedProviderLogin);

    private static FakeQuotaProviderComposition CreateComposition(
        QuotaAccount firstAccount,
        QuotaRefreshFakeProvider firstProvider,
        FixedTestQuotaProvider secondProvider) =>
        new()
        {
            ProviderFactory = (configuration, _) =>
                configuration.AccountId == firstAccount.AccountId.Value
                    ? firstProvider
                    : secondProvider,
        };

    private static AccountRuntime CreateRuntime(FakeQuotaProviderComposition composition) =>
        AccountRuntimeFactory.Create(
            new ManualTimeProvider(Start),
            QuotaRefreshPolicy.Default,
            composition,
            (_, _) => { });
}
