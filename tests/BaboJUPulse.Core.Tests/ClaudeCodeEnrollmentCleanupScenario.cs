using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.Core.Tests;

internal sealed class ClaudeCodeEnrollmentCleanupFixture : IDisposable
{
    internal ClaudeCodeEnrollmentCleanupServices Services { get; } = new();

    internal static AccountEnrollmentRequest EnrollmentRequest(string storeDirectory)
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

    public void Dispose() => Services.Dispose();
}

internal sealed class ClaudeCodeEnrollmentCleanupServices : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    internal ClaudeCodeEnrollmentCleanupServices()
    {
        CaptureRoot = Path.Combine(Store.Directory, "capture");
        Composition = new ClaudeCodeProviderComposition(Time, CaptureRoot);
        Faults = new ClaudeCodeLocalStateFaults(Composition, CaptureRoot);
        var components = ClaudeCodeEnrollmentCleanupFactory.Create(
            Time,
            Store.Store,
            Keys,
            Composition,
            Faults);
        Runtimes = components.Runtimes;
        Settings = components.Settings;
        Enrollment = components.Enrollment;
    }

    internal AccountRuntimeSet Runtimes { get; private set; }

    internal AccountStoreTestSupport.TempStore Store { get; } = new();

    internal InMemoryAccountKeyStore Keys { get; } = new();

    internal ManualTimeProvider Time { get; } = new(Start);

    internal string CaptureRoot { get; }

    internal ClaudeCodeProviderComposition Composition { get; }

    internal AccountRuntime Runtime => Runtimes.Runtimes[0];

    internal ClaudeCodeLocalStateFaults Faults { get; }

    internal AccountSettingsService Settings { get; private set; }

    internal AccountEnrollmentWorkflow Enrollment { get; private set; }

    internal Task<AccountOperationResult> EnrollAsync() =>
        Enrollment.EnrollAsync(
            ClaudeCodeEnrollmentCleanupFixture.EnrollmentRequest(Store.Directory),
            CancellationToken.None);

    internal async Task<AccountConfiguration?> LoadConfigurationAsync() =>
        (await Store.Store.LoadAsync(CancellationToken.None)).Configuration;

    internal async Task RestartAsync()
    {
        Runtimes.Dispose();
        var components = ClaudeCodeEnrollmentCleanupFactory.Create(
            Time,
            Store.Store,
            Keys,
            Composition,
            Faults);
        Runtimes = components.Runtimes;
        Settings = components.Settings;
        Enrollment = components.Enrollment;
        await Settings.LoadAsync(CancellationToken.None);
    }

    public void Dispose()
    {
        Runtimes.Dispose();
        Store.Dispose();
    }
}

internal sealed record ClaudeCodeEnrollmentCleanupComponents(
    AccountRuntimeSet Runtimes,
    AccountSettingsService Settings,
    AccountEnrollmentWorkflow Enrollment);

internal static class ClaudeCodeEnrollmentCleanupFactory
{
    internal static ClaudeCodeEnrollmentCleanupComponents Create(
        TimeProvider time,
        LocalAccountStore store,
        InMemoryAccountKeyStore keys,
        ClaudeCodeProviderComposition composition,
        ClaudeCodeLocalStateFaults faults)
    {
        var binding = new AccountBindingService(keys, time);
        AccountRuntimeSet? runtimes = CreateRuntimes(time, composition);
        try
        {
            var workflow = CreateWorkflow(store, binding, runtimes, faults);
            var settings = new AccountSettingsService(store, runtimes, binding, workflow, static _ => { });
            var enrollment = CreateEnrollment(runtimes, workflow, composition);
            var components = new ClaudeCodeEnrollmentCleanupComponents(runtimes, settings, enrollment);
            runtimes = null;
            return components;
        }
        finally
        {
            runtimes?.Dispose();
        }
    }

    private static AccountRuntimeSet CreateRuntimes(
        TimeProvider time,
        ClaudeCodeProviderComposition composition) =>
        new(
            time,
            new QuotaRefreshPolicy(minimumManualRefreshAge: TimeSpan.Zero),
            new QuotaProviderCompositionResolver([composition]),
            static (_, _, _) => { });

    private static AccountBindingWorkflow CreateWorkflow(
        LocalAccountStore store,
        AccountBindingService binding,
        AccountRuntimeSet runtimes,
        ClaudeCodeLocalStateFaults faults) =>
        new(
            store,
            binding,
            runtimes,
            new AccountLocalState(faults.RemoveAsync, faults.CreateAsync));

    private static AccountEnrollmentWorkflow CreateEnrollment(
        AccountRuntimeSet runtimes,
        AccountBindingWorkflow workflow,
        ClaudeCodeProviderComposition composition) =>
        new(
            runtimes,
            workflow,
            composition,
            runtimes.OperationLimiter,
            new AccountEnrollmentReservations());
}

internal sealed class ClaudeCodeLocalStateFaults
{
    private readonly ClaudeCodeProviderComposition _composition;
    private readonly string _captureRoot;

    internal ClaudeCodeLocalStateFaults(
        ClaudeCodeProviderComposition composition,
        string captureRoot)
    {
        ArgumentNullException.ThrowIfNull(composition);
        ArgumentException.ThrowIfNullOrWhiteSpace(captureRoot);
        _composition = composition;
        _captureRoot = captureRoot;
    }

    internal bool FailCleanup { get; set; }

    internal bool FailCreationAfterCreating { get; set; }

    internal bool CancelCreationAfterCreating { get; set; }

    internal bool CreateDirectoryOnly { get; set; }

    internal async Task<bool> CreateAsync(
        ProviderId providerId,
        IReadOnlyDictionary<string, string> settings,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(providerId.Value, _composition.ProviderId.Value, StringComparison.Ordinal))
        {
            return true;
        }

        if (CreateDirectoryOnly)
        {
            var generation = Guid.ParseExact(
                settings[ClaudeCodeProviderComposition.CaptureGenerationKey],
                "D");
            var paths = ClaudeCodeCapturePaths.Create(_captureRoot, generation);
            Directory.CreateDirectory(paths.GenerationDirectory);
            return false;
        }

        if (!await _composition.CreateLocalStateAsync(settings, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        if (CancelCreationAfterCreating)
        {
            throw new OperationCanceledException("The test canceled local state creation.");
        }

        return !FailCreationAfterCreating;
    }

    internal Task<bool> RemoveAsync(
        ProviderId providerId,
        IReadOnlyDictionary<string, string> settings,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(providerId.Value, _composition.ProviderId.Value, StringComparison.Ordinal))
        {
            return Task.FromResult(true);
        }

        return FailCleanup
            ? Task.FromResult(false)
            : _composition.RemoveLocalStateAsync(settings, cancellationToken);
    }
}

internal static class ClaudeCodeEnrollmentCleanupFiles
{
    internal static void BreakConfigurationStore(LocalAccountStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        Directory.CreateDirectory(store.FilePath);
    }

    internal static void RepairConfigurationStore(LocalAccountStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        if (Directory.Exists(store.FilePath))
        {
            Directory.Delete(store.FilePath);
        }
    }

    internal static int GenerationDirectoryCount(string captureRoot) =>
        Directory.Exists(captureRoot)
            ? Directory.EnumerateDirectories(captureRoot).Count()
            : 0;

    internal static bool MarkerExists(
        string captureRoot,
        AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var paths = ClaudeCodeCapturePaths.Create(
            captureRoot,
            Guid.ParseExact(
                configuration.ProviderSettings[ClaudeCodeProviderComposition.CaptureGenerationKey],
                "D"));
        return File.Exists(paths.MarkerPath);
    }
}
