using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeCaptureConflictTests : ClaudeCodeCaptureTestBase
{
    [Fact]
    public void ConflictingContentWithinTheWindowBecomesUnavailable()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context) = ReadEnrollment(store);

        Assert.True(store.Write(generation, context, Payload(10m, 20m)));
        time.Advance(TimeSpan.FromSeconds(1));
        Assert.True(store.Write(generation, context, Payload(11m, 21m)));

        Assert.Equal(QuotaFailureKind.Conflict, store.Read(generation, context).Failure);
        var snapshot = ReadSnapshotFile(generation);
        Assert.NotNull(snapshot);
        Assert.True(snapshot.Conflict);
        Assert.Equal(Start, snapshot.ContentReceivedAt);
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

        await ForwardAsync(store, generation, context, """{"rate_limits":{"five_hour":{"used_percentage":50}}}""");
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
    public void ConflictClearsOnTheNextConsistentWrite()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context) = ReadEnrollment(store);
        Assert.True(store.Write(generation, context, Payload(10m, 20m)));
        time.Advance(TimeSpan.FromSeconds(1));
        Assert.True(store.Write(generation, context, Payload(11m, 21m)));
        Assert.Equal(QuotaFailureKind.Conflict, store.Read(generation, context).Failure);

        time.Advance(TimeSpan.FromSeconds(3));
        Assert.True(store.Write(generation, context, Payload(11m, 21m)));
        Assert.True(store.Read(generation, context).Snapshot is { Conflict: false });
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
