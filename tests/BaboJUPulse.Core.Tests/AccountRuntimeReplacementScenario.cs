using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

internal sealed record RuntimeReplacementResult(
    string? ActiveAlias,
    int ReplacementCalls,
    int ReplacementCallsBeforeRelease,
    int LateFirstAccountPublications,
    bool ReplacementStopTimedOut);

internal static class AccountRuntimeReplacementScenario
{
    internal static async Task<RuntimeReplacementResult> RunAsync()
    {
        var first = ProviderAgnosticActivationData.CreateAccount();
        var second = CreateSecondAccount(first);
        var firstProvider = CreateBlockingProvider(first);
        var secondProvider = CreateSecondProvider(second);
        var probe = new RuntimePublicationProbe(second.Alias);
        using var runtime = CreateRuntime(firstProvider, secondProvider, probe);
        await ActivateAsync(runtime, first);
        await firstProvider.WaitForCallsAsync(1);

        var secondActivation = ActivateAsync(runtime, second);
        await Task.Delay(TimeSpan.FromMilliseconds(2200));
        var replacementCallsBeforeRelease = secondProvider.Calls;
        firstProvider.ReleaseSuccess();
        await secondActivation.WaitAsync(TimeSpan.FromSeconds(10));
        await probe.SecondPublished.WaitAsync(TimeSpan.FromSeconds(5));
        await secondProvider.FirstCall.WaitAsync(TimeSpan.FromSeconds(5));
        var replacementCalls = secondProvider.Calls;

        var replacementStopTimedOut = await runtime.StopAsync();

        return new RuntimeReplacementResult(
            runtime.Account?.Alias,
            replacementCalls,
            replacementCallsBeforeRelease,
            probe.CountAliasAfterSecond(first.Alias),
            replacementStopTimedOut);
    }

    private static QuotaAccount CreateSecondAccount(QuotaAccount first) =>
        new(
            QuotaAccountId.New(),
            first.ProviderId,
            "second",
            first.AuthorizationKind);

    private static FixedTestQuotaProvider CreateSecondProvider(QuotaAccount second) =>
        new(
            second.ProviderId,
            ProviderAgnosticActivationData.CreateObservation(second));

    private static AccountRuntime CreateRuntime(
        QuotaRefreshFakeProvider firstProvider,
        FixedTestQuotaProvider secondProvider,
        RuntimePublicationProbe probe) =>
        AccountRuntimeFactory.Create(
            TimeProvider.System,
            CreatePolicy(),
            CreateComposition(firstProvider, secondProvider),
            probe.Publish);

    private static QuotaRefreshFakeProvider CreateBlockingProvider(QuotaAccount account)
    {
        var provider = new QuotaRefreshFakeProvider(
            account.ProviderId,
            ProviderAgnosticActivationData.CreateObservation(account));
        provider.Blocks();
        return provider;
    }

    private static FakeQuotaProviderComposition CreateComposition(
        QuotaRefreshFakeProvider firstProvider,
        FixedTestQuotaProvider secondProvider) =>
        new()
        {
            ProviderFactory = (configuration, _) =>
                configuration.Alias == "Fake account" ? firstProvider : secondProvider,
        };

    private static async Task ActivateAsync(AccountRuntime runtime, QuotaAccount account)
    {
        var key = new byte[32];
        var result = await runtime.ActivateAsync(
            ProviderAgnosticActivationData.CreateConfiguration(account, key),
            key,
            CancellationToken.None);
        Assert.Equal(QuotaActivationOutcome.Activated, result);
    }

    private static QuotaRefreshPolicy CreatePolicy() =>
        new(
            interval: TimeSpan.FromMinutes(10),
            staleAfter: TimeSpan.FromMinutes(30),
            minimumManualRefreshAge: TimeSpan.FromMinutes(2),
            readTimeout: TimeSpan.FromMilliseconds(100),
            cleanupGrace: TimeSpan.FromMilliseconds(100),
            activationCompletionGrace: TimeSpan.FromSeconds(10));

    private sealed class RuntimePublicationProbe
    {
        private readonly object _gate = new();
        private readonly List<string?> _aliases = [];
        private readonly TaskCompletionSource _secondPublished =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly string _secondAlias;

        internal RuntimePublicationProbe(string secondAlias) => _secondAlias = secondAlias;

        internal Task SecondPublished => _secondPublished.Task;

        internal void Publish(QuotaAccountState? state, bool enabled)
        {
            _ = enabled;
            lock (_gate)
            {
                _aliases.Add(state?.Account.Alias);
                if (state?.Account.Alias == _secondAlias)
                {
                    _secondPublished.TrySetResult();
                }
            }
        }

        internal int CountAliasAfterSecond(string alias)
        {
            lock (_gate)
            {
                var secondIndex = _aliases.FindIndex(candidate => candidate == _secondAlias);
                if (secondIndex < 0)
                {
                    return 0;
                }

                var count = 0;
                for (var index = secondIndex + 1; index < _aliases.Count; index++)
                {
                    if (_aliases[index] == alias)
                    {
                        count++;
                    }
                }

                return count;
            }
        }
    }
}
