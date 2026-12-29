using System.Globalization;
using System.IO;
using System.Text.Json;
using BaboJUPulse.Core.Providers.Shared.PassiveCapture;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.Antigravity;

internal sealed record AntigravityWindowSnapshot(
    string BucketId,
    decimal RemainingFraction,
    DateTimeOffset? ResetsAt);

internal enum AntigravitySnapshotIdentityState
{
    Matched,
    Mismatch,
    IdentityUnavailable,
}

internal sealed record AntigravityCaptureSnapshot(
    int Version,
    Guid Generation,
    Guid ContextMarker,
    AntigravitySnapshotIdentityState IdentityState,
    string? IdentityMarker,
    string? ProducerMarker,
    string? CliVersion,
    string? PlanTier,
    bool HasAcceptedContent,
    long Sequence,
    DateTimeOffset LastReceivedAt,
    DateTimeOffset ContentReceivedAt,
    bool Conflict,
    IReadOnlyList<AntigravityWindowSnapshot> Windows)
{
    internal bool HasSameValueContent(IReadOnlyList<AntigravityWindowSnapshot> windows)
    {
        if (Windows.Count != windows.Count)
        {
            return false;
        }

        for (var index = 0; index < windows.Count; index++)
        {
            if (!Equals(Windows[index], windows[index]))
            {
                return false;
            }
        }

        return true;
    }
}

internal enum AntigravitySnapshotParseOutcome
{
    Success,
    Malformed,
    UnsupportedVersion,
    AmbiguousLegacy,
}

/// <summary>
/// Reads and writes the bounded local snapshot. Timestamps are UTC, malformed or
/// duplicate JSON fails closed, and unknown fields are ignored for forward compatibility.
/// The raw email, raw conversation identifier, amount-only bucket, and countdown are
/// never stored.
/// </summary>
internal static class AntigravityCaptureSnapshotSerializer
{
    internal const int CurrentVersion = 2;
    private const int LegacyVersionWithoutContentAcceptance = 1;
    internal const int MaximumWindows = AntigravityStatusLineParser.MaximumBuckets;

    internal static AntigravitySnapshotParseOutcome TryRead(
        ReadOnlySpan<byte> utf8,
        out AntigravityCaptureSnapshot? snapshot)
    {
        snapshot = null;
        if (utf8.IsEmpty || !StrictJson.HasNoDuplicateProperties(utf8))
        {
            return AntigravitySnapshotParseOutcome.Malformed;
        }

        try
        {
            using var document = JsonDocument.Parse(utf8.ToArray());
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !TryReadInt32(root, "version", out var version))
            {
                return AntigravitySnapshotParseOutcome.Malformed;
            }

            if (version is not (LegacyVersionWithoutContentAcceptance or CurrentVersion))
            {
                return AntigravitySnapshotParseOutcome.UnsupportedVersion;
            }

            if (!TryReadGuid(root, "generation", out var generation) ||
                !TryReadGuid(root, "contextMarker", out var contextMarker) ||
                !TryReadIdentityState(root, out var identityState) ||
                !TryReadIdentityMarker(root, identityState, out var identityMarker) ||
                !TryReadProducerMarker(root, out var producerMarker) ||
                !TryReadInt64(root, "sequence", out var sequence) ||
                sequence < 0 ||
                !TryReadTimestamp(root, "lastReceivedAt", out var lastReceivedAt) ||
                !TryReadTimestamp(root, "contentReceivedAt", out var contentReceivedAt) ||
                contentReceivedAt > lastReceivedAt ||
                !TryReadBoolean(root, "conflict", out var conflict) ||
                !root.TryGetProperty("windows", out var windowsElement) ||
                !TryReadWindows(windowsElement, out var windows))
            {
                return AntigravitySnapshotParseOutcome.Malformed;
            }

            if (!TryReadAcceptedContent(
                root,
                version,
                identityState,
                producerMarker,
                windows.Count,
                out var hasAcceptedContent))
            {
                return version == LegacyVersionWithoutContentAcceptance
                    ? AntigravitySnapshotParseOutcome.AmbiguousLegacy
                    : AntigravitySnapshotParseOutcome.Malformed;
            }

            if (version >= CurrentVersion &&
                !hasAcceptedContent &&
                windows.Count > 0)
            {
                return AntigravitySnapshotParseOutcome.Malformed;
            }

            snapshot = new AntigravityCaptureSnapshot(
                version,
                generation,
                contextMarker,
                identityState,
                identityMarker,
                producerMarker,
                TryReadVersion(root),
                TryReadPlanTier(root),
                hasAcceptedContent,
                sequence,
                lastReceivedAt,
                contentReceivedAt,
                conflict,
                windows);
            return AntigravitySnapshotParseOutcome.Success;
        }
        catch (JsonException)
        {
            return AntigravitySnapshotParseOutcome.Malformed;
        }
    }

    internal static void Write(Stream destination, AntigravityCaptureSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(snapshot);

        using var writer = new Utf8JsonWriter(destination, new JsonWriterOptions { Indented = true });
        writer.WriteStartObject();
        writer.WriteNumber("version", snapshot.Version);
        writer.WriteString("generation", snapshot.Generation.ToString("D"));
        writer.WriteString("contextMarker", snapshot.ContextMarker.ToString("D"));
        writer.WriteString("identityState", FormatIdentityState(snapshot.IdentityState));
        if (snapshot.IdentityMarker is { } identityMarker)
        {
            writer.WriteString("identityMarker", identityMarker);
        }

        if (snapshot.ProducerMarker is { } producerMarker)
        {
            writer.WriteString("producer", producerMarker);
        }

        if (snapshot.CliVersion is { } version)
        {
            writer.WriteString("cliVersion", version);
        }

        if (snapshot.PlanTier is { } planTier)
        {
            writer.WriteString("planTier", planTier);
        }

        writer.WriteBoolean("contentAccepted", snapshot.HasAcceptedContent);
        writer.WriteNumber("sequence", snapshot.Sequence);
        writer.WriteString("lastReceivedAt", snapshot.LastReceivedAt.ToUniversalTime().ToString("O"));
        writer.WriteString("contentReceivedAt", snapshot.ContentReceivedAt.ToUniversalTime().ToString("O"));
        writer.WriteBoolean("conflict", snapshot.Conflict);
        writer.WriteStartArray("windows");
        foreach (var window in snapshot.Windows)
        {
            writer.WriteStartObject();
            writer.WriteString("id", window.BucketId);
            writer.WriteNumber("remainingFraction", window.RemainingFraction);
            if (window.ResetsAt is { } resetsAt)
            {
                writer.WriteString("resetsAt", resetsAt.ToUniversalTime().ToString("O"));
            }

            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
        writer.Flush();
    }

    private static bool TryReadWindows(
        JsonElement element,
        out IReadOnlyList<AntigravityWindowSnapshot> windows)
    {
        var collected = new List<AntigravityWindowSnapshot>(4);
        windows = collected;
        if (element.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var count = 0;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in element.EnumerateArray())
        {
            count++;
            if (count > MaximumWindows ||
                item.ValueKind != JsonValueKind.Object ||
                !item.TryGetProperty("id", out var idElement) ||
                idElement.ValueKind != JsonValueKind.String ||
                idElement.GetString() is not { } id ||
                !IsValidBucketId(id) ||
                !ids.Add(id) ||
                !item.TryGetProperty("remainingFraction", out var fractionElement) ||
                fractionElement.ValueKind != JsonValueKind.Number ||
                !fractionElement.TryGetDecimal(out var fraction) ||
                fraction < 0m ||
                fraction > 1m)
            {
                return false;
            }

            collected.Add(new AntigravityWindowSnapshot(id, fraction, ReadResetTime(item)));
        }

        collected.Sort(static (left, right) => string.CompareOrdinal(left.BucketId, right.BucketId));
        return true;
    }

    private static DateTimeOffset? ReadResetTime(JsonElement element)
    {
        if (!element.TryGetProperty("resetsAt", out var value) ||
            value.ValueKind != JsonValueKind.String ||
            value.GetString() is not { } text)
        {
            return null;
        }

        return DateTimeOffset.TryParse(
            text,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var parsed)
            ? parsed.ToUniversalTime()
            : null;
    }

    private static bool TryReadAcceptedContent(
        JsonElement root,
        int version,
        AntigravitySnapshotIdentityState identityState,
        string? producerMarker,
        int windowCount,
        out bool hasAcceptedContent)
    {
        if (version >= CurrentVersion)
        {
            return TryReadBoolean(root, "contentAccepted", out hasAcceptedContent);
        }

        // Version 1 predates the explicit acceptance flag. Nonempty windows, a
        // selected producer, or a matched identity proves that a receipt was adopted.
        // An identity-failure placeholder with no such signal is indistinguishable
        // from an accepted empty value followed by an identity failure, so it is
        // reported as ambiguous instead of being guessed.
        if (windowCount > 0 ||
            identityState == AntigravitySnapshotIdentityState.Matched ||
            producerMarker is not null)
        {
            hasAcceptedContent = true;
            return true;
        }

        hasAcceptedContent = false;
        return false;
    }

    private static bool TryReadIdentityState(
        JsonElement root,
        out AntigravitySnapshotIdentityState state)
    {
        state = default;
        if (!root.TryGetProperty("identityState", out var element) ||
            element.ValueKind != JsonValueKind.String ||
            element.GetString() is not { } text)
        {
            return false;
        }

        switch (text)
        {
            case "matched":
                state = AntigravitySnapshotIdentityState.Matched;
                return true;
            case "mismatch":
                state = AntigravitySnapshotIdentityState.Mismatch;
                return true;
            case "identityUnavailable":
                state = AntigravitySnapshotIdentityState.IdentityUnavailable;
                return true;
            default:
                return false;
        }
    }

    private static bool TryReadIdentityMarker(
        JsonElement root,
        AntigravitySnapshotIdentityState state,
        out string? identityMarker)
    {
        identityMarker = null;
        if (!root.TryGetProperty("identityMarker", out var element) ||
            element.ValueKind == JsonValueKind.Null)
        {
            return state != AntigravitySnapshotIdentityState.Matched;
        }

        if (element.ValueKind != JsonValueKind.String ||
            element.GetString() is not { } text ||
            !AntigravityIdentityMarker.IsValidMarker(text))
        {
            return false;
        }

        identityMarker = text;
        return state == AntigravitySnapshotIdentityState.Matched;
    }

    private static bool TryReadProducerMarker(JsonElement root, out string? producerMarker)
    {
        producerMarker = null;
        if (!root.TryGetProperty("producer", out var element) ||
            element.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (element.ValueKind != JsonValueKind.String ||
            element.GetString() is not { } text ||
            text.Length != AntigravityProducerMarker.Length ||
            !text.All(Uri.IsHexDigit))
        {
            return false;
        }

        producerMarker = text;
        return true;
    }

    private static bool TryReadInt32(JsonElement root, string name, out int value)
    {
        value = 0;
        return root.TryGetProperty(name, out var element) &&
            element.ValueKind == JsonValueKind.Number &&
            element.TryGetInt32(out value);
    }

    private static bool TryReadInt64(JsonElement root, string name, out long value)
    {
        value = 0;
        return root.TryGetProperty(name, out var element) &&
            element.ValueKind == JsonValueKind.Number &&
            element.TryGetInt64(out value);
    }

    private static bool TryReadGuid(JsonElement root, string name, out Guid value)
    {
        value = Guid.Empty;
        return root.TryGetProperty(name, out var element) &&
            element.ValueKind == JsonValueKind.String &&
            element.GetString() is { } text &&
            Guid.TryParseExact(text, "D", out value);
    }

    private static bool TryReadTimestamp(
        JsonElement root,
        string name,
        out DateTimeOffset value)
    {
        value = default;
        return root.TryGetProperty(name, out var element) &&
            element.ValueKind == JsonValueKind.String &&
            element.GetString() is { } text &&
            DateTimeOffset.TryParse(
                text,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out value);
    }

    private static bool TryReadBoolean(JsonElement root, string name, out bool value)
    {
        value = false;
        if (!root.TryGetProperty(name, out var element))
        {
            return false;
        }

        if (element.ValueKind == JsonValueKind.True)
        {
            value = true;
            return true;
        }

        return element.ValueKind == JsonValueKind.False;
    }

    private static string? TryReadVersion(JsonElement root)
    {
        if (!root.TryGetProperty("cliVersion", out var element) ||
            element.ValueKind != JsonValueKind.String ||
            element.GetString() is not { } value)
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length is 0 or > QuotaSource.MaximumVersionLength)
        {
            return null;
        }

        foreach (var character in trimmed)
        {
            if (!char.IsAsciiLetterOrDigit(character) &&
                character is not ('.' or '+' or '-' or '_' or '(' or ')' or ' '))
            {
                return null;
            }
        }

        return trimmed;
    }

    private static string? TryReadPlanTier(JsonElement root)
    {
        if (!root.TryGetProperty("planTier", out var element) ||
            element.ValueKind != JsonValueKind.String ||
            element.GetString() is not { } value)
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length is 0 or > QuotaObservation.MaximumPlanLabelLength)
        {
            return null;
        }

        foreach (var character in trimmed)
        {
            if (char.IsControl(character))
            {
                return null;
            }
        }

        return trimmed;
    }

    private static string FormatIdentityState(AntigravitySnapshotIdentityState state) =>
        state switch
        {
            AntigravitySnapshotIdentityState.Matched => "matched",
            AntigravitySnapshotIdentityState.Mismatch => "mismatch",
            AntigravitySnapshotIdentityState.IdentityUnavailable => "identityUnavailable",
            _ => throw new ArgumentOutOfRangeException(nameof(state), "The identity state is not supported."),
        };

    private static bool IsValidBucketId(string value) =>
        value.Length is > 0 and <= AntigravityStatusLineParser.MaximumBucketIdLength &&
        !string.IsNullOrWhiteSpace(value) &&
        !value.Any(char.IsControl);
}
