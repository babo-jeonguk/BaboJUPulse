using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeCleanupOwnershipTests
{
    [Fact]
    public async Task RemovalWithoutGenerationIsIncompleteWhenAnotherGenerationMayRemain()
    {
        using var temporary = new TempCaptureRoot();
        var composition = new ClaudeCodeProviderComposition(
            TimeProvider.System,
            temporary.Directory);
        var orphan = Path.Combine(temporary.Directory, Guid.NewGuid().ToString("D"));
        System.IO.Directory.CreateDirectory(orphan);

        var removed = await composition.RemoveLocalStateAsync(
            new Dictionary<string, string>(StringComparer.Ordinal),
            CancellationToken.None);

        Assert.False(removed);
        Assert.True(System.IO.Directory.Exists(orphan));
    }

    [Fact]
    public async Task RemovalWithoutGenerationSucceedsWhenNoOwnedGenerationExists()
    {
        using var temporary = new TempCaptureRoot();
        var composition = new ClaudeCodeProviderComposition(
            TimeProvider.System,
            temporary.Directory);

        var removed = await composition.RemoveLocalStateAsync(
            new Dictionary<string, string>(StringComparer.Ordinal),
            CancellationToken.None);

        Assert.True(removed);
    }

    private sealed class TempCaptureRoot : IDisposable
    {
        internal TempCaptureRoot()
        {
            Directory = Path.Combine(
                Path.GetTempPath(),
                "BaboJUPulseClaudeCleanupTests",
                Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(Directory);
        }

        internal string Directory { get; }

        public void Dispose()
        {
            try
            {
                System.IO.Directory.Delete(Directory, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
