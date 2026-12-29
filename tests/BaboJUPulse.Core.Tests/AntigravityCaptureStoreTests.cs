using BaboJUPulse.Core.Providers.Antigravity;
using BaboJUPulse.Core.Providers.Shared.PassiveCapture;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AntigravityCaptureStoreTests : AntigravityCaptureTestBase
{
    [Fact]
    public async Task MatchedReceiptRetainsFractionalAndZeroWindows()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context, marker) = Enrollment;

        await WriteAsync(store, generation, context, StatusLine(quota: FractionalQuota));

        var read = store.Read(generation, context, marker);
        Assert.Null(read.Failure);
        var snapshot = Assert.IsType<AntigravityCaptureSnapshot>(read.Snapshot);
        var bucket = Assert.Single(snapshot.Windows);
        Assert.Equal("gemini-weekly", bucket.BucketId);
        Assert.Equal(0.25m, bucket.RemainingFraction);
        Assert.Equal(Start, snapshot.ContentReceivedAt);
        Assert.Equal(Start, snapshot.LastReceivedAt);
        Assert.Equal(AntigravitySnapshotIdentityState.Matched, snapshot.IdentityState);
    }

    [Fact]
    public async Task DifferentEmailIsAccountMismatchAndNeverReplacesRetainedValue()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context, marker) = Enrollment;

        await WriteAsync(store, generation, context, StatusLine(quota: FractionalQuota));
        time.Advance(TimeSpan.FromMinutes(1));
        await WriteAsync(store, generation, context, StatusLine(
            email: "other@example.com",
            quota: """{"gemini-weekly":{"remaining_fraction":0.9}}"""));

        var read = store.Read(generation, context, marker);
        Assert.Equal(QuotaFailureKind.AccountMismatch, read.Failure);
        var snapshot = ReadSnapshotFile(generation);
        Assert.NotNull(snapshot);
        Assert.Equal(AntigravitySnapshotIdentityState.Mismatch, snapshot.IdentityState);
        Assert.Equal(0.25m, Assert.Single(snapshot.Windows).RemainingFraction);
        Assert.Equal(Start, snapshot.ContentReceivedAt);
        Assert.Equal(Start.AddMinutes(1), snapshot.LastReceivedAt);
    }

    [Fact]
    public async Task MissingEmailIsIdentityUnavailableAndRetainsValue()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context, marker) = Enrollment;

        await WriteAsync(store, generation, context, StatusLine(quota: FractionalQuota));
        time.Advance(TimeSpan.FromMinutes(1));
        await WriteAsync(store, generation, context, StatusLine(email: null, quota: "{}"));

        Assert.Equal(
            QuotaFailureKind.IdentityUnavailable,
            store.Read(generation, context, marker).Failure);
        Assert.Equal(
            AntigravitySnapshotIdentityState.IdentityUnavailable,
            ReadSnapshotFile(generation)?.IdentityState);

        time.Advance(TimeSpan.FromMinutes(1));
        await WriteAsync(store, generation, context, StatusLine(quota: FractionalQuota));
        Assert.Null(store.Read(generation, context, marker).Failure);
    }

    [Fact]
    public async Task IdenticalReceiptsPreserveValueAgeAndAdvanceLastReceipt()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context, marker) = Enrollment;

        await WriteAsync(store, generation, context, StatusLine(quota: FractionalQuota));
        time.Advance(TimeSpan.FromMinutes(3));
        await WriteAsync(store, generation, context, StatusLine(quota: FractionalQuota));

        var snapshot = Assert.IsType<AntigravityCaptureSnapshot>(
            store.Read(generation, context, marker).Snapshot);
        Assert.Equal(Start, snapshot.ContentReceivedAt);
        Assert.Equal(Start.AddMinutes(3), snapshot.LastReceivedAt);
        Assert.Equal(2, snapshot.Sequence);
    }

    [Fact]
    public async Task ChangedContentFromTheSelectedConversationAdvancesValueAge()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context, marker) = Enrollment;

        await WriteAsync(store, generation, context, StatusLine(quota: FractionalQuota));
        time.Advance(TimeSpan.FromSeconds(3));
        await WriteAsync(store, generation, context, StatusLine(
            quota: """{"gemini-weekly":{"remaining_fraction":0.2}}"""));

        var snapshot = Assert.IsType<AntigravityCaptureSnapshot>(
            store.Read(generation, context, marker).Snapshot);
        Assert.Equal(Start.AddSeconds(3), snapshot.ContentReceivedAt);
        Assert.False(snapshot.Conflict);
    }

    [Fact]
    public async Task AlternatingCachedContentDoesNotBecomeCurrentOrAdvanceValueAge()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context, marker) = Enrollment;
        var valueA = StatusLine(
            quota: FractionalQuota,
            conversationId: "conversation-a");
        var valueB = StatusLine(
            quota: """{"gemini-weekly":{"remaining_fraction":0.9}}""",
            conversationId: "conversation-b");

        await WriteAsync(store, generation, context, valueA);
        time.Advance(TimeSpan.FromMinutes(1));
        await WriteAsync(store, generation, context, valueB);
        Assert.Equal(QuotaFailureKind.Conflict, store.Read(generation, context, marker).Failure);

        time.Advance(TimeSpan.FromMinutes(1));
        await WriteAsync(store, generation, context, valueA);
        var recovered = Assert.IsType<AntigravityCaptureSnapshot>(
            store.Read(generation, context, marker).Snapshot);
        Assert.Equal(Start, recovered.ContentReceivedAt);
        Assert.Equal(0.25m, Assert.Single(recovered.Windows).RemainingFraction);
        Assert.False(recovered.Conflict);

        time.Advance(TimeSpan.FromMinutes(1));
        await WriteAsync(store, generation, context, valueB);
        Assert.Equal(QuotaFailureKind.Conflict, store.Read(generation, context, marker).Failure);
        Assert.Equal(Start, ReadSnapshotFile(generation)?.ContentReceivedAt);
    }

    [Fact]
    public async Task MatchingContentAllowsOrdinaryConversationRolloverToHandOffProducer()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context, marker) = Enrollment;

        await WriteAsync(store, generation, context, StatusLine(
            quota: FractionalQuota,
            conversationId: "conversation-a"));
        time.Advance(TimeSpan.FromMinutes(1));
        await WriteAsync(store, generation, context, StatusLine(
            quota: FractionalQuota,
            conversationId: "conversation-b"));

        var handedOff = Assert.IsType<AntigravityCaptureSnapshot>(
            store.Read(generation, context, marker).Snapshot);
        Assert.Equal(
            AntigravityProducerMarker.Create(generation, context, "conversation-b"),
            handedOff.ProducerMarker);
        Assert.Equal(Start, handedOff.ContentReceivedAt);

        time.Advance(TimeSpan.FromMinutes(1));
        await WriteAsync(store, generation, context, StatusLine(
            quota: """{"gemini-weekly":{"remaining_fraction":0.2}}""",
            conversationId: "conversation-b"));

        var advanced = Assert.IsType<AntigravityCaptureSnapshot>(
            store.Read(generation, context, marker).Snapshot);
        Assert.Equal(Start.AddMinutes(2), advanced.ContentReceivedAt);
    }

    [Fact]
    public async Task MissingProducerMakesChangedContentAmbiguous()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context, marker) = Enrollment;
        var valueA = StatusLine(
            quota: FractionalQuota,
            conversationId: null,
            sessionId: null);
        var valueB = StatusLine(
            quota: """{"gemini-weekly":{"remaining_fraction":0.9}}""",
            conversationId: null,
            sessionId: null);

        await WriteAsync(store, generation, context, valueA);
        time.Advance(TimeSpan.FromMinutes(1));
        await WriteAsync(store, generation, context, valueB);
        Assert.Equal(QuotaFailureKind.Conflict, store.Read(generation, context, marker).Failure);

        time.Advance(TimeSpan.FromMinutes(1));
        await WriteAsync(store, generation, context, valueA);
        var recovered = Assert.IsType<AntigravityCaptureSnapshot>(
            store.Read(generation, context, marker).Snapshot);
        Assert.Equal(Start, recovered.ContentReceivedAt);
        Assert.Equal(0.25m, Assert.Single(recovered.Windows).RemainingFraction);
    }

    [Fact]
    public async Task DelayedEqualTimeAndClockRollbackChangedWritesAreRejected()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context, marker) = Enrollment;

        await WriteAsync(store, generation, context, StatusLine(quota: FractionalQuota));
        var changed = await ParseAsync(StatusLine(
            quota: """{"gemini-weekly":{"remaining_fraction":0.9}}"""));
        Assert.False(store.Write(generation, context, changed, Start));
        Assert.False(store.Write(generation, context, changed, Start.AddSeconds(-1)));

        var snapshot = Assert.IsType<AntigravityCaptureSnapshot>(
            store.Read(generation, context, marker).Snapshot);
        Assert.Equal(0.25m, Assert.Single(snapshot.Windows).RemainingFraction);
        Assert.Equal(Start, snapshot.ContentReceivedAt);
    }

    [Fact]
    public async Task ConcurrentWritersLeaveOneCompleteValidSnapshot()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var enrollment = Enrollment;

        var results = await WriteConcurrentlyAsync(store, enrollment);

        Assert.Equal(1, results.Count(result => result));
        AssertSingleWindow(store, enrollment);
    }

    private static Task<bool[]> WriteConcurrentlyAsync(
        AntigravityCaptureStore store,
        (Guid Generation, Guid Context, string IdentityMarker) enrollment) =>
        Task.WhenAll(CreateConcurrentPayloads().Select(json =>
            Task.Run(() => TryWriteAsync(
                store,
                enrollment.Generation,
                enrollment.Context,
                json))));

    private static string[] CreateConcurrentPayloads() =>
        Enumerable.Range(0, 8)
            .Select(index =>
            {
                var fraction = (index / 10m).ToString(
                    System.Globalization.CultureInfo.InvariantCulture);
                return StatusLine(
                    quota: "{\"bucket\":{\"remaining_fraction\":" + fraction + "}}",
                    conversationId: "conversation-a");
            })
            .ToArray();

    private static void AssertSingleWindow(
        AntigravityCaptureStore store,
        (Guid Generation, Guid Context, string IdentityMarker) enrollment)
    {
        var read = store.Read(
            enrollment.Generation,
            enrollment.Context,
            enrollment.IdentityMarker);
        Assert.Null(read.Failure);
        Assert.Single(Assert.IsType<AntigravityCaptureSnapshot>(read.Snapshot).Windows);
    }

    [Fact]
    public async Task RestartPreservesValueContentTime()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context, marker) = Enrollment;
        await WriteAsync(store, generation, context, StatusLine(quota: FractionalQuota));

        var restarted = new AntigravityCaptureStore(Root, new ManualTimeProvider(Start.AddHours(1)));
        var snapshot = Assert.IsType<AntigravityCaptureSnapshot>(
            restarted.Read(generation, context, marker).Snapshot);
        Assert.Equal(Start, snapshot.ContentReceivedAt);
        Assert.Equal(Start, snapshot.LastReceivedAt);
    }

    [Fact]
    public async Task EmptyQuotaReceiptIsAvailableWithNoWindowsAndNotZero()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context, marker) = Enrollment;

        await WriteAsync(store, generation, context, StatusLine(quota: "{}"));

        var read = store.Read(generation, context, marker);
        Assert.Null(read.Failure);
        Assert.Empty(Assert.IsType<AntigravityCaptureSnapshot>(read.Snapshot).Windows);
    }

    [Fact]
    public async Task EmptyReceiptDoesNotLetDifferentProducerPublishWindows()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context, marker) = Enrollment;
        const string otherQuota = """{"gemini-weekly":{"remaining_fraction":0.9}}""";

        await WriteAsync(store, generation, context, StatusLine(
            quota: FractionalQuota,
            conversationId: "conversation-a"));
        time.Advance(TimeSpan.FromMinutes(1));
        await WriteAsync(store, generation, context, StatusLine(
            quota: "{}",
            conversationId: "conversation-a"));

        var acceptedEmpty = Assert.IsType<AntigravityCaptureSnapshot>(
            store.Read(generation, context, marker).Snapshot);
        Assert.Empty(acceptedEmpty.Windows);
        Assert.True(acceptedEmpty.HasAcceptedContent);
        Assert.Equal(Start.AddMinutes(1), acceptedEmpty.ContentReceivedAt);

        time.Advance(TimeSpan.FromMinutes(1));
        await WriteAsync(store, generation, context, StatusLine(
            quota: otherQuota,
            conversationId: "conversation-b"));

        Assert.Equal(QuotaFailureKind.Conflict, store.Read(generation, context, marker).Failure);
        var conflicted = Assert.IsType<AntigravityCaptureSnapshot>(ReadSnapshotFile(generation));
        Assert.Empty(conflicted.Windows);
        Assert.Equal(Start.AddMinutes(1), conflicted.ContentReceivedAt);
        Assert.Equal(Start.AddMinutes(2), conflicted.LastReceivedAt);
    }

    [Fact]
    public async Task EmptyReceiptDoesNotLetUnknownProducerPublishWindows()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context, marker) = Enrollment;

        await WriteAsync(store, generation, context, StatusLine(
            quota: FractionalQuota,
            conversationId: "conversation-a"));
        time.Advance(TimeSpan.FromMinutes(1));
        await WriteAsync(store, generation, context, StatusLine(
            quota: "{}",
            conversationId: "conversation-a"));
        time.Advance(TimeSpan.FromMinutes(1));
        await WriteAsync(store, generation, context, StatusLine(
            quota: """{"gemini-weekly":{"remaining_fraction":0.9}}""",
            conversationId: null,
            sessionId: null));

        Assert.Equal(QuotaFailureKind.Conflict, store.Read(generation, context, marker).Failure);
        var snapshot = Assert.IsType<AntigravityCaptureSnapshot>(ReadSnapshotFile(generation));
        Assert.Empty(snapshot.Windows);
        Assert.Equal(Start.AddMinutes(1), snapshot.ContentReceivedAt);
    }

    [Fact]
    public async Task EmptyToNonEmptyFromSelectedProducerAdvancesValueAge()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context, marker) = Enrollment;

        await WriteAsync(store, generation, context, StatusLine(
            quota: FractionalQuota,
            conversationId: "conversation-a"));
        time.Advance(TimeSpan.FromMinutes(1));
        await WriteAsync(store, generation, context, StatusLine(
            quota: "{}",
            conversationId: "conversation-a"));
        time.Advance(TimeSpan.FromMinutes(1));
        await WriteAsync(store, generation, context, StatusLine(
            quota: """{"gemini-weekly":{"remaining_fraction":0.2}}""",
            conversationId: "conversation-a"));

        var snapshot = Assert.IsType<AntigravityCaptureSnapshot>(
            store.Read(generation, context, marker).Snapshot);
        Assert.Equal(0.2m, Assert.Single(snapshot.Windows).RemainingFraction);
        Assert.Equal(Start.AddMinutes(2), snapshot.ContentReceivedAt);
        Assert.False(snapshot.Conflict);
    }

    [Fact]
    public async Task FirstMatchingReceiptAfterIdentityFailureIsAdopted()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context, marker) = Enrollment;

        await WriteAsync(store, generation, context, StatusLine(
            email: null,
            quota: FractionalQuota));
        Assert.Equal(
            QuotaFailureKind.IdentityUnavailable,
            store.Read(generation, context, marker).Failure);

        time.Advance(TimeSpan.FromMinutes(1));
        await WriteAsync(store, generation, context, StatusLine(
            quota: FractionalQuota,
            conversationId: "conversation-a"));

        var snapshot = Assert.IsType<AntigravityCaptureSnapshot>(
            store.Read(generation, context, marker).Snapshot);
        Assert.True(snapshot.HasAcceptedContent);
        Assert.Single(snapshot.Windows);
        Assert.Equal(Start.AddMinutes(1), snapshot.ContentReceivedAt);
    }

    [Fact]
    public async Task FirstEmptyReceiptAfterIdentityFailureIsAcceptedAsNoWindows()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context, marker) = Enrollment;

        await WriteAsync(store, generation, context, StatusLine(
            email: null,
            quota: FractionalQuota));
        time.Advance(TimeSpan.FromMinutes(1));
        await WriteAsync(store, generation, context, StatusLine(
            quota: "{}",
            conversationId: "conversation-a"));

        var acceptedEmpty = Assert.IsType<AntigravityCaptureSnapshot>(
            store.Read(generation, context, marker).Snapshot);
        Assert.True(acceptedEmpty.HasAcceptedContent);
        Assert.Empty(acceptedEmpty.Windows);
        Assert.Equal(Start.AddMinutes(1), acceptedEmpty.ContentReceivedAt);

        time.Advance(TimeSpan.FromMinutes(1));
        await WriteAsync(store, generation, context, StatusLine(
            quota: FractionalQuota,
            conversationId: "conversation-a"));

        var snapshot = Assert.IsType<AntigravityCaptureSnapshot>(
            store.Read(generation, context, marker).Snapshot);
        Assert.Single(snapshot.Windows);
        Assert.Equal(Start.AddMinutes(2), snapshot.ContentReceivedAt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("other@example.com")]
    public async Task AcceptedEmptyRetainsProducerAttributionAcrossIdentityFailure(string? email)
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context, marker) = Enrollment;

        await WriteAsync(store, generation, context, StatusLine(
            quota: "{}",
            conversationId: "conversation-a"));
        time.Advance(TimeSpan.FromMinutes(1));
        await WriteAsync(store, generation, context, StatusLine(
            email: email,
            quota: "{}",
            conversationId: "conversation-a"));

        Assert.Equal(
            email is null ? QuotaFailureKind.IdentityUnavailable : QuotaFailureKind.AccountMismatch,
            store.Read(generation, context, marker).Failure);

        time.Advance(TimeSpan.FromMinutes(1));
        await WriteAsync(store, generation, context, StatusLine(
            quota: """{"gemini-weekly":{"remaining_fraction":0.9}}""",
            conversationId: "conversation-b"));

        Assert.Equal(QuotaFailureKind.Conflict, store.Read(generation, context, marker).Failure);
        var snapshot = Assert.IsType<AntigravityCaptureSnapshot>(ReadSnapshotFile(generation));
        Assert.True(snapshot.HasAcceptedContent);
        Assert.Empty(snapshot.Windows);
        Assert.Equal(Start, snapshot.ContentReceivedAt);
    }

    [Fact]
    public async Task DelayedEqualAndRollbackWritesAreRejectedAfterAcceptedEmpty()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context, marker) = Enrollment;

        await WriteAsync(store, generation, context, StatusLine(
            quota: "{}",
            conversationId: "conversation-a"));
        var changed = await ParseAsync(StatusLine(
            quota: """{"gemini-weekly":{"remaining_fraction":0.9}}""",
            conversationId: "conversation-b"));
        Assert.False(store.Write(generation, context, changed, Start));
        Assert.False(store.Write(generation, context, changed, Start.AddSeconds(-1)));

        var snapshot = Assert.IsType<AntigravityCaptureSnapshot>(
            store.Read(generation, context, marker).Snapshot);
        Assert.Empty(snapshot.Windows);
        Assert.Equal(Start, snapshot.ContentReceivedAt);
    }

    [Fact]
    public async Task MatchingEmptyContentHandsOffProducerBeforeChangedContent()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context, marker) = Enrollment;

        await WriteAsync(store, generation, context, StatusLine(
            quota: "{}",
            conversationId: "conversation-a"));
        time.Advance(TimeSpan.FromMinutes(1));
        await WriteAsync(store, generation, context, StatusLine(
            quota: "{}",
            conversationId: "conversation-b"));

        var handedOff = Assert.IsType<AntigravityCaptureSnapshot>(
            store.Read(generation, context, marker).Snapshot);
        Assert.Equal(
            AntigravityProducerMarker.Create(generation, context, "conversation-b"),
            handedOff.ProducerMarker);
        Assert.Equal(Start, handedOff.ContentReceivedAt);

        time.Advance(TimeSpan.FromMinutes(1));
        await WriteAsync(store, generation, context, StatusLine(
            quota: """{"gemini-weekly":{"remaining_fraction":0.2}}""",
            conversationId: "conversation-b"));

        var advanced = Assert.IsType<AntigravityCaptureSnapshot>(
            store.Read(generation, context, marker).Snapshot);
        Assert.Equal(Start.AddMinutes(2), advanced.ContentReceivedAt);
    }

    [Fact]
    public async Task EmptyProducerAmbiguitySurvivesRestart()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context, marker) = Enrollment;

        await WriteAsync(store, generation, context, StatusLine(
            quota: "{}",
            conversationId: "conversation-a"));

        var restarted = new AntigravityCaptureStore(Root, new ManualTimeProvider(Start.AddMinutes(1)));
        await WriteAsync(restarted, generation, context, StatusLine(
            quota: """{"gemini-weekly":{"remaining_fraction":0.9}}""",
            conversationId: "conversation-b"));

        Assert.Equal(QuotaFailureKind.Conflict, restarted.Read(generation, context, marker).Failure);
        var snapshot = Assert.IsType<AntigravityCaptureSnapshot>(ReadSnapshotFile(generation));
        Assert.Empty(snapshot.Windows);
        Assert.Equal(Start, snapshot.ContentReceivedAt);
    }

    [Fact]
    public async Task AmbiguousLegacySnapshotFailsClosedAndIsNotOverwritten()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context, marker) = Enrollment;
        var legacy = await WriteLegacySnapshotAsync(
            generation,
            context,
            matched: false,
            identityMarker: null,
            producer: null,
            windows: "[]");

        Assert.Equal(QuotaFailureKind.Unsupported, store.Read(generation, context, marker).Failure);
        Assert.False(await TryWriteAsync(
            store,
            generation,
            context,
            StatusLine(quota: FractionalQuota)));
        Assert.Equal(legacy, SnapshotText(generation));
    }

    [Fact]
    public async Task LegacyAcceptedEmptyIsMigratedAndStillRejectsOtherProducer()
    {
        var time = new ManualTimeProvider(Start);
        var store = CreateEnrolledStore(time);
        var (generation, context, marker) = Enrollment;
        var producer = AntigravityProducerMarker.Create(generation, context, "conversation-a");
        await WriteLegacySnapshotAsync(
            generation,
            context,
            matched: true,
            identityMarker: marker,
            producer: producer,
            windows: "[]");

        var migrated = Assert.IsType<AntigravityCaptureSnapshot>(
            store.Read(generation, context, marker).Snapshot);
        Assert.True(migrated.HasAcceptedContent);
        Assert.Empty(migrated.Windows);

        time.Advance(TimeSpan.FromMinutes(1));
        await WriteAsync(store, generation, context, StatusLine(
            quota: """{"gemini-weekly":{"remaining_fraction":0.9}}""",
            conversationId: "conversation-b"));

        Assert.Equal(QuotaFailureKind.Conflict, store.Read(generation, context, marker).Failure);
        var snapshot = Assert.IsType<AntigravityCaptureSnapshot>(ReadSnapshotFile(generation));
        AssertCurrentSnapshotVersion(snapshot);
        Assert.True(snapshot.HasAcceptedContent);
        Assert.Empty(snapshot.Windows);
        Assert.Equal(Start, snapshot.ContentReceivedAt);
    }

    [Fact]
    public async Task MalformedAndOversizedSnapshotsFailClosed()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context, marker) = Enrollment;
        var paths = PassiveCapturePaths.Create(Root, generation, PassiveCaptureLayout.Antigravity);

        await File.WriteAllTextAsync(paths.SnapshotPath, "{not-json");
        Assert.Equal(QuotaFailureKind.Malformed, store.Read(generation, context, marker).Failure);

        await File.WriteAllBytesAsync(
            paths.SnapshotPath,
            new byte[PassiveCapturePaths.MaximumFileBytes + 1]);
        Assert.Equal(QuotaFailureKind.Malformed, store.Read(generation, context, marker).Failure);
    }

    [Fact]
    public async Task AnOversizedSnapshotIsReplacedByTheNextReceipt()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context, marker) = Enrollment;
        var paths = PassiveCapturePaths.Create(Root, generation, PassiveCaptureLayout.Antigravity);
        await File.WriteAllBytesAsync(
            paths.SnapshotPath,
            new byte[PassiveCapturePaths.MaximumFileBytes + 1]);

        await WriteAsync(store, generation, context, StatusLine(quota: FractionalQuota));

        var read = store.Read(generation, context, marker);
        Assert.Null(read.Failure);
        var snapshot = Assert.IsType<AntigravityCaptureSnapshot>(read.Snapshot);
        var bucket = Assert.Single(snapshot.Windows);
        Assert.Equal("gemini-weekly", bucket.BucketId);
        Assert.Equal(0.25m, bucket.RemainingFraction);
    }

    [Fact]
    public async Task ASnapshotThatCannotBeReadMustNotBeReplaced()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context, _) = Enrollment;
        await WriteAsync(store, generation, context, StatusLine(quota: FractionalQuota));
        var paths = PassiveCapturePaths.Create(Root, generation, PassiveCaptureLayout.Antigravity);

        using (new FileStream(paths.SnapshotPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Equal(
                PassiveCaptureFileReadStatus.Failed,
                PassiveCaptureFileOperations.ReadBounded(paths.SnapshotPath).Status);
            Assert.False(AntigravitySnapshotFile.ReadExisting(paths, generation, context).CanWrite);
        }

        Assert.True(AntigravitySnapshotFile.ReadExisting(paths, generation, context).CanWrite);
    }

    [Fact]
    public async Task RemovalInvalidatesGenerationAndOldWriterCannotRecreateState()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context, marker) = Enrollment;
        await WriteAsync(store, generation, context, StatusLine(quota: FractionalQuota));

        Assert.True(store.Remove(generation, CancellationToken.None));
        Assert.False(await TryWriteAsync(store, generation, context, StatusLine(quota: FractionalQuota)));
        Assert.Equal(QuotaFailureKind.NotAvailable, store.Read(generation, context, marker).Failure);
    }
}
