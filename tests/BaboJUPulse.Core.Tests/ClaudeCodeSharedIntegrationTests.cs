namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeSharedIntegrationTests
{
    [Fact]
    public async Task RealCompositionEnrollsWaitsForDataAndPreservesValueAgeAcrossRestart()
    {
        var result = await ClaudeCodeSharedIntegrationScenario.RunAsync();

        Assert.True(result.EnrollmentSucceeded);
        Assert.True(result.ConfigurationPersisted);
        Assert.True(result.WaitingBeforeData);
        Assert.True(result.ReadyAfterData);
        Assert.True(result.RestartPreservedValueAge);
        Assert.Equal(2, result.WindowCount);
    }
}
