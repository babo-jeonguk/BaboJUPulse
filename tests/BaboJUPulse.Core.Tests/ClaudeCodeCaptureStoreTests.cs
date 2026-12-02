using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.ClaudeCode;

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
        var paths = ClaudeCodeCapturePaths.Create(Root, generation);
        var text = await File.ReadAllTextAsync(paths.SnapshotPath);
        Assert.DoesNotContain("private-session", text, StringComparison.Ordinal);
        Assert.DoesNotContain("private/project", text, StringComparison.Ordinal);
        Assert.DoesNotContain("transcript", text, StringComparison.Ordinal);
        Assert.DoesNotContain("spend_limit", text, StringComparison.Ordinal);
        Assert.Contains("2.1.312", text, StringComparison.Ordinal);

        var read = store.Read(generation, context);
        Assert.NotNull(read.Snapshot);
        Assert.Equal(12.5m, read.Snapshot.FiveHour?.UsedPercentage);
        Assert.Equal(0m, read.Snapshot.SevenDay?.UsedPercentage);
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
    public void ChangedContentAdvancesValueAgeOnlyAfterTheConflictWindow()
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
    public async Task ConcurrentWritersLeaveOneCompleteValidSnapshot()
    {
        var (store, generation, context) = CreateStoreWithEnrollment(Start);
        var payloads = CreateConcurrentPayloads();
        var results = await WriteConcurrentlyAsync(store, generation, context, payloads);

        AssertConcurrentSnapshot(generation, results, payloads);
    }
}
