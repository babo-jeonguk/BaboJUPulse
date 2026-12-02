using System.Text;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.Antigravity;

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
        string json)
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return AntigravityStatusLineForwarder.RunAsync(
            input,
            generation,
            context,
            store,
            CancellationToken.None);
    }
}
