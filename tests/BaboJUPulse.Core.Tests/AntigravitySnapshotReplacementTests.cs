using BaboJUPulse.Core.Providers.Antigravity;
using BaboJUPulse.Core.Providers.Shared.PassiveCapture;

namespace BaboJUPulse.Core.Tests;

public sealed class AntigravitySnapshotReplacementTests : AntigravityCaptureTestBase
{
    [Fact]
    public async Task AnOversizedSnapshotIsReplacedByTheNextReceipt()
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(Start));
        var (generation, context, marker) = Enrollment;
        await WriteOversizedSnapshotAsync(generation);

        await WriteAsync(store, generation, context, StatusLine(quota: FractionalQuota));

        var read = store.Read(generation, context, marker);
        Assert.Null(read.Failure);
        var window = Assert.Single(read.Snapshot?.Windows ?? []);
        Assert.Equal("gemini-weekly", window.BucketId);
        Assert.Equal(0.25m, window.RemainingFraction);
    }

    [Fact]
    public async Task ASnapshotThatCannotBeReadMustNotBeReplaced()
    {
        _ = CreateEnrolledStore(new ManualTimeProvider(Start));
        var paths = Paths(Enrollment.Generation);
        await File.WriteAllTextAsync(paths.SnapshotPath, "{not-json");
        Assert.True(CanWrite(paths));

        await using (new FileStream(paths.SnapshotPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.False(CanWrite(paths));
        }

        Assert.True(CanWrite(paths));
    }

    private Task WriteOversizedSnapshotAsync(Guid generation) =>
        File.WriteAllBytesAsync(
            Paths(generation).SnapshotPath,
            new byte[PassiveCapturePaths.MaximumFileBytes + 1]);

    private PassiveCapturePaths Paths(Guid generation) =>
        PassiveCapturePaths.Create(Root, generation, PassiveCaptureLayout.Antigravity);

    private bool CanWrite(PassiveCapturePaths paths) =>
        AntigravitySnapshotFile.ReadExisting(paths, Enrollment.Generation, Enrollment.Context).CanWrite;
}
