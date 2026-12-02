using System.IO;
using System.Text.Json;
using BaboJUPulse.Core.Quotas.PassiveCapture;

namespace BaboJUPulse.Core.Quotas.ClaudeCode;

internal sealed record ClaudeCodeWindowSnapshot(decimal UsedPercentage, long? ResetsAtEpochSeconds);

internal sealed record ClaudeCodeCaptureSnapshot(
    int Version,
    Guid Generation,
    Guid ContextMarker,
    string? ProducerMarker,
    string? CliVersion,
    long Sequence,
    DateTimeOffset LastReceivedAt,
    DateTimeOffset ContentReceivedAt,
    bool Conflict,
    ClaudeCodeWindowSnapshot? FiveHour,
    ClaudeCodeWindowSnapshot? SevenDay)
{
    internal bool HasSameValueContent(
        ClaudeCodeWindowSnapshot? fiveHour,
        ClaudeCodeWindowSnapshot? sevenDay) =>
        Equals(FiveHour, fiveHour) && Equals(SevenDay, sevenDay);
}

internal enum ClaudeCodeSnapshotParseOutcome
{
    Success,
    Malformed,
    UnsupportedVersion,
}

/// <summary>
/// Reads and writes the bounded local snapshot. Timestamps are UTC, malformed or
/// duplicate JSON fails closed, and unknown fields are ignored for forward compatibility.
/// </summary>
internal static class ClaudeCodeCaptureSnapshotSerializer
{
    internal const int CurrentVersion = 2;
    private const int LegacyVersionWithoutProducer = 1;

    internal static ClaudeCodeSnapshotParseOutcome TryRead(
        ReadOnlySpan<byte> utf8,
        out ClaudeCodeCaptureSnapshot? snapshot)
    {
        snapshot = null;
        if (utf8.IsEmpty || !StrictJson.HasNoDuplicateProperties(utf8))
        {
            return ClaudeCodeSnapshotParseOutcome.Malformed;
        }

        try
        {
            using var document = JsonDocument.Parse(utf8.ToArray());
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return ClaudeCodeSnapshotParseOutcome.Malformed;
            }

            if (!TryReadInt32(root, "version", out var version))
            {
                return ClaudeCodeSnapshotParseOutcome.Malformed;
            }

            if (version is not (LegacyVersionWithoutProducer or CurrentVersion))
            {
                return ClaudeCodeSnapshotParseOutcome.UnsupportedVersion;
            }

            string? producerMarker = null;
            if (version >= CurrentVersion &&
                !TryReadProducerMarker(root, out producerMarker))
            {
                return ClaudeCodeSnapshotParseOutcome.Malformed;
            }

            if (!TryReadGuid(root, "generation", out var generation) ||
                !TryReadGuid(root, "contextMarker", out var contextMarker) ||
                !TryReadInt64(root, "sequence", out var sequence) ||
                sequence < 0 ||
                !TryReadTimestamp(root, "lastReceivedAt", out var lastReceivedAt) ||
                !TryReadTimestamp(root, "contentReceivedAt", out var contentReceivedAt) ||
                contentReceivedAt > lastReceivedAt ||
                !TryReadBoolean(root, "conflict", out var conflict) ||
                !root.TryGetProperty("windows", out var windowsElement) ||
                windowsElement.ValueKind != JsonValueKind.Object ||
                !TryReadWindow(windowsElement, "fiveHour", out var fiveHour) ||
                !TryReadWindow(windowsElement, "sevenDay", out var sevenDay))
            {
                return ClaudeCodeSnapshotParseOutcome.Malformed;
            }

            snapshot = new ClaudeCodeCaptureSnapshot(
                version,
                generation,
                contextMarker,
                producerMarker,
                TryReadVersion(root),
                sequence,
                lastReceivedAt,
                contentReceivedAt,
                conflict,
                fiveHour,
                sevenDay);
            return ClaudeCodeSnapshotParseOutcome.Success;
        }
        catch (JsonException)
        {
            return ClaudeCodeSnapshotParseOutcome.Malformed;
        }
    }

    internal static void Write(Stream destination, ClaudeCodeCaptureSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(snapshot);

        using var writer = new Utf8JsonWriter(destination, new JsonWriterOptions { Indented = true });
        writer.WriteStartObject();
        writer.WriteNumber("version", snapshot.Version);
        writer.WriteString("generation", snapshot.Generation.ToString("D"));
        writer.WriteString("contextMarker", snapshot.ContextMarker.ToString("D"));
        if (snapshot.ProducerMarker is { } producerMarker)
        {
            writer.WriteString("producer", producerMarker);
        }

        if (snapshot.CliVersion is { } version)
        {
            writer.WriteString("cliVersion", version);
        }

        writer.WriteNumber("sequence", snapshot.Sequence);
        writer.WriteString("lastReceivedAt", snapshot.LastReceivedAt.ToUniversalTime().ToString("O"));
        writer.WriteString("contentReceivedAt", snapshot.ContentReceivedAt.ToUniversalTime().ToString("O"));
        writer.WriteBoolean("conflict", snapshot.Conflict);
        writer.WriteStartObject("windows");
        WriteWindow(writer, "fiveHour", snapshot.FiveHour);
        WriteWindow(writer, "sevenDay", snapshot.SevenDay);
        writer.WriteEndObject();
        writer.WriteEndObject();
        writer.Flush();
    }

    private static void WriteWindow(
        Utf8JsonWriter writer,
        string name,
        ClaudeCodeWindowSnapshot? window)
    {
        if (window is null)
        {
            return;
        }

        writer.WriteStartObject(name);
        writer.WriteNumber("usedPercentage", window.UsedPercentage);
        if (window.ResetsAtEpochSeconds is { } resetsAt)
        {
            writer.WriteNumber("resetsAt", resetsAt);
        }

        writer.WriteEndObject();
    }

    private static bool TryReadWindow(
        JsonElement windows,
        string name,
        out ClaudeCodeWindowSnapshot? window)
    {
        window = null;
        if (!windows.TryGetProperty(name, out var element) ||
            element.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (element.ValueKind != JsonValueKind.Object ||
            !element.TryGetProperty("usedPercentage", out var percentElement) ||
            percentElement.ValueKind != JsonValueKind.Number ||
            !percentElement.TryGetDecimal(out var percent) ||
            percent < 0m ||
            percent > QuotaWindow.MaximumPercent)
        {
            return false;
        }

        long? resetsAt = null;
        if (element.TryGetProperty("resetsAt", out var resetsElement) &&
            resetsElement.ValueKind == JsonValueKind.Number &&
            resetsElement.TryGetInt64(out var resetSeconds))
        {
            resetsAt = resetSeconds;
        }

        window = new ClaudeCodeWindowSnapshot(percent, resetsAt);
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

    private static bool TryReadProducerMarker(JsonElement root, out string? value)
    {
        value = null;
        if (!root.TryGetProperty("producer", out var element) ||
            element.ValueKind != JsonValueKind.String ||
            element.GetString() is not { } text ||
            text.Length != ClaudeCodeProducerMarker.Length ||
            !text.All(Uri.IsHexDigit))
        {
            return false;
        }

        value = text;
        return true;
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
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.RoundtripKind,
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
        return trimmed.Length is > 0 and <= QuotaSource.MaximumVersionLength
            ? trimmed
            : null;
    }
}
