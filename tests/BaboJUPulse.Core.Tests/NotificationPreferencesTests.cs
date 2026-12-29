using System.Text;
using BaboJUPulse.Core.SharedDomain.Notifications;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

namespace BaboJUPulse.Core.Tests;

public sealed class NotificationPreferencesTests
{
    [Fact]
    public void DefaultsAreOffWithBoundedThresholds()
    {
        var preferences = NotificationPreferences.Default;

        Assert.False(preferences.IsEnabled);
        Assert.False(preferences.ResourceAlertsEnabled);
        Assert.False(preferences.QuotaAlertsEnabled);
        Assert.Equal(90, preferences.ResourceHighPercent);
        Assert.Equal(85, preferences.ResourceClearPercent);
        Assert.Equal(10, preferences.QuotaLowRemainingPercent);
        Assert.Equal(15, preferences.QuotaClearRemainingPercent);
    }

    [Theory]
    [InlineData(0, 85, 10, 15)]
    [InlineData(101, 85, 10, 15)]
    [InlineData(90, 90, 10, 15)]
    [InlineData(90, 91, 10, 15)]
    [InlineData(90, -1, 10, 15)]
    [InlineData(90, 85, -1, 15)]
    [InlineData(90, 85, 100, 100)]
    [InlineData(90, 85, 10, 10)]
    [InlineData(90, 85, 10, 101)]
    public void InvalidThresholdsAreRejectedWithAUserFacingReason(
        int high,
        int clear,
        int low,
        int quotaClear)
    {
        var result = NotificationPreferences.TryCreate(
            true, true, true, high, clear, low, quotaClear);

        Assert.False(result.IsValid);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Fact]
    public void ValidThresholdsRoundTripThroughTheStrictDocument()
    {
        var preferences = new NotificationPreferences(true, true, false, 75, 70, 20, 25);
        var json = NotificationPreferencesValidator.Serialize(preferences);
        var parsed = NotificationPreferencesValidator.Parse(json);

        Assert.Equal(NotificationPreferencesParseStatus.Valid, parsed.Status);
        Assert.Equal(preferences, parsed.Preferences);
    }

    [Fact]
    public void DuplicateUnknownMalformedAndUnsupportedContentAreRejected()
    {
        var valid = NotificationPreferencesValidator.Serialize(NotificationPreferences.Default);

        Assert.Equal(
            NotificationPreferencesParseStatus.Invalid,
            NotificationPreferencesValidator.Parse(valid.Replace(
                "\"version\": 1",
                "\"version\": 1, \"version\": 1",
                StringComparison.Ordinal)).Status);
        Assert.Equal(
            NotificationPreferencesParseStatus.Invalid,
            NotificationPreferencesValidator.Parse(valid.Replace(
                "\"enabled\"",
                "\"unknown\": true, \"enabled\"",
                StringComparison.Ordinal)).Status);
        Assert.Equal(
            NotificationPreferencesParseStatus.Invalid,
            NotificationPreferencesValidator.Parse("{").Status);
        Assert.Equal(
            NotificationPreferencesParseStatus.UnsupportedVersion,
            NotificationPreferencesValidator.Parse(valid.Replace(
                "\"version\": 1",
                "\"version\": 2",
                StringComparison.Ordinal)).Status);
        Assert.Equal(
            NotificationPreferencesParseStatus.Invalid,
            NotificationPreferencesValidator.Parse(valid.Replace(
                "\"resourceHighPercent\": 90",
                "\"resourceHighPercent\": 101",
                StringComparison.Ordinal)).Status);
        Assert.Equal(
            NotificationPreferencesParseStatus.Invalid,
            NotificationPreferencesValidator.Parse(valid.Replace(
                "\"version\": 1",
                "\"version\": \"1\"",
                StringComparison.Ordinal)).Status);
        Assert.Equal(
            NotificationPreferencesParseStatus.Invalid,
            NotificationPreferencesValidator.Parse(valid.Replace(
                "\"resourceHighPercent\": 90",
                "\"resourceHighPercent\": \"90\"",
                StringComparison.Ordinal)).Status);
        Assert.Equal(
            NotificationPreferencesParseStatus.Invalid,
            NotificationPreferencesValidator.Parse(valid.Replace(
                "\"enabled\": false",
                "\"enabled\": \"false\"",
                StringComparison.Ordinal)).Status);
    }

    [Fact]
    public async Task MissingFileUsesAllOffDefaultsAndInvalidContentPreservesBytes()
    {
        var fileSystem = new MemoryNotificationFileSystem();
        var store = new NotificationPreferencesStore("preferences.json", fileSystem);

        var missing = await store.LoadAsync(CancellationToken.None);
        Assert.Equal(NotificationPreferencesLoadStatus.Missing, missing.Status);
        Assert.False(missing.Preferences.IsEnabled);
        Assert.Null(missing.RecoveryMessage);

        fileSystem.Files[store.FilePath] = "{ not json";
        var invalid = await store.LoadAsync(CancellationToken.None);
        Assert.Equal(NotificationPreferencesLoadStatus.Invalid, invalid.Status);
        Assert.Equal("{ not json", fileSystem.Files[store.FilePath]);
        Assert.False(invalid.Preferences.IsEnabled);
        Assert.Equal(
            "Saved notification preferences could not be read. Notifications stay off and the original file is preserved until you apply settings or reset them.",
            invalid.RecoveryMessage);

        var unsupportedText = NotificationPreferencesValidator
            .Serialize(new NotificationPreferences(true, true, true, 80, 75, 12, 18))
            .Replace("\"version\": 1", "\"version\": 2", StringComparison.Ordinal);
        fileSystem.Files[store.FilePath] = unsupportedText;
        var unsupported = await store.LoadAsync(CancellationToken.None);
        Assert.Equal(NotificationPreferencesLoadStatus.UnsupportedVersion, unsupported.Status);
        Assert.Equal(unsupportedText, fileSystem.Files[store.FilePath]);
        Assert.False(unsupported.Preferences.IsEnabled);
        Assert.Equal(
            "Saved notification preferences use an unsupported version. Notifications stay off and the original file is preserved until you apply settings or reset them.",
            unsupported.RecoveryMessage);
    }

    [Fact]
    public async Task SavedPreferencesLoadBackAndResetRemovesTheDocument()
    {
        var fileSystem = new MemoryNotificationFileSystem();
        var store = new NotificationPreferencesStore("preferences.json", fileSystem);
        var preferences = new NotificationPreferences(true, true, true, 80, 75, 12, 18);

        var saved = await store.SaveAsync(preferences, CancellationToken.None);
        Assert.True(saved.IsSuccess);

        var loaded = await store.LoadAsync(CancellationToken.None);
        Assert.Equal(NotificationPreferencesLoadStatus.Valid, loaded.Status);
        Assert.Equal(preferences, loaded.Preferences);

        var reset = await store.ResetAsync(CancellationToken.None);
        Assert.True(reset.IsSuccess);
        Assert.False(fileSystem.Files.ContainsKey(store.FilePath));
        Assert.Equal(NotificationPreferencesLoadStatus.Missing, (await store.LoadAsync(CancellationToken.None)).Status);
    }

    [Fact]
    public async Task FailedResetCommitKeepsAppliedStateAndDurableDocument()
    {
        var fileSystem = new MemoryNotificationFileSystem();
        var store = new NotificationPreferencesStore("preferences.json", fileSystem);
        var operations = new NotificationPreferencesOperationHost(store);
        var session = new NotificationPreferencesSession(operations);
        var applied = new NotificationPreferences(true, true, false, 90, 85, 10, 15);
        _ = await session.LoadAsync(CancellationToken.None);
        Assert.Equal(
            NotificationPreferencesCommitOutcome.Applied,
            (await session.CommitAsync(applied, resetRequested: false, CancellationToken.None)).Outcome);

        fileSystem.FailDeletes = true;
        var reset = await session.CommitAsync(applied, resetRequested: true, CancellationToken.None);

        Assert.Equal(NotificationPreferencesCommitOutcome.Retry, reset.Outcome);
        Assert.Equal(applied, session.Applied);
        Assert.True(fileSystem.Files.ContainsKey(store.FilePath));
        operations.Dispose();
    }

    [Fact]
    public async Task SessionKeepsAppliedStateWhenCommitFailsAndSuppressesLatePublication()
    {
        var fileSystem = new MemoryNotificationFileSystem();
        var operations = new NotificationPreferencesOperationHost(
            new NotificationPreferencesStore("preferences.json", fileSystem));
        var session = new NotificationPreferencesSession(operations);
        _ = await session.LoadAsync(CancellationToken.None);

        fileSystem.FailWrites = true;
        var failed = await session.CommitAsync(
            new NotificationPreferences(true, true, true, 90, 85, 10, 15),
            resetRequested: false,
            CancellationToken.None);
        Assert.Equal(NotificationPreferencesCommitOutcome.Retry, failed.Outcome);
        Assert.Equal(NotificationPreferences.Default, session.Applied);

        fileSystem.FailWrites = false;
        var applied = await session.CommitAsync(
            new NotificationPreferences(true, true, false, 90, 85, 10, 15),
            resetRequested: false,
            CancellationToken.None);
        Assert.Equal(NotificationPreferencesCommitOutcome.Applied, applied.Outcome);
        Assert.True(applied.Preferences.IsEnabled);

        session.Stop();
        var late = await session.CommitAsync(
            new NotificationPreferences(false, false, false, 90, 85, 10, 15),
            resetRequested: true,
            CancellationToken.None);
        Assert.Equal(NotificationPreferencesCommitOutcome.Canceled, late.Outcome);
        Assert.True(session.Applied.IsEnabled);

        operations.Dispose();
    }

    [Fact]
    public async Task DirectCommitBeforeInitialLoadIsCanceledAndLoadStillPublishesSavedPreferences()
    {
        var fileSystem = new MemoryNotificationFileSystem();
        var store = new NotificationPreferencesStore("preferences.json", fileSystem);
        using var operations = new NotificationPreferencesOperationHost(store);
        var saved = new NotificationPreferences(true, true, false, 91, 84, 9, 17);
        Assert.True((await store.SaveAsync(saved, CancellationToken.None)).IsSuccess);
        var session = new NotificationPreferencesSession(operations);

        var commit = await session.CommitAsync(
            new NotificationPreferences(false, false, false, 90, 85, 10, 15),
            resetRequested: false,
            CancellationToken.None);

        Assert.Equal(NotificationPreferencesCommitOutcome.Canceled, commit.Outcome);
        Assert.Equal(NotificationPreferences.Default, session.Applied);
        var load = await session.LoadAsync(CancellationToken.None);
        Assert.Equal(NotificationPreferencesLoadStatus.Valid, load.Status);
        Assert.Equal(saved, load.Preferences);
        Assert.Equal(saved, session.Applied);
        var persisted = await store.LoadAsync(CancellationToken.None);
        Assert.Equal(saved, persisted.Preferences);
    }

    [Fact]
    public async Task CanceledInitialLoadIsEvictedSoALaterSessionLoadSucceeds()
    {
        var fileSystem = new MemoryNotificationFileSystem
        {
            BlockReads = true,
            ObserveCancellation = true,
        };
        using var operations = new NotificationPreferencesOperationHost(
            new NotificationPreferencesStore("preferences.json", fileSystem));
        var session = new NotificationPreferencesSession(operations);
        using var cancellation = new CancellationTokenSource();

        var canceledOpen = session.TryBeginSettingsAsync(cancellation.Token);
        await fileSystem.EnteredRead;
        await cancellation.CancelAsync();
        Assert.False(await canceledOpen);
        fileSystem.ReleaseRead();

        Assert.True(await session.TryBeginSettingsAsync(CancellationToken.None));
        session.EndSettings();
    }

    [Fact]
    public async Task ExpectedReadFailureIsCachedAndLaterNonDefaultReadKeepsAppliedDefaults()
    {
        var fileSystem = new MemoryNotificationFileSystem();
        using var operations = new NotificationPreferencesOperationHost(
            new NotificationPreferencesStore("preferences.json", fileSystem));
        var session = new NotificationPreferencesSession(operations);
        var configured = new NotificationPreferences(true, true, false, 92, 80, 8, 18);
        fileSystem.ThrowReads = true;

        var failed = await session.LoadAsync(CancellationToken.None);
        fileSystem.ThrowReads = false;
        Assert.True((await new NotificationPreferencesStore("preferences.json", fileSystem)
            .SaveAsync(configured, CancellationToken.None)).IsSuccess);
        var readsBeforeRetry = fileSystem.ReadCount;
        var retried = await session.LoadAsync(CancellationToken.None);
        Assert.True(await session.TryBeginSettingsAsync(CancellationToken.None));
        session.EndSettings();

        Assert.Equal(NotificationPreferencesLoadStatus.Invalid, failed.Status);
        Assert.Equal(NotificationPreferencesLoadStatus.Invalid, retried.Status);
        Assert.Equal(NotificationPreferences.Default, retried.Preferences);
        Assert.Equal(NotificationPreferences.Default, session.Applied);
        Assert.Equal(readsBeforeRetry, fileSystem.ReadCount);
    }

    [Fact]
    public async Task ConcurrentWaitersShareOneNormalizedExpectedReadFailure()
    {
        var fileSystem = new MemoryNotificationFileSystem
        {
            BlockReads = true,
            ObserveCancellation = false,
            ThrowReads = true,
        };
        using var operations = new NotificationPreferencesOperationHost(
            new NotificationPreferencesStore("preferences.json", fileSystem));
        var session = new NotificationPreferencesSession(operations);

        var first = session.LoadAsync(CancellationToken.None);
        await fileSystem.EnteredRead;
        var second = session.LoadAsync(CancellationToken.None);
        fileSystem.ReleaseRead();
        var firstResult = await first;
        var secondResult = await second;

        Assert.Equal(NotificationPreferencesLoadStatus.Invalid, firstResult.Status);
        Assert.Equal(NotificationPreferencesLoadStatus.Invalid, secondResult.Status);
        Assert.Equal(NotificationPreferences.Default, firstResult.Preferences);
        Assert.Equal(NotificationPreferences.Default, secondResult.Preferences);
        Assert.Equal(1, fileSystem.ReadCount);
        Assert.Equal(NotificationPreferences.Default, session.Applied);
    }

    [Fact]
    public async Task InterveningCommitSurvivesCachedExpectedReadFailure()
    {
        var fileSystem = new MemoryNotificationFileSystem { ThrowReads = true };
        using var operations = new NotificationPreferencesOperationHost(
            new NotificationPreferencesStore("preferences.json", fileSystem));
        var session = new NotificationPreferencesSession(operations);
        var failed = await session.LoadAsync(CancellationToken.None);
        fileSystem.ThrowReads = false;
        var committedPreferences = new NotificationPreferences(true, true, false, 88, 78, 11, 21);
        var commit = await session.CommitAsync(committedPreferences, resetRequested: false, CancellationToken.None);
        var reloaded = await session.LoadAsync(CancellationToken.None);

        Assert.Equal(NotificationPreferencesLoadStatus.Invalid, failed.Status);
        Assert.Equal(NotificationPreferencesCommitOutcome.Applied, commit.Outcome);
        Assert.Equal(NotificationPreferencesLoadStatus.Invalid, reloaded.Status);
        Assert.Equal(NotificationPreferences.Default, reloaded.Preferences);
        Assert.Equal(committedPreferences, session.Applied);
    }

    private sealed class MemoryNotificationFileSystem : IPreferenceFileSystem
    {
        private readonly TaskCompletionSource _enteredRead =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _releaseRead =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal Dictionary<string, string> Files { get; } = new(StringComparer.Ordinal);

        internal bool FailWrites { get; set; }

        internal bool FailDeletes { get; set; }

        internal bool BlockReads { get; init; }

        internal bool ObserveCancellation { get; init; }

        internal bool ThrowReads { get; set; }

        internal int ReadCount { get; private set; }

        internal Task EnteredRead => _enteredRead.Task;

        internal void ReleaseRead() => _releaseRead.TrySetResult();

        public async Task<PreferenceFileReadResult> ReadAllTextAsync(
            string path,
            int maximumBytes,
            CancellationToken cancellationToken)
        {
            ReadCount++;
            if (BlockReads)
            {
                _enteredRead.TrySetResult();
                if (ObserveCancellation)
                {
                    await _releaseRead.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await _releaseRead.Task.ConfigureAwait(false);
                }
            }

            if (ThrowReads)
            {
                throw new IOException("Injected notification preference read fault.");
            }

            if (!Files.TryGetValue(path, out var text))
            {
                return PreferenceFileReadResult.Missing;
            }

            if (Encoding.UTF8.GetByteCount(text) > maximumBytes)
            {
                return new PreferenceFileReadResult(
                    PreferenceFileReadStatus.TooLarge,
                    string.Empty);
            }

            return new PreferenceFileReadResult(
                PreferenceFileReadStatus.Success,
                text);
        }

        public Task WriteAllTextAsync(
            string path,
            string text,
            CancellationToken cancellationToken)
        {
            if (FailWrites)
            {
                throw new IOException("Injected notification preference write failure.");
            }

            Files[path] = text;
            return Task.CompletedTask;
        }

        public void MoveReplace(string sourcePath, string destinationPath)
        {
            if (FailWrites)
            {
                throw new IOException("Injected notification preference replace failure.");
            }

            Files[destinationPath] = Files[sourcePath];
            Files.Remove(sourcePath);
        }

        public void Delete(string path)
        {
            if (FailDeletes)
            {
                throw new IOException("Injected notification preference delete failure.");
            }

            Files.Remove(path);
        }

        public void CreateDirectory(string path)
        {
        }
    }
}
