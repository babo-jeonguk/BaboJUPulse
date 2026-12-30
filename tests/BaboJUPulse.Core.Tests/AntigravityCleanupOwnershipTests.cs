using BaboJUPulse.Core.Providers.Antigravity;

namespace BaboJUPulse.Core.Tests;

public sealed class AntigravityCleanupOwnershipTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("babojupulse-antigravity-capture-");

    [Fact]
    public async Task RemovalDeletesOnlyTheNamedCapture()
    {
        var capture = new AntigravityLegacyCapture(_root.FullName);
        var other = new AntigravityLegacyCapture(_root.FullName);
        capture.Write();
        other.Write();

        Assert.True(await RemoveAsync(capture.Settings));

        Assert.False(Directory.Exists(capture.Paths.GenerationDirectory));
        Assert.True(File.Exists(other.Paths.SnapshotPath));
        Assert.True(await RemoveAsync(capture.Settings));
    }

    [Theory]
    [InlineData(AntigravityProviderComposition.CaptureGenerationKey)]
    [InlineData(AntigravityProviderComposition.CaptureContextKey)]
    public async Task RemovalWithAnIncompleteReferenceKeepsTheCapture(string missingKey)
    {
        var capture = new AntigravityLegacyCapture(_root.FullName);
        capture.Write();
        var settings = capture.Settings;
        settings.Remove(missingKey);

        Assert.False(await RemoveAsync(settings));
        Assert.True(File.Exists(capture.Paths.SnapshotPath));
    }

    public void Dispose() => _root.Delete(recursive: true);

    private Task<bool> RemoveAsync(Dictionary<string, string> settings) =>
        new AntigravityProviderComposition(TimeProvider.System, _root.FullName)
            .RemoveLocalStateAsync(settings, CancellationToken.None);
}
