using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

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
    public async Task CanceledInitialLoadIsEvictedSoALaterSettingsOpenSucceeds()
    {
        using var fileSystem = new DisplayPreferencesGatedFileSystem(PhysicalPreferenceFileSystem.Instance)
        {
            BlockReads = true,
            ObserveCancellation = true,
        };
        using var host = CreateHost(fileSystem);
        var session = new DisplayPreferencesSessionController(host);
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
        var nonDefault = CreateCustomPreferences(Guid.Parse("00000000-0000-0000-0000-000000000001"));
        await SavePreferencesAsync(nonDefault);
        using var fileSystem = CreateFailingReadFileSystem();
        using var host = CreateHost(fileSystem);
        var session = new DisplayPreferencesSessionController(host);

        var failed = await session.LoadAsync(CancellationToken.None);
        fileSystem.FailReads = false;
        var retried = await session.LoadAsync(CancellationToken.None);

        Assert.Equal(DisplayPreferencesLoadStatus.Invalid, failed.Status);
        Assert.Equal(DisplayPreferencesLoadStatus.Invalid, retried.Status);
        Assert.Equal(DisplayPreferences.Default, retried.Preferences);
        Assert.Equal(DisplayPreferences.Default, session.Applied);
        Assert.Equal(1, fileSystem.MainReadCount);
        Assert.True(await session.TryBeginSettingsAsync(CancellationToken.None));
        Assert.Equal(DisplayPreferences.Default, session.Applied);
        session.EndSettings();
    }

    [Fact]
    public async Task ConcurrentWaitersShareOneNormalizedExpectedReadFailure()
    {
        using var fileSystem = new DisplayPreferencesGatedFileSystem(PhysicalPreferenceFileSystem.Instance)
        {
            BlockReads = true,
            FailReads = true,
        };
        using var host = CreateHost(fileSystem);
        var session = new DisplayPreferencesSessionController(host);

        var first = session.LoadAsync(CancellationToken.None);
        await fileSystem.EnteredRead;
        var second = session.LoadAsync(CancellationToken.None);
        fileSystem.ReleaseRead();

        var firstResult = await first;
        var secondResult = await second;

        Assert.Equal(DisplayPreferencesLoadStatus.Invalid, firstResult.Status);
        Assert.Equal(DisplayPreferencesLoadStatus.Invalid, secondResult.Status);
        Assert.Equal(DisplayPreferences.Default, firstResult.Preferences);
        Assert.Equal(DisplayPreferences.Default, secondResult.Preferences);
        Assert.Equal(1, fileSystem.MainReadCount);
        Assert.Equal(DisplayPreferences.Default, session.Applied);
    }

    [Fact]
    public async Task InterveningCommitSurvivesCachedExpectedReadFailure()
    {
        var first = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var second = Guid.Parse("00000000-0000-0000-0000-000000000002");
        using var fileSystem = CreateFailingReadFileSystem();
        using var host = CreateHost(fileSystem);
        var session = new DisplayPreferencesSessionController(host);
        var failed = await session.LoadAsync(CancellationToken.None);
        fileSystem.FailReads = false;
        Assert.True(await session.TryBeginSettingsAsync(CancellationToken.None));
        var accounts = Accounts(first, second);
        var draft = new DisplayPreferencesDraft(DisplayPreferences.Default, accounts);
        Assert.True(draft.MoveAccountUp(second));
        var commit = await session.CommitAsync(
            draft,
            new AccountOrderSnapshot(accounts, IsAuthoritative: true),
            CancellationToken.None);
        session.EndSettings();
        var reloaded = await session.LoadAsync(CancellationToken.None);

        Assert.Equal(DisplayPreferencesLoadStatus.Invalid, failed.Status);
        Assert.Equal(DisplayPreferencesCommitOutcome.Applied, commit.Outcome);
        Assert.Equal(DisplayPreferencesLoadStatus.Invalid, reloaded.Status);
        Assert.Equal(DisplayPreferences.Default, reloaded.Preferences);
        Assert.Equal([second, first], session.Applied.AccountOrder);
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
        var accountId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var saved = CreateCustomPreferences(accountId);
        await SavePreferencesAsync(saved);
        using var host = CreateHost();
        var session = new DisplayPreferencesSessionController(host);

        var load = await session.LoadAsync(CancellationToken.None);
        var draft = new DisplayPreferencesDraft(session.Applied, Accounts(accountId));

        AssertLoadedPreferencesBecomeApplied(saved, load, session, draft);
    }

    [Fact]
    public async Task DirectCommitBeforeInitialLoadIsCanceledAndLoadStillPublishesSavedPreferences()
    {
        var savedAccount = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var otherAccount = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var saved = CreateCustomPreferences(savedAccount);
        await SavePreferencesAsync(saved);
        using var host = CreateHost();
        var session = new DisplayPreferencesSessionController(host);
        var accounts = Accounts(savedAccount, otherAccount);
        var draft = new DisplayPreferencesDraft(DisplayPreferences.Default, accounts);
        Assert.True(draft.MoveAccountUp(otherAccount));

        var commit = await session.CommitAsync(
            draft,
            new AccountOrderSnapshot(accounts, IsAuthoritative: true),
            CancellationToken.None);

        Assert.Equal(DisplayPreferencesCommitOutcome.Canceled, commit.Outcome);
        Assert.Equal(DisplayPreferences.Default, session.Applied);
        var load = await session.LoadAsync(CancellationToken.None);
        Assert.Equal(DisplayPreferencesLoadStatus.Valid, load.Status);
        Assert.Equal(saved.Metrics, load.Preferences.Metrics);
        Assert.Equal(saved.AccountOrder, load.Preferences.AccountOrder);
        Assert.Equal(saved.Metrics, session.Applied.Metrics);
        Assert.Equal(saved.AccountOrder, session.Applied.AccountOrder);
        var persisted = await new DisplayPreferencesStore(_filePath).LoadAsync(CancellationToken.None);
        Assert.Equal(saved.Metrics, persisted.Preferences.Metrics);
        Assert.Equal(saved.AccountOrder, persisted.Preferences.AccountOrder);
    }

    [Fact]
    public async Task ReopeningSettingsAfterCommitKeepsCommittedAppliedPreferences()
    {
        var first = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var second = Guid.Parse("00000000-0000-0000-0000-000000000002");
        using var host = CreateHost();
        var session = new DisplayPreferencesSessionController(host);
        await CommitReorderedAccountsAsync(session, first, second);

        Assert.Equal([second, first], session.Applied.AccountOrder);
        var draft = await ReopenSettingsAsync(session, Accounts(first, second));

        Assert.Equal([second, first], draft.AccountOrder.Select(account => account.AccountId));
    }

    [Fact]
    public async Task ReopeningSettingsAfterResetKeepsDefaults()
    {
        var first = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var second = Guid.Parse("00000000-0000-0000-0000-000000000002");
        using var host = CreateHost();
        var session = new DisplayPreferencesSessionController(host);
        await CommitReorderedAccountsAsync(session, first, second);

        Assert.True(await session.TryBeginSettingsAsync(CancellationToken.None));
        var draft = new DisplayPreferencesDraft(session.Applied, Accounts(first, second));
        draft.ResetToDefaults(Accounts(first, second));
        var commit = await session.CommitAsync(
            draft,
            new AccountOrderSnapshot(Accounts(first, second), IsAuthoritative: true),
            CancellationToken.None);
        session.EndSettings();
        Assert.Equal(DisplayPreferencesCommitOutcome.Applied, commit.Outcome);
        Assert.Equal([first, second], commit.AccountOrder);
        Assert.False(File.Exists(_filePath));

        var reopened = await ReopenSettingsAsync(session, Accounts(first, second));

        Assert.Equal(DisplayPreferences.Default, session.Applied);
        Assert.Equal([first, second], reopened.AccountOrder.Select(account => account.AccountId));
    }

    [Fact]
    public async Task NonAuthoritativeResetPreservesUnknownAccountsWithAReconciledSave()
    {
        var unknown = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var current = Guid.Parse("00000000-0000-0000-0000-000000000002");
        await SavePreferencesAsync(
            DisplayPreferences.Default with { AccountOrder = [unknown, current] });
        using var host = CreateHost();
        var session = new DisplayPreferencesSessionController(host);
        _ = await session.LoadAsync(CancellationToken.None);
        Assert.True(await session.TryBeginSettingsAsync(CancellationToken.None));
        var draft = new DisplayPreferencesDraft(session.Applied, Accounts(current));
        draft.ResetToDefaults(Accounts(current));

        var commit = await session.CommitAsync(
            draft,
            new AccountOrderSnapshot(Accounts(current), IsAuthoritative: false),
            CancellationToken.None);
        session.EndSettings();
        var loaded = await new DisplayPreferencesStore(_filePath).LoadAsync(CancellationToken.None);

        Assert.Equal(DisplayPreferencesCommitOutcome.Applied, commit.Outcome);
        Assert.True(File.Exists(_filePath));
        Assert.Equal(DisplayPreferencesLoadStatus.Valid, loaded.Status);
        Assert.Equal([unknown, current], commit.AccountOrder);
        Assert.Equal([unknown, current], loaded.Preferences.AccountOrder);
        Assert.Equal(DisplayPreferences.Default.Metrics, loaded.Preferences.Metrics);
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
    public async Task StopWhileAResetOrderIsPreparedDoesNotPublishTheDefaults()
    {
        var original = Preferences(Guid.NewGuid());
        await SavePreferencesAsync(original);
        using var host = CreateHost();
        var session = new DisplayPreferencesSessionController(host);
        Assert.True(await session.TryBeginSettingsAsync(CancellationToken.None));
        var draft = new DisplayPreferencesDraft(session.Applied, []);
        draft.ResetToDefaults([]);
        var accounts = new StopAfterResetAccounts(Accounts(Guid.NewGuid()), session, _filePath);

        var result = await session.CommitAsync(
            draft,
            new AccountOrderSnapshot(accounts, IsAuthoritative: true),
            CancellationToken.None);

        Assert.False(session.IsAccepting);
        Assert.False(File.Exists(_filePath));
        Assert.Equal(DisplayPreferencesCommitOutcome.Canceled, result.Outcome);
        Assert.Equal(original.AccountOrder, result.AccountOrder);
        Assert.Equal(original.AccountOrder, session.Applied.AccountOrder);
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

    private static async Task CommitReorderedAccountsAsync(
        DisplayPreferencesSessionController session,
        Guid first,
        Guid second)
    {
        Assert.True(await session.TryBeginSettingsAsync(CancellationToken.None));
        var accounts = Accounts(first, second);
        var draft = new DisplayPreferencesDraft(
            DisplayPreferences.Default with { AccountOrder = [first, second] },
            accounts);
        Assert.True(draft.MoveAccountUp(second));
        var result = await session.CommitAsync(
            draft,
            new AccountOrderSnapshot(accounts, IsAuthoritative: true),
            CancellationToken.None);
        session.EndSettings();

        Assert.Equal(DisplayPreferencesCommitOutcome.Applied, result.Outcome);
    }

    private static async Task<DisplayPreferencesDraft> ReopenSettingsAsync(
        DisplayPreferencesSessionController session,
        IReadOnlyList<AccountOrderEntry> accounts)
    {
        Assert.True(await session.TryBeginSettingsAsync(CancellationToken.None));
        var draft = new DisplayPreferencesDraft(session.Applied, accounts);
        session.EndSettings();
        return draft;
    }

    private static async Task AssertRetryKeepsAppliedStateAndDraftAsync(
        DisplayPreferencesSessionController session)
    {
        var first = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var second = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var accounts = Accounts(first, second);
        Assert.True(await session.TryBeginSettingsAsync(CancellationToken.None));
        var draft = new DisplayPreferencesDraft(
            DisplayPreferences.Default with { AccountOrder = [first, second] },
            accounts);
        Assert.True(draft.MoveAccountUp(second));
        var snapshot = new AccountOrderSnapshot(accounts, IsAuthoritative: true);

        var result = await session.CommitAsync(draft, snapshot, CancellationToken.None);

        Assert.Equal(DisplayPreferencesCommitOutcome.Retry, result.Outcome);
        Assert.Equal(DisplayPreferences.Default, session.Applied);
        Assert.Equal([second, first], draft.AccountOrder.Select(account => account.AccountId));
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
            saved.AccountOrder,
            draft.AccountOrder.Select(account => account.AccountId));
        Assert.Equal(
            [DisplayMetricId.RamUsage, DisplayMetricId.CpuUtilization],
            session.Applied.Metrics.Take(2).Select(metric => metric.Id));
    }

    private static DisplayPreferences CreateCustomPreferences(Guid accountId) =>
        new()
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

    private static AccountOrderEntry[] Accounts(params Guid[] accountIds) =>
        accountIds
            .Select((accountId, index) => new AccountOrderEntry(
                accountId,
                "codex",
                $"account-{index}",
                Enabled: true))
            .ToArray();

    private static DisplayPreferencesGatedFileSystem CreateBlockedReadFileSystem() =>
        new(PhysicalPreferenceFileSystem.Instance)
        {
            BlockReads = true,
        };

    private static DisplayPreferencesGatedFileSystem CreateBlockedDeleteFileSystem() =>
        new(PhysicalPreferenceFileSystem.Instance)
        {
            BlockDeletes = true,
        };

    private static DisplayPreferencesGatedFileSystem CreateFailingReadFileSystem() =>
        new(PhysicalPreferenceFileSystem.Instance)
        {
            FailReads = true,
        };

    private static DisplayPreferencesGatedFileSystem CreateFailingWriteFileSystem() =>
        new(PhysicalPreferenceFileSystem.Instance)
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
