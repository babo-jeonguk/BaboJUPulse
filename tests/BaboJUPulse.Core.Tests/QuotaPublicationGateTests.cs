using BaboJUPulse.Core.Accounts;

namespace BaboJUPulse.Core.Tests;

public sealed class QuotaPublicationGateTests
{
    [Fact]
    public void ReplacedGenerationCannotPublishAndInvalidationStopsTheCurrentGeneration()
    {
        var gate = new QuotaPublicationGate();
        var oldGeneration = QuotaPublicationGate.CreateGeneration();
        var newGeneration = QuotaPublicationGate.CreateGeneration();
        var sink = new List<int>();

        gate.Activate(oldGeneration);
        Assert.True(gate.TryPublish(oldGeneration, () => sink.Add(1)));

        gate.Activate(newGeneration);
        Assert.False(gate.TryPublish(oldGeneration, () => sink.Add(2)));
        Assert.True(gate.TryPublish(newGeneration, () => sink.Add(3)));

        gate.Invalidate();
        Assert.False(gate.TryPublish(newGeneration, () => sink.Add(4)));

        Assert.Equal([1, 3], sink);
    }
}
