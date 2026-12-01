namespace BaboJUPulse.Core.Tests;

public sealed class AccountRuntimeShutdownTests
{
    [Fact]
    public async Task DisposalDuringActivationDoesNotStartTheReplacementCoordinator()
    {
        var result = await AccountRuntimeShutdownScenario.RunAsync();

        Assert.False(result.EnabledAfterShutdown);
        Assert.Equal(0, result.ReplacementProviderCalls);
    }
}
