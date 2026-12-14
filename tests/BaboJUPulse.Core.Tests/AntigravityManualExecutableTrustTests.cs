using BaboJUPulse.Core.Quotas.Antigravity;

namespace BaboJUPulse.Core.Tests;

public sealed class AntigravityManualExecutableTrustTests
{
    [Fact]
    public void PinnedOfficialDigestResolvesOnlyToTheSupportedRelease()
    {
        var resolved = AntigravityManualCliConfiguration.TryResolveSupportedVersion(
            AntigravityManualCliConfiguration.OfficialExecutableSha256,
            out var version);

        Assert.True(resolved);
        Assert.Equal(AntigravityManualCliConfiguration.SupportedVersion, version);
    }

    [Theory]
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000")]
    [InlineData("not-a-digest")]
    [InlineData("")]
    public void UnknownOrMalformedDigestDoesNotResolveToASupportedRelease(string digest)
    {
        var resolved = AntigravityManualCliConfiguration.TryResolveSupportedVersion(
            digest,
            out var version);

        Assert.False(resolved);
        Assert.Empty(version);
    }
}
