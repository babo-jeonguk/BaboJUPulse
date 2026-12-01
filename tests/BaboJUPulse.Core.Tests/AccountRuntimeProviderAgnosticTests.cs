namespace BaboJUPulse.Core.Tests;

public sealed class AccountRuntimeProviderAgnosticTests
{
    [Fact]
    public async Task SharedActivationPathUsesTheInjectedProviderComposition()
    {
        var result = await ProviderAgnosticActivationRunner.RunAsync();

        Assert.Equal("fake", result.ProviderId);
        Assert.Equal("arbitrary-window", result.WindowKey);
        Assert.Equal(17m, result.WindowValue);
        Assert.True(result.BankedResetsAreAbsent);
    }
}
