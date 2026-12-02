using System.IO;

namespace BaboJUPulse.Core.Quotas.ClaudeCode;

/// <summary>
/// The fixed app-owned file layout for one capture generation. The generation directory
/// is derived only from a validated identifier; status-line payload fields and command
/// arguments cannot select an arbitrary path.
/// </summary>
internal sealed class ClaudeCodeCapturePaths
{
    internal const string CaptureDirectoryName = "claude-code";
    internal const string MarkerFileName = "capture.json";
    internal const string SnapshotFileName = "snapshot.json";
    internal const string TemporaryFileSuffix = ".tmp";
    internal const int MaximumFileBytes = 64 * 1024;

    private ClaudeCodeCapturePaths(string rootDirectory, Guid generation)
    {
        RootDirectory = Path.GetFullPath(rootDirectory);
        GenerationDirectory = Path.Combine(RootDirectory, generation.ToString("D"));
        MarkerPath = Path.Combine(GenerationDirectory, MarkerFileName);
        SnapshotPath = Path.Combine(GenerationDirectory, SnapshotFileName);
        Generation = generation;
    }

    internal string RootDirectory { get; }

    internal string GenerationDirectory { get; }

    internal string MarkerPath { get; }

    internal string SnapshotPath { get; }

    internal Guid Generation { get; }

    internal static ClaudeCodeCapturePaths Create(string rootDirectory, Guid generation)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);
        return new ClaudeCodeCapturePaths(rootDirectory, generation);
    }

    internal static string CreateDefaultRoot()
    {
        var localApplicationData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localApplicationData))
        {
            throw new InvalidOperationException("The local application data directory is unavailable.");
        }

        return Path.Combine(localApplicationData, "BaboJUPulse", CaptureDirectoryName);
    }

    internal string CreateTemporaryPath(string fileName) =>
        Path.Combine(
            GenerationDirectory,
            string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"{fileName}.{Guid.NewGuid():N}{TemporaryFileSuffix}"));
}
