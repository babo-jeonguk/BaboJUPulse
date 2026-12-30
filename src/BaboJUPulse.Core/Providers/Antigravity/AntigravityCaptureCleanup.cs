using System.Text.Json;
using BaboJUPulse.Core.Providers.Shared.PassiveCapture;

namespace BaboJUPulse.Core.Providers.Antigravity;

/// <summary>Deletes the capture that a record of the earlier passive source names.</summary>
internal static class AntigravityCaptureCleanup
{
    private const int SaltBytes = 32;
    private const int IdentityLength = 32;

    internal static bool Remove(
        string? rootDirectory,
        IReadOnlyDictionary<string, string> settings,
        CancellationToken cancellationToken) =>
        settings.TryGetValue(AntigravityProviderComposition.CaptureGenerationKey, out var generationText) &&
        Guid.TryParseExact(generationText, "D", out var generation) &&
        settings.TryGetValue(AntigravityProviderComposition.CaptureContextKey, out var contextText) &&
        Guid.TryParseExact(contextText, "D", out var contextMarker) &&
        PassiveCaptureCleanup.Remove(
            PassiveCapturePaths.Create(
                rootDirectory ?? PassiveCapturePaths.CreateDefaultRoot(PassiveCaptureLayout.Antigravity),
                generation,
                PassiveCaptureLayout.Antigravity),
            contextMarker,
            HasReadableIdentity,
            cancellationToken);

    private static bool HasReadableIdentity(JsonElement marker) =>
        ReadText(marker, "identitySalt") is { } salt &&
        Convert.TryFromBase64String(salt, stackalloc byte[SaltBytes], out var written) &&
        written == SaltBytes &&
        ReadText(marker, "identityMarker") is { Length: IdentityLength } identity &&
        identity.All(Uri.IsHexDigit);

    private static string? ReadText(JsonElement marker, string name) =>
        marker.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
