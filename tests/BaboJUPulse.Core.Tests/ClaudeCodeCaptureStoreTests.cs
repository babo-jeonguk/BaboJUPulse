using System.Text;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.ClaudeCode;
using BaboJUPulse.Core.Quotas.PassiveCapture;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeCaptureStoreTests : ClaudeCodeCaptureTestBase
{
    [Fact]
    public void EnrollmentCreatesMarkerAndMissingSnapshotIsNotAvailable()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context) = ReadEnrollment(store);
        var paths = ClaudeCodeCapturePaths.Create(Root, generation);

        Assert.True(File.Exists(paths.MarkerPath));
        Assert.False(File.Exists(paths.SnapshotPath));
        var read = store.Read(generation, context);
        Assert.Null(read.Snapshot);
        Assert.Equal(QuotaFailureKind.NotAvailable, read.Failure);
    }

    [Fact]
    public async Task ForwarderPersistsOnlyAllowlistedFields()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context) = ReadEnrollment(store);
        const string json = """
            {
              "session_id": "private-session",
              "cwd": "/private/project",
              "transcript_path": "/private/transcript",
              "version": "2.1.312",
              "rate_limits": {
                "five_hour": { "used_percentage": 12.5, "resets_at": 1893456000 },
                "seven_day": { "used_percentage": 0 },
                "spend_limit": { "used_percentage": 99 }
              }
            }
            """;

        await ForwardAsync(store, generation, context, json);
        var text = await ReadSnapshotTextAsync(generation);
        Assert.DoesNotContain("private-session", text, StringComparison.Ordinal);
        Assert.DoesNotContain("private/project", text, StringComparison.Ordinal);
        Assert.DoesNotContain("transcript", text, StringComparison.Ordinal);
        Assert.DoesNotContain("spend_limit", text, StringComparison.Ordinal);
        Assert.Contains("\"producer\"", text, StringComparison.Ordinal);
        Assert.Contains("2.1.312", text, StringComparison.Ordinal);

        var read = store.Read(generation, context);
        Assert.NotNull(read.Snapshot);
        Assert.Equal(12.5m, read.Snapshot.FiveHour?.UsedPercentage);
        Assert.Equal(0m, read.Snapshot.SevenDay?.UsedPercentage);
    }

    [Fact]
    public async Task InvalidEncodingLeavesExistingSnapshotAndMarkerUnchanged()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context) = ReadEnrollment(store);
        await ForwardAsync(
            store,
            generation,
            context,
            """{"session_id":"session-a","rate_limits":{"five_hour":{"used_percentage":12.5}}}""");

        var paths = Paths(generation);
        var expectedSnapshot = await File.ReadAllBytesAsync(paths.SnapshotPath);
        var expectedMarker = await File.ReadAllBytesAsync(paths.MarkerPath);

        foreach (var utf8 in InvalidEncodingCases())
        {
            await ForwardAsync(store, generation, context, utf8);
        }

        await AssertCaptureFilesUnchangedAsync(paths, expectedSnapshot, expectedMarker);
        var read = store.Read(generation, context);
        Assert.Null(read.Failure);
        Assert.Equal(Start, read.Snapshot?.ContentReceivedAt);
        Assert.Equal(Start, read.Snapshot?.LastReceivedAt);
        Assert.Equal(1, read.Snapshot?.Sequence);
    }

    [Fact]
    public async Task InvalidEncodingWithoutPriorSnapshotCreatesNothing()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context) = ReadEnrollment(store);
        var paths = Paths(generation);
        var expectedMarker = await File.ReadAllBytesAsync(paths.MarkerPath);

        foreach (var utf8 in InvalidEncodingCases())
        {
            await ForwardAsync(store, generation, context, utf8);
        }

        await AssertNoSnapshotAndMarkerUnchangedAsync(paths, expectedMarker);
    }

    [Fact]
    public async Task ValidMultibyteUtf8IsPersisted()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context) = ReadEnrollment(store);

        await ForwardAsync(
            store,
            generation,
            context,
            """{"session_id":"세션-a","version":"2.1.312","rate_limits":{"five_hour":{"used_percentage":0}}}""");

        var read = store.Read(generation, context);
        Assert.Null(read.Failure);
        Assert.NotNull(read.Snapshot);
        Assert.Equal(
            ClaudeCodeProducerMarker.Create(generation, context, "세션-a"),
            read.Snapshot.ProducerMarker);
        Assert.Equal(0m, read.Snapshot.FiveHour?.UsedPercentage);
    }

    [Fact]
    public void ProducerMarkerIsScopedToTheEnrollmentAndSession()
    {
        var generation = Guid.NewGuid();
        var context = Guid.NewGuid();
        var first = ClaudeCodeProducerMarker.Create(generation, context, "session-a");
        var same = ClaudeCodeProducerMarker.Create(generation, context, "session-a");
        var otherSession = ClaudeCodeProducerMarker.Create(generation, context, "session-b");
        var otherEnrollment = ClaudeCodeProducerMarker.Create(Guid.NewGuid(), context, "session-a");

        Assert.Equal(first, same);
        Assert.NotEqual(first, otherSession);
        Assert.NotEqual(first, otherEnrollment);
        Assert.Equal(ClaudeCodeProducerMarker.Length, first.Length);
    }

    [Fact]
    public void InvalidEncodingInSnapshotAndMarkerFailsSafelyAsMalformed()
    {
        var generation = Guid.NewGuid();
        var context = Guid.NewGuid();
        var snapshotJson = $$"""
            {
              "version": 2,
              "generation": "{{generation:D}}",
              "contextMarker": "{{context:D}}",
              "producer": "BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB",
              "cliVersion": "2.1.312",
              "sequence": 1,
              "lastReceivedAt": "{{Start:O}}",
              "contentReceivedAt": "{{Start:O}}",
              "conflict": false,
              "windows": { "fiveHour": { "usedPercentage": 10 } },
              "ignored": { "nested": "value" }
            }
            """;
        var markerJson = $$"""
            {
              "version": 1,
              "generation": "{{generation:D}}",
              "contextMarker": "{{context:D}}"
            }
            """;
        var snapshotCases = new[]
        {
            InvalidByteAt(snapshotJson, "value"),
            InvalidByteAt(snapshotJson, "nested"),
            InvalidByteAt(snapshotJson, "2.1.312"),
            InvalidByteAt(snapshotJson, "cliVersion"),
            Encoding.UTF8.GetBytes(snapshotJson.Replace("value", "\\uD800", StringComparison.Ordinal)),
            [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(snapshotJson)],
        };
        var markerCases = new[]
        {
            InvalidByteAt(markerJson, "generation"),
            InvalidByteAt(markerJson, "contextMarker"),
            Encoding.UTF8.GetBytes(markerJson.Replace(generation.ToString("D"), "\\uD800", StringComparison.Ordinal)),
            [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(markerJson)],
        };

        foreach (var utf8 in snapshotCases)
        {
            Assert.Equal(
                ClaudeCodeSnapshotParseOutcome.Malformed,
                ClaudeCodeCaptureSnapshotSerializer.TryRead(utf8, out var snapshot));
            Assert.Null(snapshot);
        }

        foreach (var utf8 in markerCases)
        {
            Assert.Equal(
                ClaudeCodeMarkerParseOutcome.Malformed,
                ClaudeCodeCaptureMarkerSerializer.TryRead(utf8, out var marker));
            Assert.Null(marker);
        }
    }

    [Fact]
    public void IdenticalReceiptsPreserveValueAgeAndAdvanceLastReceipt()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context) = ReadEnrollment(store);
        var payload = Payload(10m, 20m);

        Assert.True(store.Write(generation, context, payload));
        time.Advance(TimeSpan.FromMinutes(3));
        Assert.True(store.Write(generation, context, payload));

        var read = store.Read(generation, context);
        Assert.NotNull(read.Snapshot);
        Assert.Equal(Start, read.Snapshot.ContentReceivedAt);
        Assert.Equal(Start.AddMinutes(3), read.Snapshot.LastReceivedAt);
        Assert.Equal(2, read.Snapshot.Sequence);
    }

    [Fact]
    public void ChangedContentFromTheSelectedProducerAdvancesValueAge()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context) = ReadEnrollment(store);

        Assert.True(store.Write(generation, context, Payload(10m, 20m)));
        time.Advance(TimeSpan.FromSeconds(3));
        Assert.True(store.Write(generation, context, Payload(11m, 21m)));

        var read = store.Read(generation, context);
        Assert.NotNull(read.Snapshot);
        Assert.Equal(Start.AddSeconds(3), read.Snapshot.ContentReceivedAt);
        Assert.False(read.Snapshot.Conflict);
    }

    [Fact]
    public void ChangedContentFromADifferentProducerDoesNotAdvanceValueAge()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context) = ReadEnrollment(store);

        Assert.True(store.Write(generation, context, Payload(10m, 20m, "session-a")));
        time.Advance(TimeSpan.FromMinutes(5));
        Assert.True(store.Write(generation, context, Payload(11m, 21m, "session-b")));

        Assert.Equal(QuotaFailureKind.Conflict, store.Read(generation, context).Failure);
        var snapshot = ReadSnapshotFile(generation);
        Assert.NotNull(snapshot);
        Assert.True(snapshot.Conflict);
        Assert.Equal(Start, snapshot.ContentReceivedAt);
        Assert.Equal(10m, snapshot.FiveHour?.UsedPercentage);
        Assert.Equal(Start.AddMinutes(5), snapshot.LastReceivedAt);
    }

    [Fact]
    public void VersionOneSnapshotUpgradesAndPersistsTheProducerOnIdenticalContent()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context) = ReadEnrollment(store);
        WriteRawSnapshot(Paths(generation), VersionOneSnapshotJson(
            generation,
            context,
            lastReceivedAt: Start,
            contentReceivedAt: Start));

        time.Advance(TimeSpan.FromMinutes(2));
        Assert.True(store.Write(generation, context, Payload(10m, 20m, "session-a")));

        var snapshot = ReadSnapshotFile(generation);
        Assert.NotNull(snapshot);
        Assert.Equal(
            ClaudeCodeCaptureSnapshotSerializer.CurrentVersion,
            snapshot.Version);
        Assert.NotNull(snapshot.ProducerMarker);
        Assert.Equal(Start, snapshot.ContentReceivedAt);
        Assert.Equal(Start.AddMinutes(2), snapshot.LastReceivedAt);
    }

    [Fact]
    public void VersionOneSnapshotUpgradesOnAnEqualTimeIdenticalReceipt()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context) = ReadEnrollment(store);
        WriteRawSnapshot(Paths(generation), VersionOneSnapshotJson(
            generation,
            context,
            lastReceivedAt: Start,
            contentReceivedAt: Start));

        Assert.True(store.Write(generation, context, Payload(10m, 20m, "session-a")));

        var snapshot = ReadSnapshotFile(generation);
        Assert.NotNull(snapshot);
        Assert.Equal(
            ClaudeCodeCaptureSnapshotSerializer.CurrentVersion,
            snapshot.Version);
        Assert.NotNull(snapshot.ProducerMarker);
        Assert.Equal(Start, snapshot.ContentReceivedAt);
    }

    [Fact]
    public void VersionOneSnapshotSelectsTheFirstWriterAndThenRejectsADifferentProducer()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context) = ReadEnrollment(store);
        WriteRawSnapshot(Paths(generation), VersionOneSnapshotJson(
            generation,
            context,
            lastReceivedAt: Start,
            contentReceivedAt: Start));

        time.Advance(TimeSpan.FromMinutes(1));
        Assert.True(store.Write(generation, context, Payload(11m, 21m, "session-a")));
        var migrated = ReadSnapshotFile(generation);
        Assert.NotNull(migrated);
        Assert.Equal(
            ClaudeCodeCaptureSnapshotSerializer.CurrentVersion,
            migrated.Version);
        Assert.NotNull(migrated.ProducerMarker);
        Assert.False(migrated.Conflict);
        Assert.Equal(Start, migrated.ContentReceivedAt);
        Assert.Equal(11m, migrated.FiveHour?.UsedPercentage);

        time.Advance(TimeSpan.FromMinutes(1));
        Assert.True(store.Write(generation, context, Payload(30m, 40m, "session-b")));
        var conflicted = ReadSnapshotFile(generation);
        Assert.NotNull(conflicted);
        Assert.True(conflicted.Conflict);
        Assert.Equal(Start, conflicted.ContentReceivedAt);
        Assert.Equal(11m, conflicted.FiveHour?.UsedPercentage);
    }

    [Fact]
    public async Task ConcurrentWritersLeaveOneCompleteValidSnapshot()
    {
        var (store, generation, context) = CreateStoreWithEnrollment(Start);
        var payloads = CreateConcurrentPayloads();
        var results = await WriteConcurrentlyAsync(store, generation, context, payloads);

        AssertConcurrentSnapshot(generation, results, payloads);
    }

    private static string VersionOneSnapshotJson(
        Guid generation,
        Guid context,
        DateTimeOffset lastReceivedAt,
        DateTimeOffset contentReceivedAt) =>
        $$"""
        {
          "version": 1,
          "generation": "{{generation:D}}",
          "contextMarker": "{{context:D}}",
          "sequence": 1,
          "lastReceivedAt": "{{lastReceivedAt.ToUniversalTime():O}}",
          "contentReceivedAt": "{{contentReceivedAt.ToUniversalTime():O}}",
          "conflict": false,
          "windows": {
            "fiveHour": { "usedPercentage": 10 },
            "sevenDay": { "usedPercentage": 20 }
          }
        }
        """;

    private static byte[] InvalidByteAt(string json, string token)
    {
        var index = json.IndexOf(token, StringComparison.Ordinal);
        Assert.True(index >= 0);
        var bytes = Encoding.UTF8.GetBytes(json);
        var offset = Encoding.UTF8.GetByteCount(json.AsSpan(0, index));
        bytes[offset] = 0xFF;
        return bytes;
    }

    private static async Task AssertCaptureFilesUnchangedAsync(
        PassiveCapturePaths paths,
        byte[] expectedSnapshot,
        byte[] expectedMarker)
    {
        Assert.Equal(expectedSnapshot, await File.ReadAllBytesAsync(paths.SnapshotPath));
        Assert.Equal(expectedMarker, await File.ReadAllBytesAsync(paths.MarkerPath));
        Assert.Empty(Directory.GetFiles(paths.GenerationDirectory, "*.tmp"));
    }

    private static async Task AssertNoSnapshotAndMarkerUnchangedAsync(
        PassiveCapturePaths paths,
        byte[] expectedMarker)
    {
        Assert.False(File.Exists(paths.SnapshotPath));
        Assert.Equal(expectedMarker, await File.ReadAllBytesAsync(paths.MarkerPath));
        Assert.Empty(Directory.GetFiles(paths.GenerationDirectory, "*.tmp"));
    }

    private static byte[][] InvalidEncodingCases() =>
    [
        [.. Encoding.UTF8.GetBytes("{\"session_id\":\"session-"), 0xFF, .. Encoding.UTF8.GetBytes("\",\"rate_limits\":{}}")],
        [.. Encoding.UTF8.GetBytes("{\"session_id\":\"session-a\",\"rate_limits\":{},\""), 0xFF, .. Encoding.UTF8.GetBytes("\":1}")],
        [.. Encoding.UTF8.GetBytes("{\"session_id\":\"session-a\",\"rate_limits\":{},\"ignored\":{\"nested\":\""), 0xE2, 0x82, .. Encoding.UTF8.GetBytes("\"}}")],
        [.. Encoding.UTF8.GetBytes("{\"session_id\":\"session-a\",\"rate_limits\":{},\"ignored\":{\"nested"), 0xFF, .. Encoding.UTF8.GetBytes("\":1}}")],
        Encoding.UTF8.GetBytes("""{"session_id":"\uD800","rate_limits":{}}"""),
        Encoding.UTF8.GetBytes("""{"session_id":"session-a","\uD800":1,"rate_limits":{}}"""),
        Encoding.UTF8.GetBytes("""{"session_id":"session-a","rate_limits":{},"ignored":"\uD800"}"""),
        [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("""{"session_id":"session-a","rate_limits":{}}""")],
    ];
}
