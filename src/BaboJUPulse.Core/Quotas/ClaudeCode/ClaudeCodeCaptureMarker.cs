using System.IO;
using System.Text.Json;
using BaboJUPulse.Core.Quotas.PassiveCapture;

namespace BaboJUPulse.Core.Quotas.ClaudeCode;

internal sealed record ClaudeCodeCaptureMarker(int Version, Guid Generation, Guid ContextMarker);

internal enum ClaudeCodeMarkerParseOutcome
{
    Success,
    Missing,
    Malformed,
    UnsupportedVersion,
}

/// <summary>
/// The marker is routing metadata created at enrollment. It is not a secret and proves
/// only that a helper names the currently active local capture generation.
/// </summary>
internal static class ClaudeCodeCaptureMarkerSerializer
{
    internal const int CurrentVersion = 1;

    internal static ClaudeCodeMarkerParseOutcome TryRead(
        ReadOnlySpan<byte> utf8,
        out ClaudeCodeCaptureMarker? marker)
    {
        marker = null;
        if (utf8.IsEmpty || !StrictJson.HasNoDuplicateProperties(utf8))
        {
            return ClaudeCodeMarkerParseOutcome.Malformed;
        }

        try
        {
            using var document = JsonDocument.Parse(utf8.ToArray());
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("version", out var versionElement) ||
                versionElement.ValueKind != JsonValueKind.Number ||
                !versionElement.TryGetInt32(out var version) ||
                !root.TryGetProperty("generation", out var generationElement) ||
                generationElement.ValueKind != JsonValueKind.String ||
                generationElement.GetString() is not { } generationText ||
                !Guid.TryParseExact(generationText, "D", out var generation) ||
                !root.TryGetProperty("contextMarker", out var contextElement) ||
                contextElement.ValueKind != JsonValueKind.String ||
                contextElement.GetString() is not { } contextText ||
                !Guid.TryParseExact(contextText, "D", out var contextMarker))
            {
                return ClaudeCodeMarkerParseOutcome.Malformed;
            }

            if (version != CurrentVersion)
            {
                return ClaudeCodeMarkerParseOutcome.UnsupportedVersion;
            }

            marker = new ClaudeCodeCaptureMarker(version, generation, contextMarker);
            return ClaudeCodeMarkerParseOutcome.Success;
        }
        catch (JsonException)
        {
            return ClaudeCodeMarkerParseOutcome.Malformed;
        }
    }

    internal static void Write(Stream destination, ClaudeCodeCaptureMarker marker)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(marker);

        using var writer = new Utf8JsonWriter(destination, new JsonWriterOptions { Indented = true });
        writer.WriteStartObject();
        writer.WriteNumber("version", marker.Version);
        writer.WriteString("generation", marker.Generation.ToString("D"));
        writer.WriteString("contextMarker", marker.ContextMarker.ToString("D"));
        writer.WriteEndObject();
        writer.Flush();
    }
}
