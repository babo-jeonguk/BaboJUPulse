namespace BaboJUPulse.Core.Tests;

public sealed class AccountRuntimeLifecycleTests
{
    [Fact]
    public async Task ReplacementActivationWaitsForThePreviousCoordinatorAfterATimeout()
    {
        var result = await AccountRuntimeReplacementScenario.RunAsync();

        Assert.Equal("second", result.ActiveAlias);
        Assert.Equal(0, result.ReplacementCallsBeforeRelease);
        Assert.True(result.ReplacementCalls >= 1);
        Assert.Equal(0, result.LateFirstAccountPublications);
        Assert.False(result.ReplacementStopTimedOut);
    }

    [Fact]
    public async Task RepeatedStopAfterDisposalKeepsTheTimedOutResult()
    {
        var result = await AccountRuntimeDisposalScenario.RunAsync();

        Assert.True(result.FirstTimedOut);
        Assert.True(result.RepeatedTimedOut);
    }

    [Fact]
    public async Task RemovedAccountRetainsItsReadWithoutBlockingANewAccount()
    {
        var result = await AccountRuntimeRetiredReadScenario.RunAsync();

        Assert.True(result.OldRuntimeDeferred);
        Assert.Equal(1, result.EnrollmentReadsWhileRunning);
        Assert.True(result.NewEnrollmentSucceededWhileRunning);
        Assert.Equal(1, result.EnrollmentReadsAfterCompletion);
    }
}
