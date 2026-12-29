using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

/// <summary>
/// One account manager over a real store in a temporary directory, an in-memory key
/// store, and fake provider compositions.
/// </summary>
internal sealed class AccountManagerTestContext : IDisposable
{
    private readonly AccountBindingTestContext _binding = new();

    internal AccountManagerTestContext(params string[] supportedProviders)
        : this(new ManagedReads(), null, supportedProviders)
    {
    }

    internal AccountManagerTestContext(ManagedReads reads, IDisposable? ownership, params string[] supportedProviders)
    {
        Reads = reads;
        Compositions = [.. supportedProviders.Select(reads.CreateComposition)];
        Manager = ManagedReads.CreateManager(_binding, Compositions, ownership, reads.Clock);
    }

    internal IReadOnlyList<FakeQuotaProviderComposition> Compositions { get; }

    internal AccountManager Manager { get; }

    internal ManagedReads Reads { get; }

    internal LocalAccountStore Store => _binding.Store;

    internal void WriteUnreadableStore() => _binding.WriteUnreadableStore();

    internal Task<AccountOperationResult> TryEnrollAsync(string providerId, string alias) =>
        Manager.EnrollAsync(new ProviderId(providerId), Request(alias), CancellationToken.None);

    internal async Task<QuotaAccountId> EnrollAsync(string providerId, string alias)
    {
        var result = await TryEnrollAsync(providerId, alias);
        Assert.True(result.IsSuccess);
        return result.AccountId ?? throw new InvalidOperationException("Enrollment did not return its account.");
    }

    internal async Task MarkCleanupPendingAsync(QuotaAccountId accountId)
    {
        var saved = (await Store.LoadAsync(CancellationToken.None)).Accounts
            .Single(account => account.AccountId == accountId.Value);
        var pending = saved with
        {
            PendingCleanupTargets = [AccountKeyTarget.Create(saved.ProviderId, saved.AccountId, saved.BindingKeyId)],
        };
        Assert.True((await Store.UpdateAsync(pending, CancellationToken.None)).IsSuccess);
    }

    internal static AccountEnrollmentRequest Request(string alias) =>
        new(alias, consentGranted: true, new Dictionary<string, string>(StringComparer.Ordinal));

    public void Dispose()
    {
        Reads.Provider?.ReleaseSuccess();
        Manager.Dispose();
        _binding.Dispose();
    }
}
