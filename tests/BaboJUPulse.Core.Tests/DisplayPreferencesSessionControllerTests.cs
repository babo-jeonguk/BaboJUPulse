using BaboJUPulse.Core.Preferences;

namespace BaboJUPulse.Core.Tests;

public sealed class DisplayPreferencesSessionControllerTests : IDisposable
{
    private readonly string _directory;
    private readonly string _filePath;

    public DisplayPreferencesSessionControllerTests()
    {
        _directory = Path.Combine(
            Path.GetTempPath(),
            "BaboJUPulseDisplayPreferencesSessionTests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _filePath = Path.Combine(_directory, "display-preferences.json");
    }

    [Fact]
    public async Task ConcurrentSettingsRequestsAdmitOneSessionAndStopRejectsMore()
    {
        using var host = CreateHost();
        var session = new DisplayPreferencesSessionController(host);

        Assert.True(await session.TryBeginSettingsAsync(CancellationToken.None));
        Assert.False(await session.TryBeginSettingsAsync(CancellationToken.None));

        session.EndSettings();
        Assert.True(await session.TryBeginSettingsAsync(CancellationToken.None));
        session.EndSettings();

        session.Stop();
        Assert.False(await session.TryBeginSettingsAsync(CancellationToken.None));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => session.LoadAsync(CancellationToken.None));
    }

    [Fact]
    public async Task StartupLoadAndSettingsRequestShareOneOperation()
    {
        using var fileSystem = CreateBlockedReadFileSystem();
        using var host = CreateHost(fileSystem);
        var session = new DisplayPreferencesSessionController(host);

        var load = session.LoadAsync(CancellationToken.None);
        await fileSystem.EnteredRead;
        var settings = session.TryBeginSettingsAsync(CancellationToken.None);
        fileSystem.ReleaseRead();

        var loadResult = await load;
        Assert.True(await settings);
        Assert.Equal(DisplayPreferencesLoadStatus.Missing, loadResult.Status);
        Assert.Equal(1, fileSystem.MainReadCount);
        session.EndSettings();
    }

    [Fact]
    public async Task StartupLoadUpdatesTheAppliedPreferencesUsedByASettingsDraft()
    {
        var saved = CreateCustomPreferences();
        await SavePreferencesAsync(saved);
        using var host = CreateHost();
        var session = new DisplayPreferencesSessionController(host);

        var load = await session.LoadAsync(CancellationToken.None);
        var draft = new DisplayPreferencesDraft(session.Applied, []);

        AssertLoadedPreferencesBecomeApplied(saved, load, session, draft);
    }

    [Fact]
    public async Task ReopeningSettingsAfterCommitKeepsCommittedAppliedPreferences()
    {
        using var host = CreateHost();
        var session = new DisplayPreferencesSessionController(host);
        await CommitHiddenCpuAsync(session);

        Assert.False(session.Applied.IsVisible(DisplayMetricId.CpuUtilization));
        var draft = await ReopenSettingsAsync(session);

        Assert.False(draft.Metrics[0].Visible);
    }

    [Fact]
    public async Task ReopeningSettingsAfterResetKeepsDefaults()
    {
        using var host = CreateHost();
        var session = new DisplayPreferencesSessionController(host);
        await CommitHiddenCpuAsync(session);

        Assert.True(await session.TryBeginSettingsAsync(CancellationToken.None));
        var draft = new DisplayPreferencesDraft(session.Applied, []);
        draft.ResetToDefaults([]);
        var commit = await session.CommitAsync(
            draft,
            new AccountOrderSnapshot([], IsAuthoritative: true),
            CancellationToken.None);
        session.EndSettings();
        Assert.Equal(DisplayPreferencesCommitOutcome.Applied, commit.Outcome);

        var reopened = await ReopenSettingsAsync(session);

        Assert.True(session.Applied.HasDefaultMetricPresentation);
        Assert.All(reopened.Metrics, metric => Assert.True(metric.Visible));
    }

    [Fact]
    public async Task SecondAdmissionDuringActiveSessionLeavesAppliedUnchanged()
    {
        using var host = CreateHost();
        var session = new DisplayPreferencesSessionController(host);
        Assert.True(await session.TryBeginSettingsAsync(CancellationToken.None));
        var before = session.Applied;

        Assert.False(await session.TryBeginSettingsAsync(CancellationToken.None));

        Assert.Equal(before.Metrics, session.Applied.Metrics);
        Assert.Equal(before.AccountOrder, session.Applied.AccountOrder);
        session.EndSettings();
    }

    [Fact]
    public async Task ExpectedReadFailureFallsBackWithoutFaultingTheSettingsSession()
    {
        using var fileSystem = CreateFailingReadFileSystem();
        using var host = CreateHost(fileSystem);
        var session = new DisplayPreferencesSessionController(host);

        var load = await session.LoadAsync(CancellationToken.None);

        Assert.Equal(DisplayPreferencesLoadStatus.Invalid, load.Status);
        Assert.True(await session.TryBeginSettingsAsync(CancellationToken.None));
        session.EndSettings();
    }

    [Fact]
    public async Task DurableCommitAfterStopIsCanceledAndDoesNotPublishNewAppliedState()
    {
        var original = Preferences(Guid.NewGuid());
        await SavePreferencesAsync(original);
        using var fileSystem = CreateBlockedDeleteFileSystem();
        using var host = CreateHost(fileSystem);
        var session = new DisplayPreferencesSessionController(host);

        await AssertDurableCommitAfterStopIsNotPublishedAsync(session, host, fileSystem, original);
    }

    [Fact]
    public async Task RetryableSaveFailureKeepsAppliedStateAndTheEditedDraft()
    {
        using var fileSystem = CreateFailingWriteFileSystem();
        using var host = CreateHost(fileSystem);
        var session = new DisplayPreferencesSessionController(host);

        await AssertRetryKeepsAppliedStateAndDraftAsync(session);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private async Task AssertDurableCommitAfterStopIsNotPublishedAsync(
        DisplayPreferencesSessionController session,
        DisplayPreferencesOperationHost host,
        DisplayPreferencesGatedFileSystem fileSystem,
        DisplayPreferences original)
    {
        Assert.True(await session.TryBeginSettingsAsync(CancellationToken.None));
        var draft = new DisplayPreferencesDraft(session.Applied, []);
        draft.ResetToDefaults([]);
        var snapshot = new AccountOrderSnapshot([], IsAuthoritative: true);

        var commit = Task.Run(() => session.CommitAsync(draft, snapshot, CancellationToken.None));
        await fileSystem.EnteredDelete;
        session.Stop();
        _ = await host.StopAsync(TimeSpan.Zero);
        fileSystem.ReleaseDelete();
        var result = await commit;

        Assert.Equal(DisplayPreferencesCommitOutcome.Canceled, result.Outcome);
        Assert.Equal(original.Metrics, session.Applied.Metrics);
        Assert.Equal(original.AccountOrder, session.Applied.AccountOrder);
        Assert.Equal(original.AccountOrder, result.Preferences.AccountOrder);
        Assert.False(File.Exists(_filePath));
        session.EndSettings();
    }

    private static async Task CommitHiddenCpuAsync(DisplayPreferencesSessionController session)
    {
        Assert.True(await session.TryBeginSettingsAsync(CancellationToken.None));
        var draft = new DisplayPreferencesDraft(session.Applied, []);
        draft.Metrics[0].Visible = false;
        var result = await session.CommitAsync(
            draft,
            new AccountOrderSnapshot([], IsAuthoritative: true),
            CancellationToken.None);
        session.EndSettings();

        Assert.Equal(DisplayPreferencesCommitOutcome.Applied, result.Outcome);
    }

    private static async Task<DisplayPreferencesDraft> ReopenSettingsAsync(
        DisplayPreferencesSessionController session)
    {
        Assert.True(await session.TryBeginSettingsAsync(CancellationToken.None));
        var draft = new DisplayPreferencesDraft(session.Applied, []);
        session.EndSettings();
        return draft;
    }

    private static async Task AssertRetryKeepsAppliedStateAndDraftAsync(
        DisplayPreferencesSessionController session)
    {
        Assert.True(await session.TryBeginSettingsAsync(CancellationToken.None));
        var draft = new DisplayPreferencesDraft(session.Applied, []);
        draft.Metrics[0].Visible = false;
        var snapshot = new AccountOrderSnapshot([], IsAuthoritative: true);

        var result = await session.CommitAsync(draft, snapshot, CancellationToken.None);

        Assert.Equal(DisplayPreferencesCommitOutcome.Retry, result.Outcome);
        Assert.True(session.Applied.IsVisible(DisplayMetricId.CpuUtilization));
        Assert.False(draft.Metrics[0].Visible);
        session.EndSettings();
    }

    private static void AssertLoadedPreferencesBecomeApplied(
        DisplayPreferences saved,
        DisplayPreferencesLoadResult load,
        DisplayPreferencesSessionController session,
        DisplayPreferencesDraft draft)
    {
        Assert.Equal(saved.Metrics, session.Applied.Metrics);
        Assert.Equal(load.Preferences, session.Applied);
        Assert.Equal(
            [DisplayMetricId.RamUsage, DisplayMetricId.CpuUtilization],
            draft.Metrics.Take(2).Select(metric => metric.Id));
        Assert.False(draft.Metrics[1].Visible);
    }

    private static DisplayPreferences CreateCustomPreferences()
    {
        var accountId = Guid.NewGuid();
        return new DisplayPreferences
        {
            Metrics =
            [
                new DisplayMetricPreference(DisplayMetricId.RamUsage, Visible: true),
                new DisplayMetricPreference(DisplayMetricId.CpuUtilization, Visible: false),
                .. DisplayMetricIds.DefaultOrder
                    .Where(metric => metric is not (DisplayMetricId.RamUsage or DisplayMetricId.CpuUtilization))
                    .Select(metric => new DisplayMetricPreference(metric, Visible: true)),
            ],
            AccountOrder = [accountId],
        };
    }

    private static DisplayPreferencesGatedFileSystem CreateBlockedReadFileSystem() =>
        new(PhysicalDisplayPreferencesFileSystem.Instance)
        {
            BlockReads = true,
        };

    private static DisplayPreferencesGatedFileSystem CreateBlockedDeleteFileSystem() =>
        new(PhysicalDisplayPreferencesFileSystem.Instance)
        {
            BlockDeletes = true,
        };

    private static DisplayPreferencesGatedFileSystem CreateFailingReadFileSystem() =>
        new(PhysicalDisplayPreferencesFileSystem.Instance)
        {
            FailReads = true,
        };

    private static DisplayPreferencesGatedFileSystem CreateFailingWriteFileSystem() =>
        new(PhysicalDisplayPreferencesFileSystem.Instance)
        {
            FailWrites = true,
        };

    private static DisplayPreferences Preferences(Guid accountId) =>
        DisplayPreferences.Default with { AccountOrder = [accountId] };

    private async Task SavePreferencesAsync(DisplayPreferences preferences)
    {
        var store = new DisplayPreferencesStore(_filePath);
        Assert.True((await store.SaveAsync(preferences, CancellationToken.None)).IsSuccess);
    }

    private DisplayPreferencesOperationHost CreateHost() =>
        new(new DisplayPreferencesStore(_filePath));

    private DisplayPreferencesOperationHost CreateHost(
        DisplayPreferencesGatedFileSystem fileSystem) =>
        new(new DisplayPreferencesStore(_filePath, fileSystem));
}
