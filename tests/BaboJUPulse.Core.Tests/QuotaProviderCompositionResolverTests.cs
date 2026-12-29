using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class QuotaProviderCompositionResolverTests
{
    [Fact]
    public void ResolvesTheSavedProviderIdentifierWithoutProviderBranching()
    {
        var codex = new NamedComposition("codex");
        var openCode = new NamedComposition("opencode-go");
        var resolver = new QuotaProviderCompositionResolver([codex, openCode]);

        Assert.Same(openCode, resolver.Find(new ProviderId("opencode-go")));
        Assert.Same(codex, resolver.Find(new ProviderId("codex")));
        Assert.Null(resolver.Find(new ProviderId("unknown")));
        Assert.Equal(2, resolver.Compositions.Count);
    }

    [Fact]
    public void DuplicateProviderIdentifiersAreRejected()
    {
        Assert.Throws<ArgumentException>(() => new QuotaProviderCompositionResolver(
            [new NamedComposition("codex"), new NamedComposition("codex")]));
    }

    private sealed class NamedComposition : IQuotaProviderComposition
    {
        internal NamedComposition(string providerId) => ProviderId = new ProviderId(providerId);

        public ProviderId ProviderId { get; }

        public Task<QuotaEnrollmentResult> EnrollAsync(
            AccountEnrollmentRequest request,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public IQuotaProvider CreateProvider(
            AccountConfiguration configuration,
            IQuotaBindingVerifier bindingVerifier) =>
            throw new NotSupportedException();
    }
}
