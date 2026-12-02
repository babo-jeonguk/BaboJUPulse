using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeCaptureConflictTests : ClaudeCodeCaptureTestBase
{
    [Fact]
    public void DifferentProducersWithDifferentContentBeyondTheWindowBecomeConflicted()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context) = ReadEnrollment(store);

        Assert.True(store.Write(generation, context, Payload(10m, 20m, "session-a")));
        time.Advance(TimeSpan.FromSeconds(30));
        Assert.True(store.Write(generation, context, Payload(11m, 21m, "session-b")));

        Assert.Equal(QuotaFailureKind.Conflict, store.Read(generation, context).Failure);
        var snapshot = ReadSnapshotFile(generation);
        Assert.NotNull(snapshot);
        Assert.True(snapshot.Conflict);
        Assert.Equal(Start, snapshot.ContentReceivedAt);
        Assert.Equal(10m, snapshot.FiveHour?.UsedPercentage);
    }

    [Fact]
    public void AlternatingProducersNeverAdvanceTheValueAge()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context) = ReadEnrollment(store);

        Assert.True(store.Write(generation, context, Payload(10m, 20m, "session-a")));
        var values = new[] { (12m, 22m, "session-b"), (13m, 23m, "session-a"), (14m, 24m, "session-b") };
        foreach (var (fiveHour, sevenDay, sessionId) in values)
        {
            time.Advance(TimeSpan.FromMinutes(5));
            Assert.True(store.Write(generation, context, Payload(fiveHour, sevenDay, sessionId)));
        }

        var snapshot = ReadSnapshotFile(generation);
        Assert.NotNull(snapshot);
        Assert.True(snapshot.Conflict);
        Assert.Equal(Start, snapshot.ContentReceivedAt);
        Assert.Equal(10m, snapshot.FiveHour?.UsedPercentage);
        Assert.Equal(Start.AddMinutes(15), snapshot.LastReceivedAt);
    }

    [Fact]
    public void DelayedWriterCannotAdvanceTheValueAge()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context) = ReadEnrollment(store);

        Assert.True(store.Write(generation, context, Payload(10m, 20m, "session-a")));
        time.Advance(TimeSpan.FromSeconds(3));
        Assert.True(store.Write(generation, context, Payload(20m, 30m, "session-a")));

        time.Advance(TimeSpan.FromSeconds(3));
        Assert.False(store.Write(
            generation,
            context,
            Payload(50m, 60m, "session-a"),
            Start.AddSeconds(1)));

        var snapshot = ReadSnapshotFile(generation);
        Assert.NotNull(snapshot);
        Assert.Equal(20m, snapshot.FiveHour?.UsedPercentage);
        Assert.Equal(Start.AddSeconds(3), snapshot.ContentReceivedAt);
        Assert.Equal(Start.AddSeconds(3), snapshot.LastReceivedAt);
        Assert.Equal(2, snapshot.Sequence);
    }

    [Fact]
    public void LateSelectedProducerReceiptAfterConflictIsRejected()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context) = ReadEnrollment(store);

        Assert.True(store.Write(generation, context, Payload(10m, 20m, "session-a")));
        time.Advance(TimeSpan.FromSeconds(5));
        Assert.True(store.Write(generation, context, Payload(20m, 30m, "session-b")));
        Assert.True(ReadSnapshotFile(generation)?.Conflict);

        Assert.False(store.Write(
            generation,
            context,
            Payload(30m, 40m, "session-a"),
            Start.AddSeconds(2)));

        var snapshot = ReadSnapshotFile(generation);
        Assert.NotNull(snapshot);
        Assert.Equal(Start.AddSeconds(5), snapshot.LastReceivedAt);
        Assert.Equal(10m, snapshot.FiveHour?.UsedPercentage);
    }

    [Fact]
    public void ConflictingWriteAtTheSameTimeIsRejected()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context) = ReadEnrollment(store);

        Assert.True(store.Write(generation, context, Payload(10m, 20m)));
        Assert.False(store.Write(generation, context, Payload(11m, 21m)));

        var snapshot = ReadSnapshotFile(generation);
        Assert.NotNull(snapshot);
        Assert.Equal(10m, snapshot.FiveHour?.UsedPercentage);
        Assert.Equal(1, snapshot.Sequence);
    }

    [Fact]
    public void ClockRollbackIsRejected()
    {
        var time = new ManualTimeProvider(Start.AddMinutes(10));
        var store = CreateEnrolledStore(time);
        var (generation, context) = ReadEnrollment(store);

        Assert.True(store.Write(generation, context, Payload(10m, 20m)));
        time.SetUtcNow(Start);
        Assert.False(store.Write(generation, context, Payload(11m, 21m)));

        var snapshot = ReadSnapshotFile(generation);
        Assert.NotNull(snapshot);
        Assert.Equal(10m, snapshot.FiveHour?.UsedPercentage);
        Assert.Equal(Start.AddMinutes(10), snapshot.LastReceivedAt);
    }

    [Fact]
    public void ConflictClearsOnlyWhenARetainedValueIsObservedAgain()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context) = ReadEnrollment(store);
        Assert.True(store.Write(generation, context, Payload(10m, 20m, "session-a")));
        time.Advance(TimeSpan.FromSeconds(1));
        Assert.True(store.Write(generation, context, Payload(11m, 21m, "session-b")));
        Assert.Equal(QuotaFailureKind.Conflict, store.Read(generation, context).Failure);

        time.Advance(TimeSpan.FromSeconds(3));
        Assert.True(store.Write(generation, context, Payload(12m, 22m, "session-a")));
        Assert.Equal(QuotaFailureKind.Conflict, store.Read(generation, context).Failure);

        time.Advance(TimeSpan.FromSeconds(3));
        Assert.True(store.Write(generation, context, Payload(10m, 20m, "session-a")));
        var snapshot = store.Read(generation, context).Snapshot;
        Assert.NotNull(snapshot);
        Assert.False(snapshot.Conflict);
        Assert.Equal(Start, snapshot.ContentReceivedAt);
        Assert.Equal(10m, snapshot.FiveHour?.UsedPercentage);
    }

    [Fact]
    public void IdenticalContentFromAnotherProducerClearsConflictWithoutAdvancingValueAge()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context) = ReadEnrollment(store);
        Assert.True(store.Write(generation, context, Payload(10m, 20m, "session-a")));
        time.Advance(TimeSpan.FromSeconds(3));
        Assert.True(store.Write(generation, context, Payload(10m, 20m, "session-b")));

        var snapshot = store.Read(generation, context).Snapshot;
        Assert.NotNull(snapshot);
        Assert.False(snapshot.Conflict);
        Assert.Equal(Start, snapshot.ContentReceivedAt);
        Assert.Equal(Start.AddSeconds(3), snapshot.LastReceivedAt);
        Assert.Equal(2, snapshot.Sequence);
    }

    [Fact]
    public async Task RemovalDeletesOwnedTargetsAndAnOldCommandCannotRecreateThem()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context) = ReadEnrollment(store);
        Assert.True(store.Write(generation, context, Payload(10m, 20m)));

        Assert.True(store.Remove(generation, CancellationToken.None));
        var paths = ClaudeCodeCapturePaths.Create(Root, generation);
        Assert.False(File.Exists(paths.MarkerPath));
        Assert.False(File.Exists(paths.SnapshotPath));
        Assert.False(Directory.Exists(paths.GenerationDirectory));

        await ForwardAsync(
            store,
            generation,
            context,
            """{"session_id":"session-a","rate_limits":{"five_hour":{"used_percentage":50}}}""");
        Assert.False(File.Exists(paths.SnapshotPath));
        Assert.Equal(QuotaFailureKind.NotAvailable, store.Read(generation, context).Failure);
    }

    [Fact]
    public async Task RemovalRetainsUnrelatedFilesInTheGenerationDirectory()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, _) = ReadEnrollment(store);
        var paths = ClaudeCodeCapturePaths.Create(Root, generation);
        var unrelated = Path.Combine(paths.GenerationDirectory, "unrelated.txt");
        await File.WriteAllTextAsync(unrelated, "keep");

        Assert.True(store.Remove(generation, CancellationToken.None));
        Assert.True(File.Exists(unrelated));
        Assert.False(File.Exists(paths.MarkerPath));
    }

    [Fact]
    public async Task UnsupportedOrMalformedSnapshotIsRejected()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context) = ReadEnrollment(store);
        var paths = ClaudeCodeCapturePaths.Create(Root, generation);

        await File.WriteAllTextAsync(paths.SnapshotPath, """{"version":99}""");
        Assert.Equal(QuotaFailureKind.Unsupported, store.Read(generation, context).Failure);

        await File.WriteAllTextAsync(paths.SnapshotPath, """{"version":1""");
        Assert.Equal(QuotaFailureKind.Malformed, store.Read(generation, context).Failure);
    }

    [Fact]
    public void WrongGenerationOrContextIsACaptureMismatch()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context) = ReadEnrollment(store);
        Assert.True(store.Write(generation, context, Payload(10m, 20m)));

        Assert.Equal(
            QuotaFailureKind.AccountMismatch,
            store.Read(generation, Guid.NewGuid()).Failure);
        Assert.False(store.Write(generation, Guid.NewGuid(), Payload(11m, 21m)));
    }

    [Fact]
    public void OversizedSnapshotIsRejected()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context) = ReadEnrollment(store);
        var paths = Paths(generation);
        File.WriteAllBytes(paths.SnapshotPath, new byte[ClaudeCodeCapturePaths.MaximumFileBytes + 1]);

        Assert.Equal(QuotaFailureKind.Malformed, store.Read(generation, context).Failure);
    }

    [Fact]
    public void SnapshotTimestampOrderingIsValidated()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context) = ReadEnrollment(store);
        WriteRawSnapshot(Paths(generation), SnapshotJson(
            generation,
            context,
            sequence: 1,
            lastReceivedAt: Start,
            contentReceivedAt: Start.AddMinutes(1)));

        Assert.Equal(QuotaFailureKind.Malformed, store.Read(generation, context).Failure);
    }

    [Fact]
    public void UnsupportedMarkerVersionIsRejected()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context) = ReadEnrollment(store);
        WriteRawMarker(
            Paths(generation),
            $$"""{"version":99,"generation":"{{generation:D}}","contextMarker":"{{context:D}}"}""");

        Assert.Equal(QuotaFailureKind.Unsupported, store.Read(generation, context).Failure);
        Assert.False(store.Write(generation, context, Payload(10m, 20m)));
    }

    [Fact]
    public void RemovalDeletesLeftoverOwnedTemporaryFiles()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, _) = ReadEnrollment(store);
        var paths = Paths(generation);
        var snapshotTemp = paths.CreateTemporaryPath(ClaudeCodeCapturePaths.SnapshotFileName);
        var markerTemp = paths.CreateTemporaryPath(ClaudeCodeCapturePaths.MarkerFileName);
        File.WriteAllText(snapshotTemp, "partial");
        File.WriteAllText(markerTemp, "partial");

        Assert.True(store.Remove(generation, CancellationToken.None));
        Assert.False(File.Exists(snapshotTemp));
        Assert.False(File.Exists(markerTemp));
    }

    private static string SnapshotJson(
        Guid generation,
        Guid context,
        long sequence,
        DateTimeOffset lastReceivedAt,
        DateTimeOffset contentReceivedAt) =>
        $$"""
        {
          "version": 1,
          "generation": "{{generation:D}}",
          "contextMarker": "{{context:D}}",
          "sequence": {{sequence}},
          "lastReceivedAt": "{{lastReceivedAt.ToUniversalTime():O}}",
          "contentReceivedAt": "{{contentReceivedAt.ToUniversalTime():O}}",
          "conflict": false,
          "windows": {}
        }
        """;
}
