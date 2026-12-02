using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.Core.Tests;

internal sealed class ClaudeCodeEnrollmentCleanupFixture : IDisposable
{
    internal ClaudeCodeEnrollmentCleanupServices Services { get; } = new();

    internal static AccountEnrollmentRequest EnrollmentRequest() =>
        new(
            "Claude Code",
            consentGranted: true,
            new Dictionary<string, string>(StringComparer.Ordinal));

    public void Dispose() => Services.Dispose();
}

internal sealed class ClaudeCodeEnrollmentCleanupServices : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    internal ClaudeCodeEnrollmentCleanupServices()
    {
        CaptureRoot = Path.Combine(Store.Directory, "capture");
        Composition = new ClaudeCodeProviderComposition(Time, CaptureRoot);
        Binding = new AccountBindingService(Keys, Time);
        Runtime = CreateRuntime();
        Faults = new ClaudeCodeLocalStateFaults(Composition, CaptureRoot);
        Workflow = CreateWorkflow();
        Settings = CreateSettings();
        Enrollment = CreateEnrollment();
    }

    internal AccountStoreTestSupport.TempStore Store { get; } = new();

    internal InMemoryAccountKeyStore Keys { get; } = new();

    internal ManualTimeProvider Time { get; } = new(Start);

    internal SemaphoreSlim Gate { get; } = new(1, 1);

    internal string CaptureRoot { get; }

    internal ClaudeCodeProviderComposition Composition { get; }

    internal AccountBindingService Binding { get; }

    internal AccountRuntime Runtime { get; private set; }

    internal ClaudeCodeLocalStateFaults Faults { get; }

    internal AccountBindingWorkflow Workflow { get; private set; }

    internal AccountSettingsService Settings { get; private set; }

    internal AccountEnrollmentWorkflow Enrollment { get; private set; }

    internal Task<AccountOperationResult> EnrollAsync() =>
        Enrollment.EnrollAsync(
            ClaudeCodeEnrollmentCleanupFixture.EnrollmentRequest(),
            CancellationToken.None);

    internal async Task<AccountConfiguration?> LoadConfigurationAsync() =>
        (await Store.Store.LoadAsync(CancellationToken.None)).Configuration;

    internal async Task RestartAsync()
    {
        Runtime.Dispose();
        Runtime = CreateRuntime();
        Workflow = CreateWorkflow();
        Settings = CreateSettings();
        Enrollment = CreateEnrollment();
        await Settings.LoadAsync(CancellationToken.None);
    }

    private AccountRuntime CreateRuntime() =>
        AccountRuntimeFactory.Create(
            Time,
            new QuotaRefreshPolicy(minimumManualRefreshAge: TimeSpan.Zero),
            Composition,
            static (_, _) => { });

    private AccountBindingWorkflow CreateWorkflow() =>
        new(
            Store.Store,
            Binding,
            Runtime,
            new AccountLocalState(Faults.RemoveAsync, Faults.CreateAsync));

    private AccountSettingsService CreateSettings() =>
        new(Store.Store, Runtime, Binding, Workflow, static _ => { }, Gate);

    private AccountEnrollmentWorkflow CreateEnrollment() =>
        new(Runtime, Workflow, Composition, Gate);

    public void Dispose()
    {
        Runtime.Dispose();
        Gate.Dispose();
        Store.Dispose();
    }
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
