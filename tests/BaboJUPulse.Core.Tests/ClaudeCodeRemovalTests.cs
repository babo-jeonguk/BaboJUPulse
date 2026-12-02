namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeRemovalTests
{
    [Fact]
    public async Task RemovalDeletesCaptureGenerationConfigurationAndKeyAndOldCommandIsNoOp()
    {
        var result = await ClaudeCodeRemovalScenario.RunRemovalAsync();

        Assert.True(result.Removed);
        Assert.True(result.ConfigurationGone);
        Assert.True(result.KeyGone);
        Assert.True(result.MarkerGone);
        Assert.True(result.SnapshotGone);
        Assert.True(result.OldCommandNoOp);
    }

    [Fact]
    public async Task CleanupFailureRetainsTheGenerationReferenceAndRetryRemovesIt()
    {
        var result = await ClaudeCodeRemovalScenario.RunCleanupFailureAsync();

        Assert.True(result.FirstCleanupIncomplete);
        Assert.True(result.ConfigurationRetained);
        Assert.True(result.MarkerRetained);
        Assert.True(result.RetryRemoved);
    }
}
