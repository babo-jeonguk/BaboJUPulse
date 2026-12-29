using BaboJUPulse.Core.Providers.ClaudeCode;
using BaboJUPulse.Core.Providers.Shared.PassiveCapture;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeCleanupOwnershipTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("babojupulse-claude-capture-");

    [Fact]
    public async Task RemovalDeletesOnlyTheNamedCapture()
    {
        var capture = new ClaudeCodeLegacyCapture(_root.FullName);
        var other = new ClaudeCodeLegacyCapture(_root.FullName);
        capture.Write();
        other.Write();

        Assert.True(await RemoveAsync(capture.Settings));

        Assert.False(Directory.Exists(capture.Paths.GenerationDirectory));
        Assert.True(File.Exists(other.Paths.MarkerPath));
        Assert.True(await RemoveAsync(capture.Settings));
    }

    [Fact]
    public async Task RemovalDeletesAPartialCaptureWithoutAMarker()
    {
        var capture = new ClaudeCodeLegacyCapture(_root.FullName);
        Directory.CreateDirectory(capture.Paths.GenerationDirectory);

        Assert.True(await RemoveAsync(capture.Settings));
        Assert.False(Directory.Exists(capture.Paths.GenerationDirectory));
    }

    [Fact]
    public async Task RemovalKeepsACaptureWithAForeignOrUnreadableMarker()
    {
        var capture = new ClaudeCodeLegacyCapture(_root.FullName);
        capture.Write(markerGeneration: Guid.NewGuid());
        Assert.False(await RemoveAsync(capture.Settings));

        await File.WriteAllTextAsync(capture.Paths.MarkerPath, """{"version":1""");
        Assert.False(await RemoveAsync(capture.Settings));

        Assert.True(File.Exists(capture.Paths.MarkerPath));
        Assert.True(File.Exists(capture.Paths.SnapshotPath));
    }

    [Fact]
    public async Task RemovalFailsWhileAnEarlierHelperHoldsTheCapture()
    {
        var capture = new ClaudeCodeLegacyCapture(_root.FullName);
        capture.Write();
        using var acquired = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var helper = Task.Run(() =>
        {
            using var held = PassiveCaptureLock.TryAcquire(capture.Paths, TimeSpan.FromSeconds(5));
            acquired.Set();
            _ = release.Wait(TimeSpan.FromSeconds(10));
        });
        Assert.True(acquired.Wait(TimeSpan.FromSeconds(5)));

        var removed = await RemoveAsync(capture.Settings);
        release.Set();
        await helper;

        Assert.False(removed);
        Assert.True(File.Exists(capture.Paths.MarkerPath));
        Assert.True(await RemoveAsync(capture.Settings));
    }

    [Fact]
    public async Task ADirectAccountOwnsNoFilesAndIncompleteReferencesFailClosed()
    {
        var capture = new ClaudeCodeLegacyCapture(_root.FullName);
        capture.Write();

        Assert.True(await RemoveAsync(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [ClaudeCodeProviderComposition.ConfigDirectoryKey] = _root.FullName,
        }));

        var incomplete = capture.Settings;
        incomplete.Remove(ClaudeCodeProviderComposition.CaptureContextKey);
        Assert.False(await RemoveAsync(incomplete));
        Assert.True(File.Exists(capture.Paths.MarkerPath));
    }

    public void Dispose() => _root.Delete(recursive: true);

    private Task<bool> RemoveAsync(Dictionary<string, string> settings) =>
        new ClaudeCodeProviderComposition(TimeProvider.System, static () => null, _root.FullName)
            .RemoveLocalStateAsync(settings, CancellationToken.None);
}
