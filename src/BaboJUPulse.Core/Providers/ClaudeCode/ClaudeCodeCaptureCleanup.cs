using System.Text.Json;
using BaboJUPulse.Core.Providers.Shared.PassiveCapture;

namespace BaboJUPulse.Core.Providers.ClaudeCode;

/// <summary>Deletes what an earlier release created. Nothing reads or writes a capture any more.</summary>
internal static class ClaudeCodeCaptureCleanup
{
    private const int MarkerVersion = 1;

    private static readonly TimeSpan CoordinationTimeout = TimeSpan.FromSeconds(2);

    internal static string DefaultRoot =>
        PassiveCapturePaths.CreateDefaultRoot(PassiveCaptureLayout.ClaudeCode);

    /// <summary>
    /// A missing marker means a partial creation. The lock is the one that a still-running earlier
    /// helper takes before it writes.
    /// </summary>
    internal static bool Remove(
        string rootDirectory,
        Guid generation,
        Guid contextMarker,
        CancellationToken cancellationToken)
    {
        var paths = PassiveCapturePaths.Create(rootDirectory, generation, PassiveCaptureLayout.ClaudeCode);
        if (!Directory.Exists(paths.GenerationDirectory))
        {
            return true;
        }

        using var coordination = PassiveCaptureLock.TryAcquire(paths, CoordinationTimeout);
        if (coordination is null || !IsOwned(paths, contextMarker))
        {
            return false;
        }

        var success = PassiveCaptureFileOperations.TryDelete(paths.MarkerPath);
        success &= PassiveCaptureFileOperations.TryDelete(paths.SnapshotPath);
        success &= PassiveCaptureFileOperations.CleanupTemporaryFiles(paths, ignoreFailures: false);
        if (success)
        {
            PassiveCaptureFileOperations.TryDeleteEmptyDirectory(paths.GenerationDirectory);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return success;
    }

    private static bool IsOwned(PassiveCapturePaths paths, Guid contextMarker)
    {
        var file = PassiveCaptureFileOperations.ReadBounded(paths.MarkerPath);
        return file.Status switch
        {
            PassiveCaptureFileReadStatus.Missing => true,
            PassiveCaptureFileReadStatus.Success => Names(file.Content, paths.Generation, contextMarker),
            _ => false,
        };
    }

    private static bool Names(ReadOnlySpan<byte> utf8, Guid generation, Guid contextMarker)
    {
        if (utf8.IsEmpty || !StrictJson.HasNoDuplicateProperties(utf8))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(utf8.ToArray());
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("version", out var version) &&
                version.ValueKind == JsonValueKind.Number &&
                version.TryGetInt32(out var number) &&
                number == MarkerVersion &&
                HasGuid(root, "generation", generation) &&
                HasGuid(root, "contextMarker", contextMarker);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool HasGuid(JsonElement root, string name, Guid expected) =>
        root.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String &&
        Guid.TryParseExact(value.GetString(), "D", out var actual) &&
        actual == expected;
}
