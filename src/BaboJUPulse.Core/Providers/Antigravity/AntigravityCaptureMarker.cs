using System.IO;
using System.Text.Json;
using BaboJUPulse.Core.Providers.Shared.PassiveCapture;

namespace BaboJUPulse.Core.Providers.Antigravity;

internal sealed record AntigravityCaptureMarker(
    int Version,
    Guid Generation,
    Guid ContextMarker,
    byte[] IdentitySalt,
    string IdentityMarker);

internal enum AntigravityMarkerParseOutcome
{
    Success,
    Missing,
    Malformed,
    UnsupportedVersion,
}

/// <summary>
/// The marker is routing metadata and keyed comparison material created at enrollment.
/// It is not a secret and proves only that a helper names the currently active local
/// capture generation and that a receipt matched the intended email comparison marker.
/// </summary>
internal static class AntigravityCaptureMarkerSerializer
{
    internal const int CurrentVersion = 1;

    internal static AntigravityMarkerParseOutcome TryRead(
        ReadOnlySpan<byte> utf8,
        out AntigravityCaptureMarker? marker)
    {
        marker = null;
        if (utf8.IsEmpty || !StrictJson.HasNoDuplicateProperties(utf8))
        {
            return AntigravityMarkerParseOutcome.Malformed;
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
                !Guid.TryParseExact(contextText, "D", out var contextMarker) ||
                !root.TryGetProperty("identitySalt", out var saltElement) ||
                saltElement.ValueKind != JsonValueKind.String ||
                saltElement.GetString() is not { } saltText ||
                !AntigravityIdentityMarker.TryDecodeSalt(saltText, out var salt) ||
                !root.TryGetProperty("identityMarker", out var markerElement) ||
                markerElement.ValueKind != JsonValueKind.String ||
                markerElement.GetString() is not { } markerText ||
                !AntigravityIdentityMarker.IsValidMarker(markerText))
            {
                return AntigravityMarkerParseOutcome.Malformed;
            }

            if (version != CurrentVersion)
            {
                return AntigravityMarkerParseOutcome.UnsupportedVersion;
            }

            marker = new AntigravityCaptureMarker(
                version,
                generation,
                contextMarker,
                salt,
                markerText);
            return AntigravityMarkerParseOutcome.Success;
        }
        catch (JsonException)
        {
            return AntigravityMarkerParseOutcome.Malformed;
        }
    }

    internal static void Write(Stream destination, AntigravityCaptureMarker marker)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(marker);

        using var writer = new Utf8JsonWriter(destination, new JsonWriterOptions { Indented = true });
        writer.WriteStartObject();
        writer.WriteNumber("version", marker.Version);
        writer.WriteString("generation", marker.Generation.ToString("D"));
        writer.WriteString("contextMarker", marker.ContextMarker.ToString("D"));
        writer.WriteString("identitySalt", AntigravityIdentityMarker.EncodeSalt(marker.IdentitySalt));
        writer.WriteString("identityMarker", marker.IdentityMarker);
        writer.WriteEndObject();
        writer.Flush();
    }
}
