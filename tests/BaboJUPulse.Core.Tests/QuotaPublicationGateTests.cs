using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class QuotaPublicationGateTests
{
    [Fact]
    public void ReplacedGenerationCannotPublishAndInvalidationStopsTheCurrentGeneration()
    {
        var gate = new QuotaPublicationGate();
        var oldGeneration = QuotaPublicationGate.CreateGeneration();
        var newGeneration = QuotaPublicationGate.CreateGeneration();
        var state = new QuotaAccountState
        {
            Account = new QuotaAccount(
                QuotaAccountId.New(),
                new ProviderId("fake"),
                "Account",
                QuotaAuthorizationKind.DelegatedProviderLogin),
        };
        var published = new List<long?>();

        gate.Activate(oldGeneration);
        Assert.True(gate.TryPublishState(oldGeneration, state, item => published.Add(item.RuntimeGeneration)));

        gate.Activate(newGeneration);
        Assert.False(gate.TryPublishState(oldGeneration, state, item => published.Add(item.RuntimeGeneration)));
        Assert.True(gate.TryPublishState(newGeneration, state, item => published.Add(item.RuntimeGeneration)));

        gate.Invalidate();
        Assert.False(gate.TryPublishState(newGeneration, state, item => published.Add(item.RuntimeGeneration)));

        Assert.Equal(2, published.Count);
        Assert.All(published, generation => Assert.NotNull(generation));
        Assert.NotEqual(published[0], published[1]);
    }
}
