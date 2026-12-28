using BaboJUPulse.Core.Presentation.Enrollment;

namespace BaboJUPulse.Core.Tests;

public sealed class AddAccountInvocationGateTests
{
    [Fact]
    public void OverlappingRequestsShareOneGateAndSettlementAllowsAFreshRequest()
    {
        var gate = new AddAccountInvocationGate();

        Assert.True(gate.TryEnter());
        Assert.True(gate.IsActive);
        Assert.False(gate.TryEnter());
        Assert.True(gate.IsActive);

        gate.Exit();
        Assert.False(gate.IsActive);
        Assert.True(gate.TryEnter());
        gate.Exit();
        Assert.False(gate.IsActive);

        gate.Exit();
        Assert.True(gate.TryEnter());
        gate.Exit();
    }
}
