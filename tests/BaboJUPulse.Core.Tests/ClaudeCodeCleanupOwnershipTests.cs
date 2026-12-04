using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeCleanupOwnershipTests
{
    [Fact]
    public async Task RemovalWithoutUsableGenerationReportsIncompleteInsteadOfScanningTheRoot()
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
    public async Task RemovalWithoutUsableGenerationReportsIncompleteEvenWhenTheRootIsEmpty()
    {
        using var temporary = new TempCaptureRoot();
        var composition = new ClaudeCodeProviderComposition(
            TimeProvider.System,
            temporary.Directory);

        var removed = await composition.RemoveLocalStateAsync(
            new Dictionary<string, string>(StringComparer.Ordinal),
            CancellationToken.None);

        Assert.False(removed);
    }

    [Fact]
    public async Task RemovalRejectsAMarkerForADifferentGenerationAndRetainsTheDirectory()
    {
        using var temporary = new TempCaptureRoot();
        var composition = new ClaudeCodeProviderComposition(
            TimeProvider.System,
            temporary.Directory);
        var generation = Guid.NewGuid();
        var context = Guid.NewGuid();
        Assert.True(await CreateEnrollmentAsync(composition, generation, context));

        var paths = ClaudeCodeCapturePaths.Create(temporary.Directory, generation);
        await File.WriteAllTextAsync(
            paths.MarkerPath,
            $$"""{"version":1,"generation":"{{Guid.NewGuid():D}}","contextMarker":"{{context:D}}"}""");
        var removed = await composition.RemoveLocalStateAsync(
            Settings(generation, context),
            CancellationToken.None);

        Assert.False(removed);
        Assert.True(System.IO.Directory.Exists(paths.GenerationDirectory));
        Assert.True(File.Exists(paths.MarkerPath));
    }

    [Fact]
    public async Task RemovalDeletesAPartialGenerationWithoutAMarker()
    {
        using var temporary = new TempCaptureRoot();
        var composition = new ClaudeCodeProviderComposition(
            TimeProvider.System,
            temporary.Directory);
        var generation = Guid.NewGuid();
        var context = Guid.NewGuid();
        var paths = ClaudeCodeCapturePaths.Create(temporary.Directory, generation);
        System.IO.Directory.CreateDirectory(paths.GenerationDirectory);

        var removed = await composition.RemoveLocalStateAsync(
            Settings(generation, context),
            CancellationToken.None);

        Assert.True(removed);
        Assert.False(System.IO.Directory.Exists(paths.GenerationDirectory));
    }

    [Fact]
    public async Task RemovalIsIdempotentForAnAlreadyRemovedNamedTarget()
    {
        using var temporary = new TempCaptureRoot();
        var composition = new ClaudeCodeProviderComposition(
            TimeProvider.System,
            temporary.Directory);
        var generation = Guid.NewGuid();
        var context = Guid.NewGuid();
        Assert.True(await CreateEnrollmentAsync(composition, generation, context));

        Assert.True(await composition.RemoveLocalStateAsync(
            Settings(generation, context),
            CancellationToken.None));
        Assert.True(await composition.RemoveLocalStateAsync(
            Settings(generation, context),
            CancellationToken.None));
        Assert.False(System.IO.Directory.Exists(
            ClaudeCodeCapturePaths.Create(temporary.Directory, generation).GenerationDirectory));
    }

    private static Task<bool> CreateEnrollmentAsync(
        ClaudeCodeProviderComposition composition,
        Guid generation,
        Guid context) =>
        composition.CreateLocalStateAsync(Settings(generation, context), CancellationToken.None);

    private static Dictionary<string, string> Settings(Guid generation, Guid context) =>
        new(StringComparer.Ordinal)
        {
            [ClaudeCodeProviderComposition.CaptureGenerationKey] = generation.ToString("D"),
            [ClaudeCodeProviderComposition.CaptureContextKey] = context.ToString("D"),
        };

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
