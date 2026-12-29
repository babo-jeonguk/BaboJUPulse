using BaboJUPulse.Core.Providers.Antigravity;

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
    public void UnexpectedFileNameFailsClosedBeforeInspection()
    {
        const string path = @"C:\Antigravity\other.exe";
        var probe = new FakeExecutableProbe { CanonicalPath = path };
        var gate = new AntigravityManualExecutableGate(path, probe);

        Assert.Null(gate.InspectApproved());
        Assert.Equal(0, probe.Inspections);
    }

    [Fact]
    public void NewApprovalStoresPathWithoutDigestOrReleaseVersion()
    {
        var settings = AntigravityManualCliConfiguration.CreateSettings(
            new AntigravityCliExecutableCheck(
                AntigravityCliRejection.None,
                AntigravityManualProviderTests.ExecutablePath,
                ObservedVersion: null));

        Assert.Equal(
            AntigravityManualCliConfiguration.ManualMode,
            settings[AntigravityManualCliConfiguration.AcquisitionModeKey]);
        Assert.Equal(
            AntigravityManualProviderTests.ExecutablePath,
            settings[AntigravityManualCliConfiguration.ExecutablePathKey]);
        Assert.DoesNotContain(AntigravityManualCliConfiguration.ExecutableSha256Key, settings.Keys);
        Assert.DoesNotContain(AntigravityManualCliConfiguration.ExecutableVersionKey, settings.Keys);
        Assert.True(AntigravityManualCliConfiguration.TryReadManualSettings(
            settings,
            out var path));
        Assert.Equal(AntigravityManualProviderTests.ExecutablePath, path);
    }

    [Fact]
    public void EarlierSettingsWithDigestAndReleaseVersionRemainReadable()
    {
        var legacy = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [AntigravityManualCliConfiguration.AcquisitionModeKey] =
                AntigravityManualCliConfiguration.ManualMode,
            [AntigravityManualCliConfiguration.ExecutablePathKey] =
                AntigravityManualProviderTests.ExecutablePath,
            [AntigravityManualCliConfiguration.ExecutableSha256Key] = new string('a', 64),
            [AntigravityManualCliConfiguration.ExecutableVersionKey] = "1.5.27",
            [AntigravityProviderComposition.CaptureGenerationKey] = Guid.NewGuid().ToString("D"),
            [AntigravityProviderComposition.CaptureContextKey] = Guid.NewGuid().ToString("D"),
        };

        Assert.True(AntigravityManualCliConfiguration.TryReadManualSettings(
            legacy,
            out var path));
        Assert.Equal(AntigravityManualProviderTests.ExecutablePath, path);
    }

    [Fact]
    public void AcceptedCheckDoesNotRequireVersionMetadata()
    {
        var check = new AntigravityCliExecutableCheck(
            AntigravityCliRejection.None,
            AntigravityManualProviderTests.ExecutablePath,
            ObservedVersion: null);

        Assert.True(check.IsAccepted);
    }
}
