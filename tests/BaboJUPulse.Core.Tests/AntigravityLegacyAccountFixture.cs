using BaboJUPulse.Core.Providers.Antigravity;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

/// <summary>A collection with one **Account** of the earlier passive source.</summary>
internal sealed class AntigravityLegacyAccountFixture : IDisposable
{
    private readonly AccountStoreTestSupport.TempStore _store = new();

    internal AntigravityLegacyAccountFixture() => Capture = new AntigravityLegacyCapture(CaptureRoot);

    internal AntigravityLegacyCapture Capture { get; }

    internal List<string> Messages { get; } = [];

    internal string CaptureRoot => Path.Combine(_store.Directory, "capture");

    internal async Task<QuotaAccountId> SaveAsync(bool enabled = true)
    {
        Capture.Write();
        var configuration = Capture.Configuration(enabled);
        Assert.True((await _store.Store.AddAsync(configuration, CancellationToken.None)).IsSuccess);
        return new QuotaAccountId(configuration.AccountId);
    }

    internal async Task<IReadOnlyList<AccountConfiguration>> SavedAccountsAsync() =>
        (await _store.Store.LoadAsync(CancellationToken.None)).Accounts;

    internal AccountManager CreateManager() =>
        new(
            _store.Store,
            new InMemoryAccountKeyStore(),
            TimeProvider.System,
            TestProviders.Catalog,
            CreateCompositions(CaptureRoot),
            static (_, _, _) => { },
            Messages.Add);

    internal static async Task<bool> AddAsync(
        AccountManager manager,
        IReadOnlyDictionary<string, string> settings) =>
        (await manager.EnrollAsync(
            new ProviderId("antigravity"),
            new AccountEnrollmentRequest("Antigravity", consentGranted: true, settings),
            CancellationToken.None)).IsSuccess;

    public void Dispose() => _store.Dispose();

    private static IQuotaProviderComposition[] CreateCompositions(string captureRoot) =>
        [
            new AntigravityProviderComposition(
                TimeProvider.System,
                captureRoot,
                new FakeExecutableProbe(),
                new FakeCliRunner()),
        ];
}
