using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountRuntimeActivationGateTests
{
    [Fact]
    public async Task ReplacementStartsOnlyAfterThePreviousReadCompletesWithinTheGrace()
    {
        var result = await AccountRuntimeActivationGateScenario.RunAsync(
            ActivationGateCase.CompletedWithinGrace);

        Assert.NotNull(result.Activation);
        Assert.Equal(QuotaActivationOutcome.Activated, result.Activation);
        Assert.True(result.StopTimedOut);
        Assert.Equal(0, result.SecondCallsBeforeRelease);
        Assert.True(result.SecondCalls >= 1);
        Assert.Equal(1, result.MaxConcurrent);
        Assert.False(result.FirstInFlightWhenSecondStarted);
        Assert.True(result.RuntimeEnabled);
    }

    [Fact]
    public async Task NonCooperativeTimeoutDefersActivationWithoutStartingAReplacementRead()
    {
        var result = await AccountRuntimeActivationGateScenario.RunAsync(
            ActivationGateCase.NonCooperativeTimeout);

        Assert.NotNull(result.Activation);
        Assert.Equal(QuotaActivationOutcome.Deferred, result.Activation);
        Assert.True(result.StopTimedOut);
        Assert.Equal(0, result.SecondCalls);
        Assert.Equal(1, result.MaxConcurrent);
        Assert.True(result.FirstStillInFlight);
        Assert.Equal(QuotaRefreshStatus.ActivationDeferred, result.LastStatus);
        Assert.Equal(QuotaRefreshStatus.ActivationDeferred, result.CurrentStatus);
        Assert.False(result.RuntimeEnabled);
    }

    [Fact]
    public async Task CancellationDuringTheBoundedWaitStopsActivationWithoutAReplacementRead()
    {
        var result = await AccountRuntimeActivationGateScenario.RunAsync(
            ActivationGateCase.Canceled);

        Assert.Null(result.Activation);
        Assert.IsAssignableFrom<OperationCanceledException>(result.Cancellation);
        Assert.True(result.StopTimedOut);
        Assert.Equal(0, result.SecondCalls);
        Assert.Equal(1, result.MaxConcurrent);
        Assert.True(result.FirstStillInFlight);
        Assert.False(result.RuntimeEnabled);
    }
}
