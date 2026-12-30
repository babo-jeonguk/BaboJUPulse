using System.Text.Json;

namespace BaboJUPulse.Core.Providers.Shared.PassiveCapture;

/// <summary>Deletes the status line capture that an earlier release created.</summary>
internal static class PassiveCaptureCleanup
{
    private const int MarkerVersion = 1;

    private static readonly TimeSpan CoordinationTimeout = TimeSpan.FromSeconds(2);

    /// <summary>
    /// A missing marker means a partial creation. The lock is the one that a still-running earlier
    /// helper takes before it writes. <paramref name="hasProviderFields"/> checks what the provider
    /// added to the marker.
    /// </summary>
    internal static bool Remove(
        PassiveCapturePaths paths,
        Guid contextMarker,
        Func<JsonElement, bool> hasProviderFields,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(hasProviderFields);
        if (!Directory.Exists(paths.GenerationDirectory))
        {
            return true;
        }

        using var coordination = PassiveCaptureLock.TryAcquire(paths, CoordinationTimeout);
        if (coordination is null || !IsOwned(paths, contextMarker, hasProviderFields))
        {
            return false;
        }

        var success = PassiveCaptureFileOperations.TryDelete(paths.MarkerPath);
        success &= PassiveCaptureFileOperations.TryDelete(paths.SnapshotPath);
        success &= PassiveCaptureFileOperations.CleanupTemporaryFiles(paths);
        if (success)
        {
            PassiveCaptureFileOperations.TryDeleteEmptyDirectory(paths.GenerationDirectory);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return success;
    }

    private static bool IsOwned(
        PassiveCapturePaths paths,
        Guid contextMarker,
        Func<JsonElement, bool> hasProviderFields)
    {
        var file = PassiveCaptureFileOperations.ReadBounded(paths.MarkerPath);
        return file.Status switch
        {
            PassiveCaptureFileReadStatus.Missing => true,
            PassiveCaptureFileReadStatus.Success =>
                Names(file.Content, paths.Generation, contextMarker, hasProviderFields),
            _ => false,
        };
    }

    private static bool Names(
        ReadOnlySpan<byte> utf8,
        Guid generation,
        Guid contextMarker,
        Func<JsonElement, bool> hasProviderFields)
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
                HasGuid(root, "contextMarker", contextMarker) &&
                hasProviderFields(root);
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
