using BaboJUPulse.Core.Providers.ClaudeCode;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

/// <summary>A saved account collection that more than one app run can open in turn.</summary>
internal sealed class ClaudeCodeAccountFixture : IDisposable
{
    private readonly AccountStoreTestSupport.TempStore _store = new();
    private readonly InMemoryAccountKeyStore _keys = new();

    internal List<string> Messages { get; } = [];

    private string CaptureRoot => Path.Combine(_store.Directory, "capture");

    internal ClaudeCodeAccountApp StartApp() =>
        ClaudeCodeAccountApp.Start(
            _store.Store,
            new AccountBindingService(_keys, TimeProvider.System),
            new ClaudeCodeProviderComposition(
                TimeProvider.System,
                static () => ClaudeCodeTestChild.ExecutablePath,
                CaptureRoot),
            Messages.Add);

    internal async Task<IReadOnlyList<QuotaAccountId>> SavedAccountsAsync() =>
        (await _store.Store.LoadAsync(CancellationToken.None)).Accounts
            .Select(account => new QuotaAccountId(account.AccountId))
            .ToArray();

    internal async Task<(QuotaAccountId Account, string CaptureDirectory)> SaveLegacyAsync(string folder)
    {
        var capture = new ClaudeCodeLegacyCapture(CaptureRoot);
        capture.Write();
        var settings = capture.Settings;
        settings[ClaudeCodeProviderComposition.ConfigDirectoryKey] = folder;
        var configuration = ClaudeCodeLegacyCapture.Configuration(settings);
        await _store.Store.AddAsync(configuration, CancellationToken.None);
        return (new QuotaAccountId(configuration.AccountId), capture.Paths.GenerationDirectory);
    }

    public void Dispose() => _store.Dispose();
}

/// <summary>One app run: the account services around the real Claude Code composition.</summary>
internal sealed class ClaudeCodeAccountApp : IDisposable
{
    private readonly ClaudeCodeStateLog _states;
    private readonly AccountRuntimeSet _runtimes;
    private readonly AccountEnrollmentWorkflow _enrollment;
    private readonly AccountSettingsService _settings;

    private ClaudeCodeAccountApp(
        ClaudeCodeStateLog states,
        AccountRuntimeSet runtimes,
        AccountEnrollmentWorkflow enrollment,
        AccountSettingsService settings)
    {
        _states = states;
        _runtimes = runtimes;
        _enrollment = enrollment;
        _settings = settings;
    }

    internal static ClaudeCodeAccountApp Start(
        LocalAccountStore store,
        AccountBindingService binding,
        ClaudeCodeProviderComposition composition,
        Action<string> showMessage)
    {
        var states = new ClaudeCodeStateLog();
        var resolver = new QuotaProviderCompositionResolver([composition]);
        var runtimes = ClaudeCodeAccountWorkflows.CreateRuntimes(resolver, states);
        var workflow = ClaudeCodeAccountWorkflows.CreateWorkflow(store, binding, composition, runtimes);
        return new ClaudeCodeAccountApp(
            states,
            runtimes,
            ClaudeCodeAccountWorkflows.CreateEnrollment(runtimes, workflow, composition),
            new AccountSettingsService(store, runtimes, binding, workflow, showMessage, resolver));
    }

    internal async Task<IReadOnlyList<QuotaAccountId>> LoadAsync() =>
        (await _settings.LoadAsync(CancellationToken.None)).Accounts
            .Select(account => new QuotaAccountId(account.AccountId))
            .ToArray();

    /// <summary>Adds the folder and returns the failure, or null after a success.</summary>
    internal async Task<QuotaFailureKind?> AddAsync(string folder)
    {
        var result = await _enrollment.EnrollAsync(
            new AccountEnrollmentRequest(
                "Claude Code",
                consentGranted: true,
                ClaudeCodeProviderFixture.Settings(folder)),
            CancellationToken.None);
        Assert.Equal(result.IsSuccess, result.Failure is null);
        return result.Failure?.Kind;
    }

    internal async Task<bool> RemoveAsync(QuotaAccountId account) =>
        (await _settings.RemoveAsync(account, CancellationToken.None)).IsSuccess;

    internal Task WaitForAsync(QuotaAccountId account, QuotaRefreshStatus status) =>
        _states.WaitForAsync(account, status);

    public void Dispose() => _runtimes.Dispose();
}

internal static class ClaudeCodeAccountWorkflows
{
    internal static AccountRuntimeSet CreateRuntimes(
        QuotaProviderCompositionResolver resolver,
        ClaudeCodeStateLog states) =>
        new(TimeProvider.System, QuotaRefreshPolicy.Default, resolver, states.Publish);

    internal static AccountBindingWorkflow CreateWorkflow(
        LocalAccountStore store,
        AccountBindingService binding,
        ClaudeCodeProviderComposition composition,
        AccountRuntimeSet runtimes) =>
        new(
            store,
            binding,
            runtimes,
            new AccountLocalState(
                (_, settings, token) => composition.RemoveLocalStateAsync(settings, token)));

    internal static AccountEnrollmentWorkflow CreateEnrollment(
        AccountRuntimeSet runtimes,
        AccountBindingWorkflow workflow,
        ClaudeCodeProviderComposition composition) =>
        new(
            runtimes,
            workflow,
            composition,
            runtimes.OperationLimiter,
            TestProviders.Reservations());
}

/// <summary>The latest published state of each account.</summary>
internal sealed class ClaudeCodeStateLog
{
    private readonly object _gate = new();
    private readonly Dictionary<QuotaAccountId, QuotaRefreshStatus> _states = [];

    internal void Publish(QuotaAccountId account, QuotaAccountState? state, bool isEnabled)
    {
        _ = isEnabled;
        if (state is null)
        {
            return;
        }

        lock (_gate)
        {
            _states[account] = state.Status;
        }
    }

    internal async Task WaitForAsync(QuotaAccountId account, QuotaRefreshStatus status)
    {
        for (var attempt = 0; attempt < 1000; attempt++)
        {
            lock (_gate)
            {
                if (_states.TryGetValue(account, out var current) && current == status)
                {
                    return;
                }
            }

            await Task.Delay(10);
        }

        throw new TimeoutException($"The quota state did not become {status}.");
    }
}
