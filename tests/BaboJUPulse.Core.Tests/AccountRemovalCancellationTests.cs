using BaboJUPulse.Core.SharedDomain.Accounts;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountRemovalCancellationTests
{
    [Fact]
    public async Task CanceledLocalCleanupKeepsARecoverableRecordAndAnotherAccountUntouched()
    {
        var result = await AccountRemovalCancellationScenario.RunCanceledLocalCleanupAsync();

        Assert.True(result.CleanupThrew);
        Assert.Equal(2, result.AccountsAfterFailure);
        Assert.Equal(2, result.KeysAfterFailure);
        Assert.True(result.SecondAccountPresentAfterFailure);
        Assert.True(result.RetrySucceeded);
        Assert.Equal(1, result.AccountsAfterRetry);
        Assert.True(result.SecondAccountPresentAfterRetry);
        Assert.Equal(1, result.KeysAfterRetry);
    }

    [Fact]
    public async Task AnAlreadyCanceledTokenDoesNotClaimSuccessAfterVerifiedCleanup()
    {
        var result = await AccountRemovalCancellationScenario.RunAlreadyCanceledTokenAsync();

        Assert.NotNull(result.Cancellation);
        Assert.False(result.RecordAfterCancellation);
        Assert.Equal(0, result.KeysAfterCancellation);
        Assert.True(result.RetrySucceeded);
        Assert.False(result.RecordAfterRetry);
    }

    [Fact]
    public async Task DeferredRollbackRetainsANewerBindingWrittenDuringActivation()
    {
        var result = await AccountRemovalCancellationScenario.RunNewerBindingRollbackAsync();

        Assert.True(result.CleanupIncomplete);
        Assert.Equal(result.NewerBindingKeyId, result.PersistedBindingKeyId);
        Assert.Equal(result.NewerBindingFingerprint, result.PersistedBindingFingerprint);
    }
}
