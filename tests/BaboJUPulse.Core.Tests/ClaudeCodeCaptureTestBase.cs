using System.Text;
using BaboJUPulse.Core.Quotas.ClaudeCode;
using BaboJUPulse.Core.Quotas.PassiveCapture;

namespace BaboJUPulse.Core.Tests;

public abstract class ClaudeCodeCaptureTestBase : IDisposable
{
    protected static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "BaboJUPulseClaudeCaptureTests",
        Guid.NewGuid().ToString("N"));

    private (Guid Generation, Guid Context) _enrollment;

    protected ClaudeCodeCaptureTestBase() => Directory.CreateDirectory(_root);

    protected string Root => _root;

    private protected ClaudeCodeCaptureStore CreateEnrolledStore(TimeProvider time)
    {
        var store = new ClaudeCodeCaptureStore(_root, time);
        var generation = Guid.NewGuid();
        var context = Guid.NewGuid();
        Assert.True(store.CreateEnrollment(generation, context));
        _enrollment = (generation, context);
        return store;
    }

    private protected (ClaudeCodeCaptureStore Store, Guid Generation, Guid Context) CreateStoreWithEnrollment(
        DateTimeOffset start)
    {
        var store = CreateEnrolledStore(new ManualTimeProvider(start));
        var (generation, context) = ReadEnrollment(store);
        return (store, generation, context);
    }

    private protected (Guid Generation, Guid Context) ReadEnrollment(ClaudeCodeCaptureStore store)
    {
        _ = store;
        return _enrollment;
    }

    private protected static Task ForwardAsync(
        ClaudeCodeCaptureStore store,
        Guid generation,
        Guid context,
        string json) =>
        ForwardAsync(store, generation, context, Encoding.UTF8.GetBytes(json));

    private protected static async Task ForwardAsync(
        ClaudeCodeCaptureStore store,
        Guid generation,
        Guid context,
        byte[] utf8)
    {
        using var input = new MemoryStream(utf8);
        await ClaudeCodeStatusLineForwarder.RunAsync(
            input,
            generation,
            context,
            store,
            CancellationToken.None).ConfigureAwait(false);
    }

    private protected static ClaudeCodeStatusLinePayload Payload(
        decimal fiveHour,
        decimal sevenDay,
        string sessionId = "session-a") =>
        new(
            new ClaudeCodeStatusLineWindow(fiveHour, null),
            new ClaudeCodeStatusLineWindow(sevenDay, null),
            "2.1.312",
            sessionId);

    private protected static ClaudeCodeStatusLinePayload[] CreateConcurrentPayloads() =>
        Enumerable.Range(0, 8).Select(index => Payload(index, index)).ToArray();

    private protected static Task<bool[]> WriteConcurrentlyAsync(
        ClaudeCodeCaptureStore store,
        Guid generation,
        Guid context,
        IReadOnlyList<ClaudeCodeStatusLinePayload> payloads) =>
        Task.WhenAll(payloads.Select(payload =>
            Task.Run(() => store.Write(generation, context, payload))));

    private protected void AssertConcurrentSnapshot(
        Guid generation,
        IReadOnlyList<bool> results,
        IReadOnlyList<ClaudeCodeStatusLinePayload> payloads)
    {
        Assert.Contains(results, result => result);
        var snapshot = ReadSnapshotFile(generation);
        Assert.NotNull(snapshot);
        Assert.Contains(
            snapshot.FiveHour?.UsedPercentage,
            payloads.Select(payload => (decimal?)payload.FiveHour?.UsedPercentage));
        Assert.False(snapshot.Conflict);
    }

    private protected PassiveCapturePaths Paths(Guid generation) =>
        ClaudeCodeCapturePaths.Create(_root, generation);

    private protected static void WriteRawSnapshot(
        PassiveCapturePaths paths,
        string json) =>
        File.WriteAllText(paths.SnapshotPath, json);

    private protected static void WriteRawMarker(
        PassiveCapturePaths paths,
        string json) =>
        File.WriteAllText(paths.MarkerPath, json);

    private protected Task<string> ReadSnapshotTextAsync(Guid generation) =>
        File.ReadAllTextAsync(ClaudeCodeCapturePaths.Create(_root, generation).SnapshotPath);

    private protected ClaudeCodeCaptureSnapshot? ReadSnapshotFile(Guid generation)
    {
        var paths = ClaudeCodeCapturePaths.Create(_root, generation);
        if (!File.Exists(paths.SnapshotPath))
        {
            return null;
        }

        var bytes = File.ReadAllBytes(paths.SnapshotPath);
        Assert.Equal(
            ClaudeCodeSnapshotParseOutcome.Success,
            ClaudeCodeCaptureSnapshotSerializer.TryRead(bytes, out var snapshot));
        return snapshot;
    }

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
        {
            return;
        }

        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
