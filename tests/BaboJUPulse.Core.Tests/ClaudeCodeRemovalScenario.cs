using System.Text;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.ClaudeCode;
using BaboJUPulse.Core.Quotas.PassiveCapture;

namespace BaboJUPulse.Core.Tests;

internal sealed record ClaudeCodeRemovalResult(
    bool Removed,
    bool ConfigurationGone,
    bool KeyGone,
    bool MarkerGone,
    bool SnapshotGone,
    bool OldCommandNoOp);

internal sealed record ClaudeCodeCleanupFailureResult(
    bool FirstCleanupIncomplete,
    bool ConfigurationRetained,
    bool MarkerRetained,
    bool RetryRemoved);

internal static class ClaudeCodeRemovalScenario
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    internal static async Task<ClaudeCodeRemovalResult> RunRemovalAsync()
    {
        using var fixture = new Fixture();
        var configuration = await fixture.EnrollAsync();
        await fixture.WriteDataAsync(configuration);
        var paths = fixture.Paths(configuration);
        Assert.True(File.Exists(paths.MarkerPath));
        Assert.True(File.Exists(paths.SnapshotPath));

        var removed = await fixture.Services.Settings.RemoveAsync(CancellationToken.None);
        await fixture.ForwardOldCommandAsync(configuration);

        return new ClaudeCodeRemovalResult(
            removed.IsSuccess,
            await fixture.LoadConfigurationAsync() is null,
            fixture.Services.Keys.Count == 0,
            !File.Exists(paths.MarkerPath),
            !File.Exists(paths.SnapshotPath),
            !File.Exists(paths.SnapshotPath));
    }

    internal static async Task<ClaudeCodeCleanupFailureResult> RunCleanupFailureAsync()
    {
        using var fixture = new Fixture();
        var configuration = await fixture.EnrollAsync();
        await fixture.WriteDataAsync(configuration);
        var paths = fixture.Paths(configuration);

        using var acquired = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var holder = Task.Run(() =>
        {
            using var coordination = ClaudeCodeCaptureLock.TryAcquire(
                paths,
                TimeSpan.FromSeconds(5));
            acquired.Set();
            _ = release.Wait(TimeSpan.FromSeconds(10));
        });

        Assert.True(acquired.Wait(TimeSpan.FromSeconds(5)));
        AccountOperationResult first;
        try
        {
            first = await fixture.Services.Settings.RemoveAsync(CancellationToken.None);
        }
        finally
        {
            release.Set();
            await holder.ConfigureAwait(false);
        }

        var retained = await fixture.LoadConfigurationAsync();
        var markerRetained = File.Exists(paths.MarkerPath);
        var retry = await fixture.Services.Settings.RemoveAsync(CancellationToken.None);
        return new ClaudeCodeCleanupFailureResult(
            first.IsCleanupIncomplete,
            retained is not null,
            markerRetained,
            retry.IsSuccess);
    }

    private sealed class Fixture : IDisposable
    {
        private readonly string _captureRoot;

        internal Fixture()
        {
            Services = new ClaudeCodeRemovalServices(Start);
            _captureRoot = Services.CaptureRoot;
        }

        internal ClaudeCodeRemovalServices Services { get; }

        internal Task<AccountConfiguration> EnrollAsync() =>
            RemovalScenarioActions.EnrollAsync(Services);

        internal async Task<AccountConfiguration?> LoadConfigurationAsync() =>
            (await Services.Store.Store.LoadAsync(CancellationToken.None)).Configuration;

        internal PassiveCapturePaths Paths(AccountConfiguration configuration) =>
            RemovalScenarioActions.Paths(_captureRoot, configuration);

        internal Task WriteDataAsync(AccountConfiguration configuration) =>
            RemovalCaptureWriter.WriteAsync(
                configuration,
                _captureRoot,
                Services.Time,
                """{"session_id":"removal-session","rate_limits":{"five_hour":{"used_percentage":25}}}""");

        internal Task ForwardOldCommandAsync(AccountConfiguration configuration) =>
            RemovalCaptureWriter.WriteAsync(
                configuration,
                _captureRoot,
                Services.Time,
                """{"session_id":"removal-session","rate_limits":{"five_hour":{"used_percentage":50}}}""");

        public void Dispose() => Services.Dispose();
    }
}

internal sealed class ClaudeCodeRemovalServices : IDisposable
{
    internal ClaudeCodeRemovalServices(DateTimeOffset start)
    {
        Store = CreateStore();
        CaptureRoot = CreateCaptureRoot(Store);
        Time = new ManualTimeProvider(start);
        Composition = new ClaudeCodeProviderComposition(Time, CaptureRoot);
        Keys = new InMemoryAccountKeyStore();
        var binding = CreateBinding(Keys, Time);
        Runtimes = CreateRuntimes(Time, Composition);
        var workflow = CreateWorkflow(Store, binding, Runtimes, Composition);
        Enrollment = new AccountEnrollmentWorkflow(
            Runtimes,
            workflow,
            Composition,
            Runtimes.OperationLimiter,
            new AccountEnrollmentReservations());
        Settings = CreateSettings(Store, Runtimes, binding, workflow);
    }

    private static AccountStoreTestSupport.TempStore CreateStore() => new();

    private static string CreateCaptureRoot(AccountStoreTestSupport.TempStore store) =>
        Path.Combine(store.Directory, "capture");

    private static AccountBindingService CreateBinding(
        InMemoryAccountKeyStore keys,
        TimeProvider time) =>
        new(keys, time);

    private static AccountRuntimeSet CreateRuntimes(
        TimeProvider time,
        ClaudeCodeProviderComposition composition) =>
        new(
            time,
            new QuotaRefreshPolicy(minimumManualRefreshAge: TimeSpan.Zero),
            new QuotaProviderCompositionResolver([composition]),
            static (_, _, _) => { });

    private static AccountBindingWorkflow CreateWorkflow(
        AccountStoreTestSupport.TempStore store,
        AccountBindingService binding,
        AccountRuntimeSet runtimes,
        ClaudeCodeProviderComposition composition) =>
        new(
            store.Store,
            binding,
            runtimes,
            new AccountLocalState(
                (_, settings, _) =>
                    composition.RemoveLocalStateAsync(settings, CancellationToken.None),
                (_, settings, cancellationToken) =>
                    composition.CreateLocalStateAsync(settings, cancellationToken)));

    private static AccountSettingsService CreateSettings(
        AccountStoreTestSupport.TempStore store,
        AccountRuntimeSet runtimes,
        AccountBindingService binding,
        AccountBindingWorkflow workflow) =>
        new(
            store.Store,
            runtimes,
            binding,
            workflow,
            static _ => { });

    internal AccountStoreTestSupport.TempStore Store { get; }

    internal AccountRuntimeSet Runtimes { get; }

    internal string CaptureRoot { get; }

    internal ManualTimeProvider Time { get; }

    internal ClaudeCodeProviderComposition Composition { get; }

    internal InMemoryAccountKeyStore Keys { get; }

    internal AccountRuntime Runtime => Runtimes.Runtimes[0];

    internal AccountEnrollmentWorkflow Enrollment { get; }

    internal AccountSettingsService Settings { get; }

    public void Dispose()
    {
        Runtimes.Dispose();
        Store.Dispose();
    }
}

internal static class RemovalScenarioActions
{
    internal static async Task<AccountConfiguration> EnrollAsync(ClaudeCodeRemovalServices services)
    {
        var request = CreateEnrollmentRequest(services.Store.Directory);
        var result = await services.Enrollment.EnrollAsync(request, CancellationToken.None);
        Assert.True(result.IsSuccess);
        return (await services.Store.Store.LoadAsync(CancellationToken.None)).Configuration ??
            throw new InvalidOperationException("The test account was not persisted.");
    }

    internal static AccountEnrollmentRequest CreateEnrollmentRequest(string storeDirectory)
    {
        var configDirectory = Path.Combine(storeDirectory, "claude-config");
        Directory.CreateDirectory(configDirectory);
        return new AccountEnrollmentRequest(
            "Claude Code",
            consentGranted: true,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [ClaudeCodeProviderComposition.ConfigDirectoryKey] = configDirectory,
            });
    }

    internal static PassiveCapturePaths Paths(
        string captureRoot,
        AccountConfiguration configuration) =>
        ClaudeCodeCapturePaths.Create(
            captureRoot,
            Guid.ParseExact(
                configuration.ProviderSettings[ClaudeCodeProviderComposition.CaptureGenerationKey],
                "D"));
}

internal static class RemovalCaptureWriter
{
    internal static async Task WriteAsync(
        AccountConfiguration configuration,
        string captureRoot,
        TimeProvider timeProvider,
        string json)
    {
        var paths = RemovalScenarioActions.Paths(captureRoot, configuration);
        var context = Guid.ParseExact(
            configuration.ProviderSettings[ClaudeCodeProviderComposition.CaptureContextKey],
            "D");
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(json));
        await ClaudeCodeStatusLineForwarder.RunAsync(
            input,
            paths.Generation,
            context,
            new ClaudeCodeCaptureStore(captureRoot, timeProvider),
            CancellationToken.None);
    }
}
