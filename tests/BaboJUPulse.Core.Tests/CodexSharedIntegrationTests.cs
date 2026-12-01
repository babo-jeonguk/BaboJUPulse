namespace BaboJUPulse.Core.Tests;

public sealed class CodexSharedIntegrationTests
{
    [Fact]
    public async Task RealCodexCompositionEnrollsAndActivatesThroughSharedWorkflows()
    {
        var result = await CodexSharedIntegrationScenario.RunAsync();

        Assert.True(result.EnrollmentSucceeded);
        Assert.True(result.ConfigurationPersisted);
        Assert.Equal(1, result.ProtectedEntryCount);
        Assert.Equal(3, result.WindowCount);
        Assert.Equal(2, result.BankedResetCount);
    }
}
