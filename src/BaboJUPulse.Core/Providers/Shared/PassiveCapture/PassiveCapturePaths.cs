using System.IO;

namespace BaboJUPulse.Core.Providers.Shared.PassiveCapture;

/// <summary>
/// The fixed app-owned file layout for one passive capture generation. The generation
/// directory is derived only from a validated identifier; payload fields and command
/// arguments cannot select an arbitrary path.
/// </summary>
internal sealed class PassiveCapturePaths
{
    internal const string MarkerFileName = "capture.json";
    internal const string SnapshotFileName = "snapshot.json";
    internal const string TemporaryFileSuffix = ".tmp";
    internal const int MaximumFileBytes = 64 * 1024;

    private PassiveCapturePaths(string rootDirectory, Guid generation, PassiveCaptureLayout layout)
    {
        Layout = layout;
        RootDirectory = Path.GetFullPath(rootDirectory);
        GenerationDirectory = Path.Combine(RootDirectory, generation.ToString("D"));
        MarkerPath = Path.Combine(GenerationDirectory, MarkerFileName);
        SnapshotPath = Path.Combine(GenerationDirectory, SnapshotFileName);
        Generation = generation;
    }

    internal PassiveCaptureLayout Layout { get; }

    internal string RootDirectory { get; }

    internal string GenerationDirectory { get; }

    internal string MarkerPath { get; }

    internal string SnapshotPath { get; }

    internal Guid Generation { get; }

    internal static PassiveCapturePaths Create(
        string rootDirectory,
        Guid generation,
        PassiveCaptureLayout layout)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);
        ArgumentNullException.ThrowIfNull(layout);
        return new PassiveCapturePaths(rootDirectory, generation, layout);
    }

    internal static string CreateDefaultRoot(PassiveCaptureLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        var localApplicationData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localApplicationData))
        {
            throw new InvalidOperationException("The local application data directory is unavailable.");
        }

        return Path.Combine(localApplicationData, "BaboJUPulse", layout.DirectoryName);
    }

    internal string CreateTemporaryPath(string fileName) =>
        Path.Combine(
            GenerationDirectory,
            string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"{fileName}.{Guid.NewGuid():N}{TemporaryFileSuffix}"));
}
