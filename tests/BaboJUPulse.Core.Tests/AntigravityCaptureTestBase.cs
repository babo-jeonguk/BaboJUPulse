using System.Text;
using System.Text.Json;
using BaboJUPulse.Core.Providers.Antigravity;
using BaboJUPulse.Core.Providers.Shared.PassiveCapture;

namespace BaboJUPulse.Core.Tests;

public abstract class AntigravityCaptureTestBase : IDisposable
{
    protected const string DefaultEmail = "developer@example.com";
    protected const string DefaultConversation = "conversation-a";
    protected const string FractionalQuota =
        """{"gemini-weekly":{"remaining_fraction":0.25,"reset_time":"2026-07-06T07:50:32Z"}}""";

    protected static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "BaboJUPulseAntigravityCaptureTests",
        Guid.NewGuid().ToString("N"));
    private (Guid Generation, Guid Context, string IdentityMarker) _enrollment;

    protected AntigravityCaptureTestBase() => Directory.CreateDirectory(_root);

    protected string Root => _root;

    protected (Guid Generation, Guid Context, string IdentityMarker) Enrollment => _enrollment;

    private protected AntigravityCaptureStore CreateEnrolledStore(TimeProvider time)
    {
        var store = new AntigravityCaptureStore(_root, time);
        var generation = Guid.NewGuid();
        var context = Guid.NewGuid();
        var salt = AntigravityIdentityMarker.CreateSalt();
        var marker = AntigravityIdentityMarker.Create(generation, context, salt, DefaultEmail);
        Assert.True(store.CreateEnrollment(generation, context, salt, marker));
        _enrollment = (generation, context, marker);
        return store;
    }

    private protected static async Task<AntigravityParseResult> ParseAsync(string json)
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return await AntigravityStatusLineParser.ReadAsync(input, CancellationToken.None);
    }

    private protected static async Task ForwardAsync(
        AntigravityCaptureStore store,
        Guid generation,
        Guid context,
        byte[] utf8)
    {
        using var input = new MemoryStream(utf8);
        await AntigravityStatusLineForwarder.RunAsync(
            input,
            generation,
            context,
            store,
            CancellationToken.None).ConfigureAwait(false);
    }

    private protected static async Task WriteAsync(
        AntigravityCaptureStore store,
        Guid generation,
        Guid context,
        string json)
    {
        var result = await ParseAsync(json);
        Assert.True(store.Write(generation, context, result));
    }

    private protected static async Task<bool> TryWriteAsync(
        AntigravityCaptureStore store,
        Guid generation,
        Guid context,
        string json)
    {
        var result = await ParseAsync(json);
        return store.Write(generation, context, result);
    }

    protected static string StatusLine(
        string? email = DefaultEmail,
        string quota = "{}",
        string? planTier = "Pro",
        string? version = "1.4.5",
        string? conversationId = DefaultConversation,
        string? sessionId = null)
    {
        var fields = new List<string>(6);
        if (email is not null)
        {
            fields.Add($"\"email\":{JsonSerializer.Serialize(email)}");
        }

        if (planTier is not null)
        {
            fields.Add($"\"plan_tier\":{JsonSerializer.Serialize(planTier)}");
        }

        if (version is not null)
        {
            fields.Add($"\"version\":{JsonSerializer.Serialize(version)}");
        }

        if (conversationId is not null)
        {
            fields.Add($"\"conversation_id\":{JsonSerializer.Serialize(conversationId)}");
        }

        if (sessionId is not null)
        {
            fields.Add($"\"session_id\":{JsonSerializer.Serialize(sessionId)}");
        }

        fields.Add($"\"quota\":{quota}");
        return "{" + string.Join(",", fields) + "}";
    }

    private protected AntigravityCaptureSnapshot? ReadSnapshotFile(Guid generation)
    {
        var paths = PassiveCapturePaths.Create(_root, generation, PassiveCaptureLayout.Antigravity);
        if (!File.Exists(paths.SnapshotPath))
        {
            return null;
        }

        Assert.Equal(
            AntigravitySnapshotParseOutcome.Success,
            AntigravityCaptureSnapshotSerializer.TryRead(File.ReadAllBytes(paths.SnapshotPath), out var snapshot));
        return snapshot;
    }

    protected string SnapshotText(Guid generation) =>
        File.ReadAllText(PassiveCapturePaths.Create(
            _root,
            generation,
            PassiveCaptureLayout.Antigravity).SnapshotPath);

    private protected static void AssertCurrentSnapshotVersion(AntigravityCaptureSnapshot snapshot) =>
        Assert.Equal(AntigravityCaptureSnapshotSerializer.CurrentVersion, snapshot.Version);

    private protected async Task<string> WriteLegacySnapshotAsync(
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
        var json = $$"""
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
        var paths = PassiveCapturePaths.Create(_root, generation, PassiveCaptureLayout.Antigravity);
        await File.WriteAllTextAsync(paths.SnapshotPath, json);
        return json;
    }

    protected string MarkerText(Guid generation) =>
        File.ReadAllText(PassiveCapturePaths.Create(
            _root,
            generation,
            PassiveCaptureLayout.Antigravity).MarkerPath);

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
