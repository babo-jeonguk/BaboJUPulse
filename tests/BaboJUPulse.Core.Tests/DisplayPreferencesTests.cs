using System.Text;
using BaboJUPulse.Core.Preferences;

namespace BaboJUPulse.Core.Tests;

public sealed class DisplayPreferencesTests
{
    [Fact]
    public void DefaultPreferencesUseTheFourFixedMetricsAndEmptyAccountOrder()
    {
        var preferences = DisplayPreferences.Default;

        Assert.Equal(DisplayMetricIds.DefaultOrder, preferences.Metrics.Select(metric => metric.Id));
        Assert.All(preferences.Metrics, metric => Assert.True(metric.Visible));
        Assert.Equal(4, preferences.Metrics.Count);
        Assert.Empty(preferences.AccountOrder);
    }

    [Fact]
    public void ReconcilerKeepsDraftOrderAndAppendsNewAccountsDeterministically()
    {
        var first = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var second = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var third = Guid.Parse("00000000-0000-0000-0000-000000000003");

        var order = AccountOrderReconciler.Reconcile(
            [second, first],
            [],
            [third, first, second],
            configuredAccountsAuthoritative: true);

        Assert.Equal([second, first, third], order);
    }

    [Fact]
    public void ReconcilerPrunesOnlyConfirmedRemovedAccounts()
    {
        var current = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var removed = Guid.Parse("00000000-0000-0000-0000-000000000002");

        var pruned = AccountOrderReconciler.Reconcile(
            [removed, current],
            [removed, current],
            [current],
            configuredAccountsAuthoritative: true);
        var preserved = AccountOrderReconciler.Reconcile(
            [current],
            [removed, current],
            [current],
            configuredAccountsAuthoritative: false);

        Assert.Equal([current], pruned);
        Assert.Equal([removed, current], preserved);
    }

    [Fact]
    public void NonAuthoritativeReconcilerKeepsPreservedIdentifiersAtTheStoredBound()
    {
        var configured = Enumerable
            .Range(0, DisplayPreferencesValidator.MaximumAccountOrderEntries)
            .Select(index => Guid.Parse($"00000000-0000-0000-0000-{index:D12}"))
            .ToArray();
        var stale = Enumerable
            .Range(100, 5)
            .Select(index => Guid.Parse($"00000000-0000-0000-0000-{index:D12}"))
            .ToArray();

        var order = AccountOrderReconciler.Reconcile(
            configured,
            stale,
            configured,
            configuredAccountsAuthoritative: false);

        Assert.Equal(DisplayPreferencesValidator.MaximumAccountOrderEntries, order.Count);
        Assert.Equal(stale, order.Take(stale.Length));
        Assert.Equal(order.Count, order.Distinct().Count());
        Assert.All(stale, accountId => Assert.Contains(accountId, order));
        // Surplus newly observed accounts are not silently reordered; presentation appends
        // every unlisted account deterministically.
        Assert.DoesNotContain(configured[^1], order);
    }

    [Fact]
    public void DraftReordersAccountsAndAlwaysBuildsTheFixedMetricLayout()
    {
        var first = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var second = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var applied = DisplayPreferences.Default with
        {
            Metrics =
            [
                new DisplayMetricPreference(DisplayMetricId.RamUsage, Visible: false),
                new DisplayMetricPreference(DisplayMetricId.CpuUtilization, Visible: true),
                new DisplayMetricPreference(DisplayMetricId.GpuUtilization, Visible: true),
                new DisplayMetricPreference(DisplayMetricId.GpuDedicatedMemory, Visible: true),
            ],
            AccountOrder = [first, second],
        };
        var draft = new DisplayPreferencesDraft(applied, Accounts(first, second));

        Assert.True(draft.MoveAccountUp(second));
        Assert.False(draft.MoveAccountUp(second));

        var built = draft.Build(applied.AccountOrder, Accounts(first, second), true);

        Assert.Equal(DisplayPreferences.Default.Metrics, built.Metrics);
        Assert.Equal([second, first], built.AccountOrder);
        Assert.Equal([first, second], applied.AccountOrder);
        Assert.False(applied.Metrics[0].Visible);
    }

    [Fact]
    public void MoveAccountUsesRemovalAdjustedSlotsAndRejectsInvalidOrNoOpBeforeClearingReset()
    {
        var first = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var second = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var third = Guid.Parse("00000000-0000-0000-0000-000000000003");
        var draft = new DisplayPreferencesDraft(
            DisplayPreferences.Default with { AccountOrder = [first, second, third] },
            Accounts(first, second, third));
        Assert.False(draft.MoveAccountUp(first));
        Assert.False(draft.MoveAccountDown(third));
        Assert.True(draft.MoveAccountDown(second));
        Assert.Equal([first, third, second], draft.AccountOrderIds);
        Assert.True(draft.MoveAccountUp(second));
        Assert.Equal([first, second, third], draft.AccountOrderIds);
        Assert.False(draft.IsDirty);

        draft.ResetToDefaults(Accounts(first, second, third));
        Assert.Equal([first, second, third], draft.AccountOrderIds);

        Assert.False(draft.MoveAccount(Guid.NewGuid(), 0));
        Assert.False(draft.MoveAccount(first, -1));
        Assert.False(draft.MoveAccount(first, 4));
        Assert.False(draft.MoveAccount(first, 0));
        Assert.False(draft.MoveAccount(first, 1));
        Assert.True(draft.ResetRequested);

        Assert.True(draft.MoveAccount(first, 3));
        Assert.Equal([second, third, first], draft.AccountOrderIds);
        Assert.False(draft.ResetRequested);

        Assert.True(draft.MoveAccount(first, 0));
        Assert.Equal([first, second, third], draft.AccountOrderIds);
        Assert.False(draft.MoveAccount(first, 1));
    }

    [Fact]
    public void AccountOrderDraftIsDirtyOnlyForReconciledVisibleOrderResetOrExplicitReset()
    {
        var first = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var second = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var applied = DisplayPreferences.Default with { AccountOrder = [first, second] };
        var draft = new DisplayPreferencesDraft(applied, Accounts(first, second));

        Assert.False(draft.IsDirty);
        Assert.True(draft.MoveAccountUp(second));
        Assert.True(draft.IsDirty);
        Assert.True(draft.MoveAccountUp(first));
        Assert.False(draft.IsDirty);

        draft.ResetToDefaults(Accounts(first, second));
        Assert.True(draft.ResetRequested);
        Assert.True(draft.IsDirty);

        draft.ResetToApplied(applied, Accounts(first, second));
        Assert.False(draft.ResetRequested);
        Assert.False(draft.IsDirty);
    }

    [Fact]
    public void AccountOrderEntryCarriesSafeRecoverableAndDisabledBadges()
    {
        var id = Guid.Parse("11111111-0000-0000-0000-000000000001");
        var disabled = new AccountOrderEntry(id, "Codex", "Studio", Enabled: false);
        var recoverable = new AccountOrderEntry(id, "Codex", "Archive", Enabled: false, IsRecoverable: true);

        Assert.Equal("Off", disabled.StatusTag);
        Assert.True(disabled.HasStatusTag);
        Assert.Equal("Recoverable", recoverable.StatusTag);
        Assert.Contains("recoverable", recoverable.AccessibleName, StringComparison.Ordinal);
        Assert.Contains("recoverable", recoverable.TooltipText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("pending", recoverable.TooltipText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\\", recoverable.TooltipText, StringComparison.Ordinal);
        Assert.Contains("Codex", disabled.TooltipText, StringComparison.Ordinal);
        Assert.Contains("Studio", disabled.TooltipText, StringComparison.Ordinal);
    }

    [Fact]
    public void HiddenAndReorderedMetricPreferencesRemainStrictlySerializableForCompatibility()
    {
        const string json = """
            {"version":1,"metrics":[{"id":"gpuDedicatedMemory","visible":false},{"id":"cpuUtilization","visible":true},{"id":"ramUsage","visible":true},{"id":"gpuUtilization","visible":true}],"accountOrder":["00000000-0000-0000-0000-000000000001"]}
            """;

        var parsed = DisplayPreferencesValidator.Parse(json);

        Assert.Equal(DisplayPreferencesParseStatus.Valid, parsed.Status);
        Assert.Equal(DisplayMetricId.GpuDedicatedMemory, parsed.Preferences.Metrics[0].Id);
        Assert.False(parsed.Preferences.Metrics[0].Visible);
        var roundTripped = DisplayPreferencesValidator.Parse(
            DisplayPreferencesValidator.Serialize(parsed.Preferences)).Preferences;
        Assert.Equal(parsed.Preferences.Metrics, roundTripped.Metrics);
        Assert.Equal(parsed.Preferences.AccountOrder, roundTripped.AccountOrder);
    }

    [Theory]
    [InlineData("""{"version":"1","metrics":[{"id":"cpuUtilization","visible":true},{"id":"ramUsage","visible":true},{"id":"gpuUtilization","visible":true},{"id":"gpuDedicatedMemory","visible":true}],"accountOrder":[]}""")]
    [InlineData("""{"version":true,"metrics":[{"id":"cpuUtilization","visible":true},{"id":"ramUsage","visible":true},{"id":"gpuUtilization","visible":true},{"id":"gpuDedicatedMemory","visible":true}],"accountOrder":[]}""")]
    [InlineData("""{"version":null,"metrics":[{"id":"cpuUtilization","visible":true},{"id":"ramUsage","visible":true},{"id":"gpuUtilization","visible":true},{"id":"gpuDedicatedMemory","visible":true}],"accountOrder":[]}""")]
    [InlineData("""{"version":{},"metrics":[{"id":"cpuUtilization","visible":true},{"id":"ramUsage","visible":true},{"id":"gpuUtilization","visible":true},{"id":"gpuDedicatedMemory","visible":true}],"accountOrder":[]}""")]
    [InlineData("""{"version":1.5,"metrics":[{"id":"cpuUtilization","visible":true},{"id":"ramUsage","visible":true},{"id":"gpuUtilization","visible":true},{"id":"gpuDedicatedMemory","visible":true}],"accountOrder":[]}""")]
    public void MalformedVersionValuesAreInvalidWithoutThrowing(string json)
    {
        var parsed = DisplayPreferencesValidator.Parse(json);

        Assert.Equal(DisplayPreferencesParseStatus.Invalid, parsed.Status);
    }

    [Fact]
    public void DraftResetPreservesTemporarilyAbsentAccountPositionsOnNonAuthoritativeCommit()
    {
        var absent = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var current = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var draft = new DisplayPreferencesDraft(
            DisplayPreferences.Default with { AccountOrder = [absent, current] },
            Accounts(current));

        var preserved = draft.Build([absent, current], Accounts(current), currentAccountsAuthoritative: false);
        var pruned = draft.Build([absent, current], Accounts(current), currentAccountsAuthoritative: true);

        Assert.Equal([absent, current], preserved.AccountOrder);
        Assert.Equal([current], pruned.AccountOrder);
    }

    [Fact]
    public void DraftResetThenAccountMoveCommitsTheEditedDraftInsteadOfDeletingIt()
    {
        var first = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var second = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var draft = new DisplayPreferencesDraft(
            DisplayPreferences.Default with { AccountOrder = [second, first] },
            Accounts(first, second));

        draft.ResetToDefaults(Accounts(first, second));
        Assert.True(draft.ResetRequested);

        Assert.True(draft.MoveAccountDown(first));
        Assert.False(draft.ResetRequested);
        var built = draft.Build([second, first], Accounts(first, second), true);
        Assert.Equal([second, first], built.AccountOrder);

        draft.ResetToDefaults(Accounts(first, second));
        Assert.True(draft.ResetRequested);
        Assert.False(draft.MoveAccountUp(first));
        Assert.True(draft.ResetRequested);
    }

    [Fact]
    public void AccountOrderAccessibleNamesDistinguishDuplicateAliases()
    {
        var first = Guid.Parse("11111111-0000-0000-0000-000000000001");
        var second = Guid.Parse("22222222-0000-0000-0000-000000000002");
        var entries = new[]
        {
            new AccountOrderEntry(first, "codex", "same", Enabled: true),
            new AccountOrderEntry(second, "codex", "same", Enabled: true),
        };

        Assert.NotEqual(entries[0].AccessibleName, entries[1].AccessibleName);
        Assert.Contains("111111", entries[0].AccessibleName, StringComparison.Ordinal);
    }

    [Fact]
    public void DraftResetRestoresDefaultAccountOrderAndFixedMetrics()
    {
        var first = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var second = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var applied = DisplayPreferences.Default with
        {
            Metrics =
            [
                new DisplayMetricPreference(DisplayMetricId.RamUsage, Visible: false),
                .. DisplayMetricIds.DefaultOrder
                    .Where(metric => metric != DisplayMetricId.RamUsage)
                    .Select(metric => new DisplayMetricPreference(metric, Visible: true)),
            ],
            AccountOrder = [second, first],
        };
        var draft = new DisplayPreferencesDraft(applied, Accounts(first, second));
        Assert.True(draft.MoveAccountDown(second));

        draft.ResetToDefaults(Accounts(first, second));

        Assert.True(draft.ResetRequested);
        Assert.Equal([first, second], draft.AccountOrder.Select(account => account.AccountId));
        var built = draft.Build(applied.AccountOrder, Accounts(first, second), true);
        Assert.Equal(DisplayPreferences.Default.Metrics, built.Metrics);
        Assert.Equal([first, second], built.AccountOrder);
    }

    [Fact]
    public void AcceptAppliedDeduplicatesSnapshotAccountsWithoutThrowing()
    {
        var first = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var second = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var duplicateFirst = new AccountOrderEntry(first, "codex", "first-again", Enabled: false);
        var accounts = new[]
        {
            Accounts(first)[0],
            duplicateFirst,
            Accounts(second)[0],
        };
        var draft = new DisplayPreferencesDraft(DisplayPreferences.Default, accounts);

        draft.AcceptApplied(
            DisplayPreferences.Default,
            [second, first],
            accounts);

        Assert.Equal([second, first], draft.AccountOrder.Select(account => account.AccountId));
        Assert.Equal("account-0", draft.AccountOrder.Single(entry => entry.AccountId == first).Alias);
        draft.ResetToDefaults(accounts);
        Assert.Equal([first, second], draft.AccountOrder.Select(account => account.AccountId));
    }

    [Fact]
    public void DraftBuildPreservesTemporarilyAbsentAccountsUntilOwnershipIsResolved()
    {
        var first = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var absent = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var draft = new DisplayPreferencesDraft(
            DisplayPreferences.Default with { AccountOrder = [first, absent] },
            Accounts(first));

        var preserved = draft.Build([first, absent], Accounts(first), currentAccountsAuthoritative: false);
        var pruned = draft.Build([first, absent], Accounts(first), currentAccountsAuthoritative: true);

        Assert.Equal([first, absent], preserved.AccountOrder);
        Assert.Equal([first], pruned.AccountOrder);
    }

    private static AccountOrderEntry[] Accounts(params Guid[] accountIds) =>
        accountIds
            .Select((accountId, index) => new AccountOrderEntry(
                accountId,
                "codex",
                $"account-{index}",
                Enabled: true))
            .ToArray();
}

public sealed class DisplayPreferencesStoreTests : IDisposable
{
    private readonly string _directory;
    private readonly DisplayPreferencesStore _store;

    public DisplayPreferencesStoreTests()
    {
        _directory = Path.Combine(
            Path.GetTempPath(),
            "BaboJUPulseDisplayPreferencesTests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _store = new DisplayPreferencesStore(Path.Combine(_directory, "display-preferences.json"));
    }

    [Fact]
    public async Task MissingFileUsesDefaultsWithoutWriting()
    {
        var load = await _store.LoadAsync(CancellationToken.None);

        Assert.Equal(DisplayPreferencesLoadStatus.Missing, load.Status);
        Assert.False(load.RequiresRecovery);
        Assert.False(File.Exists(_store.FilePath));
        Assert.Equal(DisplayMetricIds.DefaultOrder, load.Preferences.Metrics.Select(metric => metric.Id));
    }

    [Fact]
    public async Task CustomPreferencesRoundTripAndSurviveStoreRestart()
    {
        var accountId = Guid.NewGuid();
        var preferences = new DisplayPreferences
        {
            Metrics =
            [
                new DisplayMetricPreference(DisplayMetricId.RamUsage, Visible: true),
                new DisplayMetricPreference(DisplayMetricId.CpuUtilization, Visible: false),
                new DisplayMetricPreference(DisplayMetricId.GpuDedicatedMemory, Visible: false),
                new DisplayMetricPreference(DisplayMetricId.GpuUtilization, Visible: true),
            ],
            AccountOrder = [accountId],
        };

        var saved = await _store.SaveAsync(preferences, CancellationToken.None);
        var load = await new DisplayPreferencesStore(_store.FilePath).LoadAsync(CancellationToken.None);

        Assert.True(saved.IsSuccess);
        Assert.Equal(DisplayPreferencesLoadStatus.Valid, load.Status);
        Assert.Equal(preferences.Metrics, load.Preferences.Metrics);
        Assert.Equal([accountId], load.Preferences.AccountOrder);
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
    }

    [Fact]
    public async Task HiddenAndReorderedValidityFileLoadsWithoutRewritingOriginalBytes()
    {
        const string json = """
            {"version":1,"metrics":[{"id":"ramUsage","visible":false},{"id":"cpuUtilization","visible":true},{"id":"gpuSharedMemory","visible":true},{"id":"gpuUtilization","visible":false},{"id":"gpuDedicatedMemory","visible":true}],"accountOrder":["00000000-0000-0000-0000-000000000001"]}
            """;
        var bytes = Encoding.UTF8.GetBytes(json);
        await File.WriteAllBytesAsync(_store.FilePath, bytes);

        var load = await _store.LoadAsync(CancellationToken.None);

        Assert.Equal(DisplayPreferencesLoadStatus.Valid, load.Status);
        Assert.False(load.RequiresRecovery);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(_store.FilePath));
        Assert.Equal(
            Guid.Parse("00000000-0000-0000-0000-000000000001"),
            Assert.Single(load.Preferences.AccountOrder));
    }

    [Fact]
    public async Task AccountOrderSaveRewritesTheFixedMetricLayout()
    {
        var accountId = Guid.NewGuid();
        var draft = new DisplayPreferencesDraft(
            DisplayPreferences.Default with
            {
                Metrics =
                [
                    new DisplayMetricPreference(DisplayMetricId.RamUsage, Visible: false),
                    new DisplayMetricPreference(DisplayMetricId.CpuUtilization, Visible: true),
                    new DisplayMetricPreference(DisplayMetricId.GpuUtilization, Visible: true),
                    new DisplayMetricPreference(DisplayMetricId.GpuDedicatedMemory, Visible: true),
                ],
            },
            [new AccountOrderEntry(accountId, "Codex", "Work", Enabled: true)]);

        var built = draft.Build([], [new AccountOrderEntry(accountId, "Codex", "Work", Enabled: true)], true);
        var saved = await _store.SaveAsync(built, CancellationToken.None);
        var load = await _store.LoadAsync(CancellationToken.None);

        Assert.True(saved.IsSuccess);
        Assert.Equal(DisplayPreferencesLoadStatus.Valid, load.Status);
        Assert.Equal(DisplayPreferences.Default.Metrics, load.Preferences.Metrics);
        Assert.Equal([accountId], load.Preferences.AccountOrder);
    }

    [Fact]
    public async Task MalformedVersionContentIsInvalidAndPreservesOriginalBytes()
    {
        const string json = """{"version":"1","metrics":[{"id":"cpuUtilization","visible":true},{"id":"ramUsage","visible":true},{"id":"gpuUtilization","visible":true},{"id":"gpuDedicatedMemory","visible":true}],"accountOrder":[]}""";
        var bytes = Encoding.UTF8.GetBytes(json);
        await File.WriteAllBytesAsync(_store.FilePath, bytes);

        var load = await _store.LoadAsync(CancellationToken.None);

        Assert.Equal(DisplayPreferencesLoadStatus.Invalid, load.Status);
        Assert.True(load.RequiresRecovery);
        Assert.Equal(DisplayPreferences.Default.Metrics, load.Preferences.Metrics);
        Assert.Empty(load.Preferences.AccountOrder);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(_store.FilePath));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("""{"version":1,"metrics":[{"id":"cpuUtilization","visible":true},{"id":"ramUsage","visible":true},{"id":"gpuUtilization","visible":true},{"id":"gpuDedicatedMemory","visible":true}]}""")]
    [InlineData("""{"version":1,"metrics":[{"id":"cpuUtilization","visible":true},{"id":"ramUsage","visible":true},{"id":"gpuUtilization","visible":true},{"id":"gpuDedicatedMemory","visible":true}],"accountOrder":[],"extra":true}""")]
    [InlineData("""{"version":1,"metrics":[{"id":"cpuUtilization","visible":true},{"id":"ramUsage","visible":true},{"id":"gpuUtilization","visible":true},{"id":"gpuDedicatedMemory","visible":true}],"accountOrder":[],"version":1}""")]
    public async Task InvalidFileFallsBackToDefaultsAndPreservesOriginalBytes(string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        await File.WriteAllBytesAsync(_store.FilePath, bytes);

        var load = await _store.LoadAsync(CancellationToken.None);

        Assert.Equal(DisplayPreferencesLoadStatus.Invalid, load.Status);
        Assert.True(load.RequiresRecovery);
        Assert.NotNull(load.RecoveryMessage);
        Assert.Equal(DisplayPreferences.Default.Metrics, load.Preferences.Metrics);
        Assert.Empty(load.Preferences.AccountOrder);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(_store.FilePath));
    }

    [Fact]
    public async Task UnsupportedVersionFallsBackToDefaultsAndPreservesOriginalBytes()
    {
        const string json = """{"version":2,"metrics":[{"id":"cpuUtilization","visible":true},{"id":"ramUsage","visible":true},{"id":"gpuUtilization","visible":true},{"id":"gpuDedicatedMemory","visible":true}],"accountOrder":[]}""";
        var bytes = Encoding.UTF8.GetBytes(json);
        await File.WriteAllBytesAsync(_store.FilePath, bytes);

        var load = await _store.LoadAsync(CancellationToken.None);

        Assert.Equal(DisplayPreferencesLoadStatus.UnsupportedVersion, load.Status);
        Assert.True(load.RequiresRecovery);
        Assert.Equal(DisplayPreferences.Default.Metrics, load.Preferences.Metrics);
        Assert.Empty(load.Preferences.AccountOrder);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(_store.FilePath));
    }

    [Fact]
    public async Task OversizedFileFallsBackToDefaultsWithoutReadingContent()
    {
        await File.WriteAllTextAsync(
            _store.FilePath,
            new string(' ', DisplayPreferencesStore.MaximumFileBytes + 1),
            Encoding.UTF8);

        var load = await _store.LoadAsync(CancellationToken.None);

        Assert.Equal(DisplayPreferencesLoadStatus.Invalid, load.Status);
        Assert.True(new FileInfo(_store.FilePath).Length > DisplayPreferencesStore.MaximumFileBytes);
    }

    [Fact]
    public async Task LegacyFiveMetricFileLoadsAsNormalizedFourMetricsWithoutRecovery()
    {
        const string json = """
            {"version":1,"metrics":[{"id":"ramUsage","visible":true},{"id":"cpuUtilization","visible":false},{"id":"gpuSharedMemory","visible":true},{"id":"gpuUtilization","visible":true},{"id":"gpuDedicatedMemory","visible":false}],"accountOrder":[]}
            """;
        var bytes = Encoding.UTF8.GetBytes(json);
        await File.WriteAllBytesAsync(_store.FilePath, bytes);

        var load = await _store.LoadAsync(CancellationToken.None);

        Assert.Equal(DisplayPreferencesLoadStatus.Valid, load.Status);
        Assert.False(load.RequiresRecovery);
        Assert.Null(load.RecoveryMessage);
        Assert.Equal(
            [
                new DisplayMetricPreference(DisplayMetricId.RamUsage, Visible: true),
                new DisplayMetricPreference(DisplayMetricId.CpuUtilization, Visible: false),
                new DisplayMetricPreference(DisplayMetricId.GpuUtilization, Visible: true),
                new DisplayMetricPreference(DisplayMetricId.GpuDedicatedMemory, Visible: false),
            ],
            load.Preferences.Metrics);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(_store.FilePath));
    }

    [Theory]
    [InlineData("""{"version":1,"metrics":[{"id":"cpuUtilization","visible":true},{"id":"cpuUtilization","visible":false},{"id":"gpuUtilization","visible":true},{"id":"gpuDedicatedMemory","visible":true},{"id":"gpuSharedMemory","visible":true}],"accountOrder":[]}""")]
    [InlineData("""{"version":1,"metrics":[{"id":"cpuUtilization","visible":true},{"id":"gpuUtilization","visible":true},{"id":"gpuDedicatedMemory","visible":true},{"id":"gpuSharedMemory","visible":true},{"id":"temperature","visible":true}],"accountOrder":[]}""")]
    [InlineData("""{"version":1,"metrics":[{"id":"cpuUtilization","visible":true},{"id":"gpuUtilization","visible":true},{"id":"gpuDedicatedMemory","visible":true},{"id":"gpuSharedMemory","visible":true},{"id":"ramUsage","visible":true}],"accountOrder":["00000000-0000-0000-0000-000000000001","00000000-0000-0000-0000-000000000001"]}""")]
    public async Task DuplicateOrUnknownIdentifiersAreRejected(string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        await File.WriteAllBytesAsync(_store.FilePath, bytes);

        var load = await _store.LoadAsync(CancellationToken.None);

        Assert.Equal(DisplayPreferencesLoadStatus.Invalid, load.Status);
        Assert.True(load.RequiresRecovery);
        Assert.Equal(DisplayPreferences.Default.Metrics, load.Preferences.Metrics);
        Assert.Empty(load.Preferences.AccountOrder);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(_store.FilePath));
    }

    [Fact]
    public async Task ResetDeletesOnlyThePreferenceFileAndThenUsesDefaults()
    {
        var preferences = DisplayPreferences.Default with
        {
            Metrics =
            [
                new DisplayMetricPreference(DisplayMetricId.RamUsage, Visible: false),
                .. DisplayMetricIds.DefaultOrder
                    .Where(metric => metric != DisplayMetricId.RamUsage)
                    .Select(metric => new DisplayMetricPreference(metric, Visible: true)),
            ],
        };
        Assert.True((await _store.SaveAsync(preferences, CancellationToken.None)).IsSuccess);

        var reset = await _store.ResetAsync(CancellationToken.None);
        var load = await _store.LoadAsync(CancellationToken.None);

        Assert.True(reset.IsSuccess);
        Assert.False(File.Exists(_store.FilePath));
        Assert.Equal(DisplayPreferencesLoadStatus.Missing, load.Status);
        Assert.Equal(DisplayMetricIds.DefaultOrder, load.Preferences.Metrics.Select(metric => metric.Id));
    }

    [Fact]
    public async Task CanceledSaveLeavesPreviousDurablePreferencesAndNoTemporaryFile()
    {
        var original = DisplayPreferences.Default with { AccountOrder = [Guid.NewGuid()] };
        Assert.True((await _store.SaveAsync(original, CancellationToken.None)).IsSuccess);
        var bytes = await File.ReadAllBytesAsync(_store.FilePath);

        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _store.SaveAsync(DisplayPreferences.Default, cancellation.Token));

        Assert.Equal(bytes, await File.ReadAllBytesAsync(_store.FilePath));
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
    }

    [Fact]
    public async Task FailedSaveLeavesPreviousDurablePreferencesAndNoTemporaryFile()
    {
        var original = DisplayPreferences.Default with { AccountOrder = [Guid.NewGuid()] };
        Assert.True((await _store.SaveAsync(original, CancellationToken.None)).IsSuccess);
        var bytes = await File.ReadAllBytesAsync(_store.FilePath);
        var store = new DisplayPreferencesStore(
            _store.FilePath,
            new FailingFileSystem(PhysicalPreferenceFileSystem.Instance));

        var result = await store.SaveAsync(DisplayPreferences.Default, CancellationToken.None);

        Assert.Equal(DisplayPreferencesStoreOutcome.StorageFailure, result.Outcome);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(_store.FilePath));
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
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

    private sealed class FailingFileSystem : IPreferenceFileSystem
    {
        private readonly IPreferenceFileSystem _inner;

        public FailingFileSystem(IPreferenceFileSystem inner) => _inner = inner;

        public Task<PreferenceFileReadResult> ReadAllTextAsync(
            string path,
            int maximumBytes,
            CancellationToken cancellationToken) =>
            _inner.ReadAllTextAsync(path, maximumBytes, cancellationToken);

        public Task WriteAllTextAsync(string path, string text, CancellationToken cancellationToken) =>
            throw new IOException("Injected display preference write failure.");

        public void MoveReplace(string sourcePath, string destinationPath) =>
            _inner.MoveReplace(sourcePath, destinationPath);

        public void Delete(string path) => _inner.Delete(path);

        public void CreateDirectory(string path) => _inner.CreateDirectory(path);
    }
}
