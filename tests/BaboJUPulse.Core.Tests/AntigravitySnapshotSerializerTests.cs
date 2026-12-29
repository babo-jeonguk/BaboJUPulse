using System.Text;
using BaboJUPulse.Core.Providers.Antigravity;

namespace BaboJUPulse.Core.Tests;

public sealed class AntigravitySnapshotSerializerTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void InvalidEncodingInSnapshotFailsSafelyAsMalformed()
    {
        var generation = Guid.NewGuid();
        var context = Guid.NewGuid();
        var valid = $$"""
            {
              "version": 2,
              "generation": "{{generation:D}}",
              "contextMarker": "{{context:D}}",
              "identityState": "identityUnavailable",
              "planTier": "Pro",
              "contentAccepted": false,
              "sequence": 1,
              "lastReceivedAt": "{{Start:O}}",
              "contentReceivedAt": "{{Start:O}}",
              "conflict": false,
              "windows": [],
              "ignored": { "nested": "value" }
            }
            """;
        var cases = new[]
        {
            InvalidByteAt(valid, "value"),
            InvalidByteAt(valid, "nested"),
            InvalidByteAt(valid, "Pro"),
            InvalidByteAt(valid, "planTier"),
            Encoding.UTF8.GetBytes(valid.Replace("value", "\\uD800", StringComparison.Ordinal)),
            [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(valid)],
        };

        foreach (var utf8 in cases)
        {
            Assert.Equal(
                AntigravitySnapshotParseOutcome.Malformed,
                AntigravityCaptureSnapshotSerializer.TryRead(utf8, out var snapshot));
            Assert.Null(snapshot);
        }
    }

    [Fact]
    public void AnUnknownSnapshotFieldIsIgnored()
    {
        var utf8 = Encoding.UTF8.GetBytes($$"""
            {
              "version": 2,
              "generation": "{{Guid.NewGuid():D}}",
              "contextMarker": "{{Guid.NewGuid():D}}",
              "identityState": "identityUnavailable",
              "planTier": "Pro",
              "contentAccepted": false,
              "sequence": 1,
              "lastReceivedAt": "{{Start:O}}",
              "contentReceivedAt": "{{Start:O}}",
              "conflict": false,
              "windows": [],
              "addedLater": { "nested": "value" }
            }
            """);

        Assert.Equal(
            AntigravitySnapshotParseOutcome.Success,
            AntigravityCaptureSnapshotSerializer.TryRead(utf8, out var snapshot));
        Assert.Equal("Pro", snapshot?.PlanTier);
    }

    [Fact]
    public void InvalidEncodingInMarkerFailsSafelyAsMalformed()
    {
        var generation = Guid.NewGuid();
        var context = Guid.NewGuid();
        var valid = $$"""
            {
              "version": 1,
              "generation": "{{generation:D}}",
              "contextMarker": "{{context:D}}",
              "identitySalt": "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=",
              "identityMarker": "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
            }
            """;
        var cases = new[]
        {
            InvalidByteAt(valid, "generation"),
            InvalidByteAt(valid, "contextMarker"),
            Encoding.UTF8.GetBytes(valid.Replace(generation.ToString("D"), "\\uD800", StringComparison.Ordinal)),
            [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(valid)],
        };

        foreach (var utf8 in cases)
        {
            Assert.Equal(
                AntigravityMarkerParseOutcome.Malformed,
                AntigravityCaptureMarkerSerializer.TryRead(utf8, out var marker));
            Assert.Null(marker);
        }
    }

    [Fact]
    public void DangerousOptionalTextIsDroppedWithoutDiscardingTheSnapshot()
    {
        var generation = Guid.NewGuid();
        var context = Guid.NewGuid();
        var json = $$"""
            {
              "version": 2,
              "generation": "{{generation:D}}",
              "contextMarker": "{{context:D}}",
              "identityState": "matched",
              "identityMarker": "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA",
              "producer": "BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB",
              "cliVersion": "1.4.5/private",
              "planTier": "Pro\u0001Bad",
              "contentAccepted": true,
              "sequence": 1,
              "lastReceivedAt": "2026-01-01T12:00:00.0000000+00:00",
              "contentReceivedAt": "2026-01-01T12:00:00.0000000+00:00",
              "conflict": false,
              "windows": [
                { "id": "gemini-weekly", "remainingFraction": 0.5, "resetsAt": "2026-07-06T07:50:32.0000000+00:00" }
              ]
            }
            """;

        Assert.Equal(
            AntigravitySnapshotParseOutcome.Success,
            AntigravityCaptureSnapshotSerializer.TryRead(
                Encoding.UTF8.GetBytes(json),
                out var snapshot));
        Assert.NotNull(snapshot);
        Assert.Null(snapshot.PlanTier);
        Assert.Null(snapshot.CliVersion);
        Assert.True(snapshot.HasAcceptedContent);
        Assert.Single(snapshot.Windows);
    }

    [Fact]
    public void VersionTwoRoundTripPreservesAcceptanceWithoutContent()
    {
        var generation = Guid.NewGuid();
        var context = Guid.NewGuid();
        var snapshot = new AntigravityCaptureSnapshot(
            AntigravityCaptureSnapshotSerializer.CurrentVersion,
            generation,
            context,
            AntigravitySnapshotIdentityState.IdentityUnavailable,
            IdentityMarker: null,
            ProducerMarker: null,
            CliVersion: null,
            PlanTier: null,
            HasAcceptedContent: false,
            Sequence: 1,
            Start,
            Start,
            Conflict: false,
            []);
        using var stream = new MemoryStream();

        AntigravityCaptureSnapshotSerializer.Write(stream, snapshot);

        Assert.Equal(
            AntigravitySnapshotParseOutcome.Success,
            AntigravityCaptureSnapshotSerializer.TryRead(
                stream.ToArray(),
                out var read));
        Assert.NotNull(read);
        Assert.False(read.HasAcceptedContent);
        Assert.Empty(read.Windows);
    }

    [Fact]
    public void VersionTwoRejectsNonemptyWindowsWithoutAcceptedContent()
    {
        var generation = Guid.NewGuid();
        var context = Guid.NewGuid();
        var json = $$"""
            {
              "version": 2,
              "generation": "{{generation:D}}",
              "contextMarker": "{{context:D}}",
              "identityState": "identityUnavailable",
              "contentAccepted": false,
              "sequence": 1,
              "lastReceivedAt": "{{Start:O}}",
              "contentReceivedAt": "{{Start:O}}",
              "conflict": false,
              "windows": [
                { "id": "gemini-weekly", "remainingFraction": 0.5 }
              ]
            }
            """;

        Assert.Equal(
            AntigravitySnapshotParseOutcome.Malformed,
            AntigravityCaptureSnapshotSerializer.TryRead(
                Encoding.UTF8.GetBytes(json),
                out var snapshot));
        Assert.Null(snapshot);
    }

    [Fact]
    public void LegacyNonemptySnapshotIsTreatedAsAccepted()
    {
        var generation = Guid.NewGuid();
        var context = Guid.NewGuid();
        var json = LegacyJson(
            generation,
            context,
            matched: true,
            identityMarker: "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA",
            producer: null,
            windows: """[{ "id": "gemini-weekly", "remainingFraction": 0.25 }]""");

        Assert.Equal(
            AntigravitySnapshotParseOutcome.Success,
            AntigravityCaptureSnapshotSerializer.TryRead(
                Encoding.UTF8.GetBytes(json),
                out var snapshot));
        Assert.NotNull(snapshot);
        Assert.True(snapshot.HasAcceptedContent);
        Assert.Single(snapshot.Windows);
    }

    [Fact]
    public void LegacyMatchedEmptySnapshotIsTreatedAsAccepted()
    {
        var generation = Guid.NewGuid();
        var context = Guid.NewGuid();
        var json = LegacyJson(
            generation,
            context,
            matched: true,
            identityMarker: "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA",
            producer: null,
            windows: "[]");

        Assert.Equal(
            AntigravitySnapshotParseOutcome.Success,
            AntigravityCaptureSnapshotSerializer.TryRead(
                Encoding.UTF8.GetBytes(json),
                out var snapshot));
        Assert.NotNull(snapshot);
        Assert.True(snapshot.HasAcceptedContent);
        Assert.Empty(snapshot.Windows);
    }

    [Fact]
    public void LegacyIdentityFailureWithProducerIsTreatedAsAccepted()
    {
        var generation = Guid.NewGuid();
        var context = Guid.NewGuid();
        var json = LegacyJson(
            generation,
            context,
            matched: false,
            identityMarker: null,
            producer: "BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB",
            windows: "[]");

        Assert.Equal(
            AntigravitySnapshotParseOutcome.Success,
            AntigravityCaptureSnapshotSerializer.TryRead(
                Encoding.UTF8.GetBytes(json),
                out var snapshot));
        Assert.NotNull(snapshot);
        Assert.True(snapshot.HasAcceptedContent);
        Assert.Empty(snapshot.Windows);
    }

    [Fact]
    public void AmbiguousLegacyIdentityFailureWithoutContentIsNotGuessed()
    {
        var generation = Guid.NewGuid();
        var context = Guid.NewGuid();
        var json = LegacyJson(
            generation,
            context,
            matched: false,
            identityMarker: null,
            producer: null,
            windows: "[]");

        Assert.Equal(
            AntigravitySnapshotParseOutcome.AmbiguousLegacy,
            AntigravityCaptureSnapshotSerializer.TryRead(
                Encoding.UTF8.GetBytes(json),
                out var snapshot));
        Assert.Null(snapshot);
    }

    private static byte[] InvalidByteAt(string json, string token)
    {
        var index = json.IndexOf(token, StringComparison.Ordinal);
        Assert.True(index >= 0);
        var bytes = Encoding.UTF8.GetBytes(json);
        var offset = Encoding.UTF8.GetByteCount(json.AsSpan(0, index));
        bytes[offset] = 0xFF;
        return bytes;
    }

    private static string LegacyJson(
        Guid generation,
        Guid context,
        bool matched,
        string? identityMarker,
        string? producer,
        string windows)
    {
        var identityMarkerField = identityMarker is null
            ? string.Empty
            : $$"""
              "identityMarker": "{{identityMarker}}",
              """;
        var producerField = producer is null
            ? string.Empty
            : $$"""
              "producer": "{{producer}}",
              """;
        return $$"""
            {
              "version": 1,
              "generation": "{{generation:D}}",
              "contextMarker": "{{context:D}}",
              "identityState": "{{(matched ? "matched" : "identityUnavailable")}}",
            {{identityMarkerField}}{{producerField}}  "sequence": 1,
              "lastReceivedAt": "{{Start:O}}",
              "contentReceivedAt": "{{Start:O}}",
              "conflict": false,
              "windows": {{windows}}
            }
            """;
    }
}
