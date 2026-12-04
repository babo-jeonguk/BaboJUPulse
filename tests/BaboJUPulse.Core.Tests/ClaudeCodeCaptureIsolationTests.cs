using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.ClaudeCode;
using BaboJUPulse.Core.Quotas.PassiveCapture;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeCaptureIsolationTests
{
    [Fact]
    public async Task TwoGenerationsWriteAndReadOnlyTheirOwnSnapshot()
    {
        using var fixture = new IsolationFixture();
        var first = await fixture.EnrollAsync(fixture.CreateDirectory("first"));
        var second = await fixture.EnrollAsync(fixture.CreateDirectory("second"));

        Assert.True(fixture.Write(first, 25, "session-a"));
        Assert.True(fixture.Write(second, 75, "session-b"));

        var firstRead = fixture.Read(first);
        var secondRead = fixture.Read(second);
        Assert.Equal(25m, firstRead.Snapshot?.FiveHour?.UsedPercentage);
        Assert.Equal(75m, secondRead.Snapshot?.FiveHour?.UsedPercentage);
        Assert.NotEqual(
            IsolationCapture.Generation(first),
            IsolationCapture.Generation(second));
    }

    [Fact]
    public async Task ACommandNamingOneGenerationCannotWriteAnotherContext()
    {
        using var fixture = new IsolationFixture();
        var first = await fixture.EnrollAsync(fixture.CreateDirectory("first"));
        var second = await fixture.EnrollAsync(fixture.CreateDirectory("second"));
        Assert.True(fixture.Write(second, 75, "session-b"));
        var secondSnapshot = fixture.ReadSnapshotText(second);

        Assert.False(fixture.WriteWith(
            IsolationCapture.Generation(first),
            IsolationCapture.Context(second),
            10,
            "session-a"));
        Assert.False(fixture.WriteWith(
            IsolationCapture.Generation(second),
            IsolationCapture.Context(first),
            10,
            "session-a"));

        Assert.Equal(secondSnapshot, fixture.ReadSnapshotText(second));
        Assert.Equal(75m, fixture.Read(second).Snapshot?.FiveHour?.UsedPercentage);
    }

    [Fact]
    public async Task RemovingOneContextPreservesTheSiblingConfigurationMarkerAndSnapshot()
    {
        using var fixture = new IsolationFixture();
        var first = await fixture.EnrollAsync(fixture.CreateDirectory("first"));
        var second = await fixture.EnrollAsync(fixture.CreateDirectory("second"));
        Assert.True(fixture.Write(second, 75, "session-b"));
        var siblingSnapshot = fixture.ReadSnapshotText(second);

        var removed = await fixture.RemoveAsync(first);

        Assert.True(removed.IsSuccess);
        Assert.Null(await fixture.LoadAsync(first.AccountId));
        Assert.NotNull(await fixture.LoadAsync(second.AccountId));
        Assert.False(File.Exists(fixture.MarkerPath(first)));
        Assert.True(File.Exists(fixture.MarkerPath(second)));
        Assert.Equal(siblingSnapshot, fixture.ReadSnapshotText(second));
        Assert.True(fixture.Write(second, 80, "session-b"));
    }

    [Fact]
    public async Task RemovingOneContextDoesNotBlockOnASiblingHelperLock()
    {
        using var fixture = new IsolationFixture();
        var first = await fixture.EnrollAsync(fixture.CreateDirectory("first"));
        var second = await fixture.EnrollAsync(fixture.CreateDirectory("second"));
        Assert.True(fixture.Write(second, 75, "session-b"));

        using var acquired = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var holder = Task.Run(() =>
        {
            using var siblingLock = ClaudeCodeCaptureLock.TryAcquire(
                fixture.Paths(second),
                TimeSpan.FromSeconds(5));
            acquired.Set();
            _ = release.Wait(TimeSpan.FromSeconds(10));
        });
        Assert.True(acquired.Wait(TimeSpan.FromSeconds(5)));

        AccountOperationResult removed;
        try
        {
            removed = await fixture.RemoveAsync(first);
        }
        finally
        {
            release.Set();
            await holder;
        }

        Assert.True(removed.IsSuccess);
        Assert.True(File.Exists(fixture.MarkerPath(second)));
        Assert.Equal(75m, fixture.Read(second).Snapshot?.FiveHour?.UsedPercentage);
    }

    [Fact]
    public async Task AnUnreadableGenerationRetainsTheRecordAndReportsCleanupIncomplete()
    {
        using var fixture = new IsolationFixture();
        var account = await fixture.EnrollAsync(fixture.CreateDirectory("first"));
        await fixture.ReplaceSettingsAsync(
            account,
            new Dictionary<string, string>(StringComparer.Ordinal));
        await fixture.RestartAsync();

        var removed = await fixture.RemoveAsync(account);

        Assert.True(removed.IsCleanupIncomplete);
        Assert.NotNull(await fixture.LoadAsync(account.AccountId));
    }

    [Fact]
    public async Task EnableRevalidatesTheDeclaredContextAndKeepsTheRecord()
    {
        using var fixture = new IsolationFixture();
        var account = await fixture.EnrollAsync(fixture.CreateDirectory("first"));
        Assert.True((await fixture.DisableAsync(account)).IsSuccess);
        Directory.Delete(IsolationFixture.ConfigDirectory(account), recursive: true);

        var enabled = await fixture.EnableAsync(account);

        Assert.False(enabled.IsSuccess);
        Assert.Equal(QuotaFailureKind.ContextUnavailable, enabled.Failure?.Kind);
        Assert.False(fixture.IsEnabled(account.AccountId));
        Assert.NotNull(await fixture.LoadAsync(account.AccountId));
    }

    [Fact]
    public async Task RestartKeepsAHealthyContextActiveWhenItsSiblingDirectoryIsMissing()
    {
        using var fixture = new IsolationFixture();
        var first = await fixture.EnrollAsync(fixture.CreateDirectory("first"));
        var second = await fixture.EnrollAsync(fixture.CreateDirectory("second"));
        Assert.True(fixture.Write(first, 25, "session-a"));
        Directory.Delete(IsolationFixture.ConfigDirectory(second), recursive: true);

        await fixture.RestartAsync();

        Assert.True(fixture.IsEnabled(first.AccountId));
        Assert.NotEqual(
            QuotaRefreshStatus.ContextUnavailable,
            fixture.GetState(first.AccountId)?.Status);
        Assert.False(fixture.IsEnabled(second.AccountId));
        Assert.Equal(
            QuotaRefreshStatus.ContextUnavailable,
            fixture.GetState(second.AccountId)?.Status);
        Assert.NotNull(await fixture.LoadAsync(second.AccountId));
        Assert.True((await fixture.RemoveAsync(second)).IsSuccess);
        Assert.True(fixture.IsEnabled(first.AccountId));
    }

    [Fact]
    public async Task RestartPreservesBothHealthyContextsAndTheirOriginalContent()
    {
        using var fixture = new IsolationFixture();
        var first = await fixture.EnrollAsync(fixture.CreateDirectory("first"));
        var second = await fixture.EnrollAsync(fixture.CreateDirectory("second"));
        Assert.True(fixture.Write(first, 25, "session-a"));
        Assert.True(fixture.Write(second, 75, "session-b"));
        var firstSnapshot = fixture.ReadSnapshotText(first);
        var secondSnapshot = fixture.ReadSnapshotText(second);

        await fixture.RestartAsync();

        Assert.NotNull(await fixture.LoadAsync(first.AccountId));
        Assert.NotNull(await fixture.LoadAsync(second.AccountId));
        Assert.Equal(firstSnapshot, fixture.ReadSnapshotText(first));
        Assert.Equal(secondSnapshot, fixture.ReadSnapshotText(second));
        Assert.True(fixture.Write(first, 30, "session-a"));
        Assert.True(fixture.Write(second, 80, "session-b"));
    }
}

internal sealed class IsolationFixture : IDisposable
{
    private readonly AccountStoreTestSupport.TempStore _store = new();
    private readonly InMemoryAccountKeyStore _keys = new();
    private readonly string _captureRoot;
    private readonly ClaudeCodeProviderComposition _composition;
    private AccountRuntimeSet _runtimes;
    private AccountEnrollmentWorkflow _workflow;
    private AccountSettingsService _settings;

    internal IsolationFixture()
    {
        Root = Path.Combine(_store.Directory, "claude-root");
        Directory.CreateDirectory(Root);
        _captureRoot = Path.Combine(Root, "capture");
        _composition = new ClaudeCodeProviderComposition(TimeProvider.System, _captureRoot);
        _runtimes = IsolationServices.CreateRuntimes(_composition);
        var services = IsolationServices.Create(_store.Store, _keys, _composition, _runtimes);
        _workflow = services.Workflow;
        _settings = services.Settings;
    }

    internal string Root { get; }

    internal string CreateDirectory(string name)
    {
        var path = Path.Combine(Root, name);
        Directory.CreateDirectory(path);
        return path;
    }

    internal async Task<AccountConfiguration> EnrollAsync(string configDirectory)
    {
        var request = IsolationServices.CreateEnrollmentRequest(configDirectory);
        var result = await _workflow.EnrollAsync(request, CancellationToken.None);
        Assert.True(result.IsSuccess);
        var accountId = result.AccountId ??
            throw new InvalidOperationException("The test enrollment did not return an account identity.");
        return await LoadAsync(accountId.Value) ??
            throw new InvalidOperationException("The test enrollment was not persisted.");
    }

    internal bool Write(AccountConfiguration configuration, decimal fiveHour, string sessionId) =>
        IsolationCapture.Write(
            _captureRoot,
            IsolationCapture.Generation(configuration),
            IsolationCapture.Context(configuration),
            fiveHour,
            sessionId);

    internal bool WriteWith(
        Guid generation,
        Guid context,
        decimal fiveHour,
        string sessionId) =>
        IsolationCapture.Write(_captureRoot, generation, context, fiveHour, sessionId);

    internal ClaudeCodeCaptureReadResult Read(AccountConfiguration configuration) =>
        IsolationCapture.Read(_captureRoot, configuration);

    internal PassiveCapturePaths Paths(AccountConfiguration configuration) =>
        IsolationCapture.Paths(_captureRoot, configuration);

    internal string MarkerPath(AccountConfiguration configuration) =>
        Paths(configuration).MarkerPath;

    internal string ReadSnapshotText(AccountConfiguration configuration) =>
        File.ReadAllText(Paths(configuration).SnapshotPath);

    internal static string ConfigDirectory(AccountConfiguration configuration) =>
        configuration.ProviderSettings[ClaudeCodeProviderComposition.ConfigDirectoryKey];

    internal QuotaAccountState? GetState(Guid accountId) =>
        _runtimes.TryGet(new QuotaAccountId(accountId), out var runtime)
            ? runtime.GetCurrentState()
            : null;

    internal bool IsEnabled(Guid accountId) =>
        _runtimes.TryGet(new QuotaAccountId(accountId), out var runtime) && runtime.IsEnabled;

    internal async Task<AccountOperationResult> RemoveAsync(AccountConfiguration configuration) =>
        await _settings.RemoveAsync(
            new QuotaAccountId(configuration.AccountId),
            CancellationToken.None);

    internal async Task<AccountOperationResult> DisableAsync(AccountConfiguration configuration) =>
        await _settings.DisableAsync(
            new QuotaAccountId(configuration.AccountId),
            CancellationToken.None);

    internal async Task<AccountOperationResult> EnableAsync(AccountConfiguration configuration) =>
        await _settings.EnableAsync(
            new QuotaAccountId(configuration.AccountId),
            CancellationToken.None);

    internal async Task<AccountConfiguration?> LoadAsync(Guid accountId) =>
        (await _store.Store.LoadAsync(CancellationToken.None)).Accounts
            .FirstOrDefault(account => account.AccountId == accountId);

    internal async Task ReplaceSettingsAsync(
        AccountConfiguration configuration,
        IReadOnlyDictionary<string, string> settings)
    {
        var updated = configuration with { ProviderSettings = settings };
        var result = await _store.Store.UpdateAsync(
            configuration,
            updated,
            CancellationToken.None);
        Assert.True(result.IsSuccess);
    }

    internal async Task RestartAsync()
    {
        _runtimes.Dispose();
        _runtimes = IsolationServices.CreateRuntimes(_composition);
        var services = IsolationServices.Create(_store.Store, _keys, _composition, _runtimes);
        _workflow = services.Workflow;
        _settings = services.Settings;
        _ = await _settings.LoadAsync(CancellationToken.None);
    }

    public void Dispose()
    {
        _runtimes.Dispose();
        _store.Dispose();
    }
}

internal static class IsolationCapture
{
    internal static bool Write(
        string captureRoot,
        Guid generation,
        Guid context,
        decimal fiveHour,
        string sessionId)
    {
        var store = new ClaudeCodeCaptureStore(captureRoot, TimeProvider.System);
        return store.Write(
            generation,
            context,
            new ClaudeCodeStatusLinePayload(
                new ClaudeCodeStatusLineWindow(fiveHour, null),
                null,
                "2.1.312",
                sessionId));
    }

    internal static ClaudeCodeCaptureReadResult Read(
        string captureRoot,
        AccountConfiguration configuration) =>
        new ClaudeCodeCaptureStore(captureRoot, TimeProvider.System)
            .Read(Generation(configuration), Context(configuration));

    internal static Guid Generation(AccountConfiguration configuration) =>
        Guid.ParseExact(
            configuration.ProviderSettings[ClaudeCodeProviderComposition.CaptureGenerationKey],
            "D");

    internal static Guid Context(AccountConfiguration configuration) =>
        Guid.ParseExact(
            configuration.ProviderSettings[ClaudeCodeProviderComposition.CaptureContextKey],
            "D");

    internal static PassiveCapturePaths Paths(
        string captureRoot,
        AccountConfiguration configuration) =>
        ClaudeCodeCapturePaths.Create(captureRoot, Generation(configuration));
}

internal sealed record IsolationServices(
    AccountEnrollmentWorkflow Workflow,
    AccountSettingsService Settings)
{
    internal static IsolationServices Create(
        LocalAccountStore store,
        InMemoryAccountKeyStore keys,
        ClaudeCodeProviderComposition composition,
        AccountRuntimeSet runtimes)
    {
        var binding = new AccountBindingService(keys, TimeProvider.System);
        var bindingWorkflow = CreateBindingWorkflow(store, binding, composition, runtimes);
        return new IsolationServices(
            CreateEnrollment(runtimes, bindingWorkflow, composition),
            CreateSettings(store, runtimes, binding, bindingWorkflow, composition));
    }

    internal static AccountEnrollmentRequest CreateEnrollmentRequest(string configDirectory) =>
        new(
            "Claude Code",
            consentGranted: true,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [ClaudeCodeProviderComposition.ConfigDirectoryKey] = configDirectory,
            });

    internal static AccountRuntimeSet CreateRuntimes(ClaudeCodeProviderComposition composition) =>
        new(
            TimeProvider.System,
            QuotaRefreshPolicy.Default,
            new QuotaProviderCompositionResolver([composition]),
            static (_, _, _) => { });

    private static AccountBindingWorkflow CreateBindingWorkflow(
        LocalAccountStore store,
        AccountBindingService binding,
        ClaudeCodeProviderComposition composition,
        AccountRuntimeSet runtimes) =>
        new(
            store,
            binding,
            runtimes,
            new AccountLocalState(
                (_, settings, _) => composition.RemoveLocalStateAsync(settings, CancellationToken.None),
                (_, settings, cancellationToken) =>
                    composition.CreateLocalStateAsync(settings, cancellationToken)));

    private static AccountEnrollmentWorkflow CreateEnrollment(
        AccountRuntimeSet runtimes,
        AccountBindingWorkflow bindingWorkflow,
        ClaudeCodeProviderComposition composition) =>
        new(
            runtimes,
            bindingWorkflow,
            composition,
            runtimes.OperationLimiter,
            new AccountEnrollmentReservations());

    private static AccountSettingsService CreateSettings(
        LocalAccountStore store,
        AccountRuntimeSet runtimes,
        AccountBindingService binding,
        AccountBindingWorkflow bindingWorkflow,
        ClaudeCodeProviderComposition composition) =>
        new(
            store,
            runtimes,
            binding,
            bindingWorkflow,
            static _ => { },
            new QuotaProviderCompositionResolver([composition]));
}
