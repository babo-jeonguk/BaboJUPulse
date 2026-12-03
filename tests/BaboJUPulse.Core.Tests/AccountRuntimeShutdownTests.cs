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

    [Fact]
    public async Task TimedOutStopKeepsOwnershipUntilTheReadAndItsLeaseFinish()
    {
        var result = await AccountRuntimeStopCompletionScenario.RunAsync();

        Assert.True(result.TimedOut);
        Assert.False(result.CompletionBeforeRelease);
        Assert.True(result.CompletionAfterRelease);
        Assert.True(result.SlotReleasedAfterCompletion);
    }

    [Fact]
    public async Task AdmittedWorkCannotStartAReadThatOutlivesTheShutdownDrain()
    {
        var result = await AccountRuntimeStopCompletionScenario.RunAdmittedRuntimeAsync();

        Assert.False(result.CompletedBeforeRelease);
        Assert.True(result.CompletedAfterRelease);
        Assert.True(result.SlotReleasedAfterCompletion);
    }
}
