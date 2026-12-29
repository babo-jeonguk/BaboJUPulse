using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

/// <summary>Creates the fake providers that a manager under test activates.</summary>
internal sealed class ManagedReads
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    internal bool Block { get; init; }

    internal ManualTimeProvider Clock { get; } = new(Start);

    /// <summary>The provider of the last activated **Account**.</summary>
    internal QuotaRefreshFakeProvider? Provider { get; private set; }

    internal FakeQuotaProviderComposition CreateComposition(string providerId) =>
        new() { ProviderId = new ProviderId(providerId), ProviderFactory = CreateProvider };

    internal static AccountManager CreateManager(
        AccountBindingTestContext binding,
        IReadOnlyList<IQuotaProviderComposition> compositions,
        IDisposable? ownership,
        TimeProvider? clock = null) =>
        new(
            binding.Store,
            binding.Keys,
            clock ?? new ManualTimeProvider(Start),
            TestProviders.Catalog,
            compositions,
            (_, _, _) => { },
            _ => { },
            ownership);

    private QuotaRefreshFakeProvider CreateProvider(AccountConfiguration configuration, IQuotaBindingVerifier verifier)
    {
        var account = configuration.CreateQuotaAccount();
        var provider = new QuotaRefreshFakeProvider(
            account.ProviderId,
            ProviderAgnosticActivationData.CreateObservation(account));
        if (Block)
        {
            provider.Blocks();
        }

        Provider = provider;
        return provider;
    }
}
