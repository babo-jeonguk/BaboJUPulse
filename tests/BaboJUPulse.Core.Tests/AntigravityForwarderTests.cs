using System.Text;
using BaboJUPulse.Core.Providers.Antigravity;
using BaboJUPulse.Core.Providers.Shared.PassiveCapture;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AntigravityForwarderTests : AntigravityCaptureTestBase
{
    [Fact]
    public async Task ValidPayloadWritesOnlyTheAllowlistedSnapshot()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context, marker) = Enrollment;

        await ForwardAsync(store, generation, context, StatusLine(quota: FractionalQuota));

        var read = store.Read(generation, context, marker);
        Assert.Null(read.Failure);
        Assert.NotNull(ReadSnapshotFile(generation));
        Assert.DoesNotContain(DefaultEmail, SnapshotText(generation), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(DefaultConversation, SnapshotText(generation), StringComparison.Ordinal);
    }

    [Fact]
    public async Task MalformedAndOversizedInputAreSilentNoOps()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context, _) = Enrollment;

        await ForwardAsync(store, generation, context, "{not-json");
        Assert.Null(ReadSnapshotFile(generation));

        using var oversized = new MemoryStream(new byte[70 * 1024]);
        await AntigravityStatusLineForwarder.RunAsync(
            oversized,
            generation,
            context,
            store,
            CancellationToken.None);
        Assert.Null(ReadSnapshotFile(generation));
    }

    [Fact]
    public async Task InvalidEncodingLeavesExistingSnapshotAndMarkerUnchanged()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context, marker) = Enrollment;
        await ForwardAsync(store, generation, context, StatusLine(quota: FractionalQuota));

        var paths = PassiveCapturePaths.Create(Root, generation, PassiveCaptureLayout.Antigravity);
        var expectedSnapshot = await File.ReadAllBytesAsync(paths.SnapshotPath);
        var expectedMarker = await File.ReadAllBytesAsync(paths.MarkerPath);

        foreach (var utf8 in InvalidEncodingCases())
        {
            await ForwardAsync(store, generation, context, utf8);
        }

        await AssertCaptureFilesUnchangedAsync(paths, expectedSnapshot, expectedMarker);
        var read = store.Read(generation, context, marker);
        Assert.Null(read.Failure);
        Assert.Equal(Start, read.Snapshot?.ContentReceivedAt);
        Assert.Equal(Start, read.Snapshot?.LastReceivedAt);
        Assert.Equal(1, read.Snapshot?.Sequence);
    }

    [Fact]
    public async Task InvalidEncodingWithoutPriorSnapshotCreatesNothing()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context, _) = Enrollment;
        var paths = PassiveCapturePaths.Create(Root, generation, PassiveCaptureLayout.Antigravity);
        var expectedMarker = await File.ReadAllBytesAsync(paths.MarkerPath);

        foreach (var utf8 in InvalidEncodingCases())
        {
            await ForwardAsync(store, generation, context, utf8);
        }

        await AssertNoSnapshotAndMarkerUnchangedAsync(paths, expectedMarker);
    }

    [Fact]
    public async Task InvalidEncodingWithMissingEmailDoesNotCreateIdentityUnavailableSnapshot()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context, marker) = Enrollment;
        var paths = PassiveCapturePaths.Create(Root, generation, PassiveCaptureLayout.Antigravity);

        await ForwardAsync(store, generation, context, MissingEmailInvalidEncoding());

        Assert.False(File.Exists(paths.SnapshotPath));
        Assert.Equal(QuotaFailureKind.NotAvailable, store.Read(generation, context, marker).Failure);
    }

    [Fact]
    public async Task ValidMultibyteUtf8IsPersisted()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context, marker) = Enrollment;

        await ForwardAsync(
            store,
            generation,
            context,
            StatusLine(
                planTier: "플랜 A",
                conversationId: "대화-1",
                quota: """{"버킷-가":{"remaining_fraction":0.25}}"""));

        var read = store.Read(generation, context, marker);
        Assert.Null(read.Failure);
        var snapshot = Assert.IsType<AntigravityCaptureSnapshot>(read.Snapshot);
        Assert.Equal("플랜 A", snapshot.PlanTier);
        Assert.Equal("버킷-가", Assert.Single(snapshot.Windows).BucketId);
    }

    [Fact]
    public async Task OldGenerationCannotWrite()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context, _) = Enrollment;

        await ForwardAsync(store, Guid.NewGuid(), context, StatusLine(quota: FractionalQuota));

        Assert.Null(ReadSnapshotFile(generation));
        Assert.Equal(
            QuotaFailureKind.NotAvailable,
            store.Read(generation, context, Enrollment.IdentityMarker).Failure);
    }

    [Fact]
    public async Task DifferentEmailIsRecordedButValueIsNotAdopted()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context, marker) = Enrollment;

        await ForwardAsync(store, generation, context, StatusLine(
            email: "other@example.com",
            quota: FractionalQuota));

        Assert.Equal(QuotaFailureKind.AccountMismatch, store.Read(generation, context, marker).Failure);
        var snapshot = ReadSnapshotFile(generation);
        Assert.NotNull(snapshot);
        Assert.Equal(AntigravitySnapshotIdentityState.Mismatch, snapshot.IdentityState);
        Assert.Empty(snapshot.Windows);
    }

    [Fact]
    public async Task MissingEmailIsRecordedAsIdentityUnavailable()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context, marker) = Enrollment;

        await ForwardAsync(store, generation, context, StatusLine(email: null, quota: FractionalQuota));

        Assert.Equal(
            QuotaFailureKind.IdentityUnavailable,
            store.Read(generation, context, marker).Failure);
        Assert.Equal(
            AntigravitySnapshotIdentityState.IdentityUnavailable,
            ReadSnapshotFile(generation)?.IdentityState);
    }

    [Theory]
    [InlineData("--capture", "not-a-guid", "--context", "00000000-0000-0000-0000-000000000000")]
    [InlineData("--capture", "00000000-0000-0000-0000-000000000000", null, null)]
    [InlineData("--unknown", "00000000-0000-0000-0000-000000000000", "--context", "00000000-0000-0000-0000-000000000000")]
    public void InvalidArgumentsAreRejected(string first, string? second, string? third, string? fourth)
    {
        var arguments = new List<string> { first };
        if (second is not null)
        {
            arguments.Add(second);
        }

        if (third is not null)
        {
            arguments.Add(third);
        }

        if (fourth is not null)
        {
            arguments.Add(fourth);
        }

        Assert.False(AntigravityStatusLineForwarder.TryReadCaptureArguments(arguments, out _, out _));
    }

    private static Task ForwardAsync(
        AntigravityCaptureStore store,
        Guid generation,
        Guid context,
        string json) =>
        ForwardAsync(store, generation, context, Encoding.UTF8.GetBytes(json));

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

    private static byte[] MissingEmailInvalidEncoding() =>
        [.. Encoding.UTF8.GetBytes("{\"quota\":{},\"ignored\":{\"nested\":\""), 0xFF, .. Encoding.UTF8.GetBytes("\"}}")];

    private static byte[][] InvalidEncodingCases() =>
    [
        MissingEmailInvalidEncoding(),
        [.. Encoding.UTF8.GetBytes("{\"email\":\"dev"), 0xFF, .. Encoding.UTF8.GetBytes("@example.com\",\"quota\":{}}")],
        [.. Encoding.UTF8.GetBytes("{\"email\":\"developer@example.com\",\"quota\":{},\""), 0xFF, .. Encoding.UTF8.GetBytes("\":1}")],
        [.. Encoding.UTF8.GetBytes("{\"email\":\"developer@example.com\",\"quota\":{},\"ignored\":{\"nested\":\""), 0xE2, 0x82, .. Encoding.UTF8.GetBytes("\"}}")],
        [.. Encoding.UTF8.GetBytes("{\"email\":\"developer@example.com\",\"quota\":{},\"ignored\":{\"nested"), 0xFF, .. Encoding.UTF8.GetBytes("\":1}}")],
        [.. Encoding.UTF8.GetBytes("""{"email":"\uD800","quota":{}}""")],
        [.. Encoding.UTF8.GetBytes("""{"email":"developer@example.com","\uD800":1,"quota":{}}""")],
        [.. Encoding.UTF8.GetBytes("""{"email":"developer@example.com","quota":{},"ignored":"\uD800"}""")],
        [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(StatusLine(quota: FractionalQuota))],
    ];
}
