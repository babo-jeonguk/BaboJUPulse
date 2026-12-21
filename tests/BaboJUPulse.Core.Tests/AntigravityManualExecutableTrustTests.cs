using BaboJUPulse.Core.Quotas.Antigravity;

namespace BaboJUPulse.Core.Tests;

public sealed class AntigravityManualExecutableTrustTests
{
    [Theory]
    [InlineData(@"C:\Antigravity\antigravity.exe")]
    [InlineData(@"C:\Antigravity\agy.exe")]
    [InlineData(@"C:\Tools\ANTIGRAVITY.EXE")]
    [InlineData(@"C:/Tools/Agy.Exe")]
    public void ExpectedNewApprovalFileNamesAreAccepted(string path)
    {
        Assert.True(AntigravityManualCliConfiguration.IsExpectedExecutableName(path));
    }

    [Theory]
    [InlineData(@"C:\Antigravity\antigravity")]
    [InlineData(@"C:\Antigravity\agy.cmd")]
    [InlineData(@"C:\Antigravity\antigravity.bat")]
    [InlineData(@"C:\Antigravity\other.exe")]
    [InlineData(@"C:\Antigravity\antigravity.exe.cmd")]
    [InlineData("")]
    public void OtherNamesAndWrappersAreRejectedForNewApproval(string path)
    {
        Assert.False(AntigravityManualCliConfiguration.IsExpectedExecutableName(path));
    }

    [Fact]
    public void NewApprovalStoresPathAndPerSelectionDigestWithoutReleaseVersion()
    {
        var digest = AntigravityManualProviderTests.Digest;
        var settings = AntigravityManualCliConfiguration.CreateSettings(
            new AntigravityCliExecutableCheck(
                AntigravityCliRejection.None,
                AntigravityManualProviderTests.ExecutablePath,
                ObservedVersion: null,
                digest));

        Assert.Equal(
            AntigravityManualCliConfiguration.ManualMode,
            settings[AntigravityManualCliConfiguration.AcquisitionModeKey]);
        Assert.Equal(
            AntigravityManualProviderTests.ExecutablePath,
            settings[AntigravityManualCliConfiguration.ExecutablePathKey]);
        Assert.Equal(digest, settings[AntigravityManualCliConfiguration.ExecutableSha256Key]);
        Assert.DoesNotContain(AntigravityManualCliConfiguration.ExecutableVersionKey, settings.Keys);
        Assert.True(AntigravityManualCliConfiguration.TryReadManualSettings(
            settings,
            out var path,
            out var sha256));
        Assert.Equal(AntigravityManualProviderTests.ExecutablePath, path);
        Assert.Equal(digest, sha256);
    }

    [Fact]
    public void LegacyManualSettingsWithReleaseVersionRemainReadable()
    {
        var legacy = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [AntigravityManualCliConfiguration.AcquisitionModeKey] =
                AntigravityManualCliConfiguration.ManualMode,
            [AntigravityManualCliConfiguration.ExecutablePathKey] =
                AntigravityManualProviderTests.ExecutablePath,
            [AntigravityManualCliConfiguration.ExecutableSha256Key] =
                AntigravityManualProviderTests.Digest,
            [AntigravityManualCliConfiguration.ExecutableVersionKey] = "1.5.27",
            [AntigravityProviderComposition.CaptureGenerationKey] = Guid.NewGuid().ToString("D"),
            [AntigravityProviderComposition.CaptureContextKey] = Guid.NewGuid().ToString("D"),
        };

        Assert.True(AntigravityManualCliConfiguration.TryReadManualSettings(
            legacy,
            out var path,
            out var sha256));
        Assert.Equal(AntigravityManualProviderTests.ExecutablePath, path);
        Assert.Equal(AntigravityManualProviderTests.Digest, sha256);
    }

    [Theory]
    [InlineData("not-a-digest")]
    [InlineData("")]
    public void MissingOrMalformedSavedDigestIsRejected(string digest)
    {
        var settings = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [AntigravityManualCliConfiguration.AcquisitionModeKey] =
                AntigravityManualCliConfiguration.ManualMode,
            [AntigravityManualCliConfiguration.ExecutablePathKey] =
                AntigravityManualProviderTests.ExecutablePath,
            [AntigravityManualCliConfiguration.ExecutableSha256Key] = digest,
        };

        Assert.False(AntigravityManualCliConfiguration.TryReadManualSettings(
            settings,
            out _,
            out _));
    }

    [Fact]
    public void AcceptedCheckDoesNotRequireVersionMetadata()
    {
        var check = new AntigravityCliExecutableCheck(
            AntigravityCliRejection.None,
            AntigravityManualProviderTests.ExecutablePath,
            ObservedVersion: null,
            AntigravityManualProviderTests.Digest);

        Assert.True(check.IsAccepted);
    }
}
