using System.Text;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.OpenCodeGo;

namespace BaboJUPulse.Core.Tests;

/// <summary>
/// One account manager over a real store and one fake provider that needs a key from the
/// user.
/// </summary>
internal sealed class KeyAccountTestContext : IDisposable
{
    private readonly AccountBindingTestContext _binding = new();
    private readonly ManagedReads _reads = new();

    internal KeyAccountTestContext(string? providerId = null)
    {
        Provider = new KeyProviderComposition(_reads.CreateComposition(providerId ?? OpenCodeGoProvider.ProviderId.Value));
        Manager = ManagedReads.CreateManager(_binding, [Provider], ownership: null);
    }

    internal KeyProviderComposition Provider { get; }

    internal AccountManager Manager { get; }

    internal void WriteUnreadableStore() => _binding.WriteUnreadableStore();

    internal async Task<QuotaAccountId> EnrollAsync(string alias, string key)
    {
        var result = await Manager.EnrollAsync(
            Provider.ProviderId,
            AccountManagerTestContext.Request(alias),
            Encoding.UTF8.GetBytes(key),
            CancellationToken.None);
        return result.AccountId ?? throw new InvalidOperationException("The test enrollment failed.");
    }

    internal async Task<IReadOnlyList<AccountConfiguration>> SavedAsync() =>
        (await Manager.ReadSavedCollectionAsync(CancellationToken.None)).Accounts;

    public void Dispose()
    {
        Manager.Dispose();
        _binding.Dispose();
    }
}

/// <summary>A provider that records each key it receives and answers as told.</summary>
internal sealed class KeyProviderComposition(FakeQuotaProviderComposition inner)
    : IProviderSecretComposition, IUserSuppliedKeyEnrollment, IProviderLocalStateCleanup
{
    private readonly List<string> _keys = [];

    /// <summary>Replaces the successful answer of the next enrollments.</summary>
    internal Task<QuotaEnrollmentResult>? Answer { get; set; }

    internal IReadOnlyList<string> Keys => _keys;

    public ProviderId ProviderId => inner.ProviderId;

    /// <summary>The answer of a removal that asks for the provider's own cleanup.</summary>
    internal Task<bool> Cleanup { get; set; } = Task.FromResult(true);

    internal static QuotaEnrollmentResult Failure(QuotaFailureKind kind) =>
        QuotaEnrollmentResult.Failed(new QuotaReadFailure(kind));

    internal void Fail(QuotaFailureKind kind = QuotaFailureKind.Transient) => Answer = Task.FromResult(Failure(kind));

    internal void Throw(Exception exception) => Answer = Task.FromException<QuotaEnrollmentResult>(exception);

    public Task<QuotaEnrollmentResult> EnrollAsync(
        AccountEnrollmentRequest request,
        ReadOnlyMemory<byte> providerSecret,
        CancellationToken cancellationToken)
    {
        _keys.Add(Encoding.UTF8.GetString(providerSecret.Span));
        return Answer ?? Task.FromResult(QuotaEnrollmentResult.Success(new QuotaEnrollment(
            ProviderId,
            QuotaAuthorizationKind.UserSuppliedKey,
            new QuotaSource("Fake provider", "1.0", QuotaDeliveryMode.OnDemand),
            QuotaBindingMaterial.FromStableParts("fake", request.Alias),
            "Fake plan",
            request.ProviderSettings)));
    }

    public Task<QuotaEnrollmentResult> EnrollAsync(
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken) =>
        throw new InvalidOperationException("This provider needs a key.");

    public Task<bool> RemoveLocalStateAsync(
        IReadOnlyDictionary<string, string> providerSettings,
        CancellationToken cancellationToken) =>
        Cleanup;

    public IQuotaProvider CreateProvider(
        AccountConfiguration configuration,
        IQuotaBindingVerifier bindingVerifier) =>
        inner.CreateProvider(configuration, bindingVerifier);

    public IQuotaProvider CreateProvider(
        AccountConfiguration configuration,
        IQuotaBindingVerifier bindingVerifier,
        IProviderSecretReader providerSecretReader) =>
        inner.CreateProvider(configuration, bindingVerifier);
}
