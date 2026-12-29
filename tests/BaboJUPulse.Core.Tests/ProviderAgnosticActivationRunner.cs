using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

internal sealed record ProviderAgnosticActivationResult(
    string ProviderId,
    string? WindowKey,
    decimal? WindowValue,
    bool BankedResetsAreAbsent);

internal static class ProviderAgnosticActivationRunner
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    internal static async Task<ProviderAgnosticActivationResult> RunAsync()
    {
        var account = ProviderAgnosticActivationData.CreateAccount();
        var composition = CreateComposition(account);
        var (runtime, ready) = CreateRuntime(composition);
        using (runtime)
        {
            var key = new byte[32];
            var configuration = ProviderAgnosticActivationData.CreateConfiguration(account, key);
            var activation = await runtime.ActivateAsync(configuration, key, CancellationToken.None);
            Assert.Equal(QuotaActivationOutcome.Activated, activation);
            var state = await ready.WaitAsync(TimeSpan.FromSeconds(5));
            _ = await runtime.StopAsync();
            return CreateResult(state);
        }
    }

    private static FakeQuotaProviderComposition CreateComposition(QuotaAccount account)
    {
        var observation = ProviderAgnosticActivationData.CreateObservation(account);
        return new FakeQuotaProviderComposition
        {
            ProviderFactory = (_, _) => new FixedQuotaProvider(account.ProviderId, observation),
        };
    }

    private static ProviderAgnosticActivationResult CreateResult(QuotaAccountState state) =>
        new(
            state.Account.ProviderId.Value,
            state.Observation?.Windows[0].Key,
            state.Observation?.Windows[0].Value,
            state.Observation?.BankedResets is null);

    private static (AccountRuntime Runtime, Task<QuotaAccountState> Ready) CreateRuntime(
        FakeQuotaProviderComposition composition)
    {
        var ready = new TaskCompletionSource<QuotaAccountState>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var runtime = AccountRuntimeFactory.Create(
            new ManualTimeProvider(Start),
            QuotaRefreshPolicy.Default,
            composition,
            (state, _) =>
            {
                if (state?.Status == QuotaRefreshStatus.Ready)
                {
                    ready.TrySetResult(state);
                }
            });
        return (runtime, ready.Task);
    }

    private sealed class FixedQuotaProvider : IQuotaProvider
    {
        private readonly QuotaObservation _observation;

        internal FixedQuotaProvider(ProviderId providerId, QuotaObservation observation)
        {
            ProviderId = providerId;
            _observation = observation;
        }

        public ProviderId ProviderId { get; }

        public Task<QuotaReadResult> ReadQuotaAsync(
            QuotaAccount account,
            CancellationToken cancellationToken)
        {
            _ = account;
            _ = cancellationToken;
            return Task.FromResult(QuotaReadResult.Success(_observation));
        }
    }
}
