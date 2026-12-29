using System.Text;
using BaboJUPulse.Core.Providers.Antigravity;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

internal sealed class AntigravityCompositionFixture : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly AccountStoreTestSupport.TempStore _store = new();
    private readonly InMemoryAccountKeyStore _keys = new();
    private readonly AccountBindingService _binding;
    private AccountRuntimeSet _runtimes;
    private AccountEnrollmentWorkflow _enrollment;

    internal AntigravityCompositionFixture()
    {
        Time = new ManualTimeProvider(Start);
        CaptureRoot = Path.Combine(_store.Directory, "capture");
        Composition = new AntigravityProviderComposition(Time, CaptureRoot);
        _binding = new AccountBindingService(_keys, Time);
        Probe = new AntigravityStateProbe();
        (_runtimes, _enrollment) = CreateServices();
    }

    internal ManualTimeProvider Time { get; }

    internal string CaptureRoot { get; }

    internal AntigravityProviderComposition Composition { get; }

    internal AntigravityStateProbe Probe { get; }

    internal Task<AccountOperationResult> EnrollAsync() =>
        _enrollment.EnrollAsync(AntigravityTestEnrollmentRequests.Create(), CancellationToken.None);

    internal async Task<AccountConfiguration?> LoadConfigurationAsync() =>
        (await _store.Store.LoadAsync(CancellationToken.None)).Configuration;

    internal string ConfigurationPath => _store.Store.FilePath;

    internal bool RequestManualRefresh() =>
        _runtimes.Runtimes[0].TryRequestRefresh(QuotaRefreshTrigger.Manual);

    internal async Task<QuotaAccountState> WriteDataAndRefreshAsync(
        AccountConfiguration configuration)
    {
        await WriteAsync(configuration);
        Assert.True(RequestManualRefresh());
        return await Probe.WaitForStatusAsync(QuotaRefreshStatus.Ready);
    }

    internal async Task<QuotaAccountState> RestartAndWaitAsync(
        AccountConfiguration configuration)
    {
        _runtimes.Dispose();
        Probe.Clear();
        (_runtimes, _enrollment) = CreateServices();
        var runtime = _runtimes.GetOrCreate(configuration);
        runtime.SetLocalAccount(configuration);
        var key = _binding.ReadKey(configuration) ??
            throw new InvalidOperationException("The binding key is missing.");
        Assert.Equal(
            QuotaActivationOutcome.Activated,
            await runtime.ActivateAsync(configuration, key, CancellationToken.None));
        return await Probe.WaitForStatusAsync(QuotaRefreshStatus.Ready);
    }

    internal Task WriteAsync(AccountConfiguration configuration) =>
        AntigravitySharedCaptureWriter.WritePayloadAsync(
            configuration,
            """
            {
              "email": "developer@example.com",
              "plan_tier": "Pro",
              "version": "1.4.5",
              "conversation_id": "shared-conversation",
              "quota": {
                "gemini-weekly": { "remaining_fraction": 0.75, "reset_time": "2026-07-06T07:50:32Z" },
                "custom-zero": { "remaining_fraction": 0 }
              }
            }
            """,
            CaptureRoot,
            Time);

    internal Task WritePayloadAsync(
        AccountConfiguration configuration,
        string json) =>
        AntigravitySharedCaptureWriter.WritePayloadAsync(configuration, json, CaptureRoot, Time);

    public void Dispose()
    {
        _runtimes.Dispose();
        _store.Dispose();
    }

    private (AccountRuntimeSet Runtimes, AccountEnrollmentWorkflow Enrollment) CreateServices() =>
        AntigravitySharedRuntimeFactory.Create(
            Time,
            Composition,
            _store.Store,
            _binding,
            Probe);
}

internal static class AntigravitySharedCaptureWriter
{
    internal static async Task WritePayloadAsync(
        AccountConfiguration configuration,
        string json,
        AntigravityCaptureStore captureStore)
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(json));
        await WriteAsync(input, configuration, captureStore).ConfigureAwait(false);
    }

    internal static async Task WritePayloadAsync(
        AccountConfiguration configuration,
        string json,
        string captureRoot,
        TimeProvider time)
    {
        var store = new AntigravityCaptureStore(captureRoot, time);
        await WritePayloadAsync(configuration, json, store).ConfigureAwait(false);
    }

    internal static Task WriteAsync(
        Stream input,
        AccountConfiguration configuration,
        AntigravityCaptureStore captureStore) =>
        AntigravityStatusLineForwarder.RunAsync(
            input,
            Guid.ParseExact(
                configuration.ProviderSettings[AntigravityProviderComposition.CaptureGenerationKey],
                "D"),
            Guid.ParseExact(
                configuration.ProviderSettings[AntigravityProviderComposition.CaptureContextKey],
                "D"),
            captureStore,
            CancellationToken.None);
}

internal static class AntigravitySharedRuntimeFactory
{
    internal static (AccountRuntimeSet Runtimes, AccountEnrollmentWorkflow Enrollment) Create(
        TimeProvider time,
        AntigravityProviderComposition composition,
        LocalAccountStore store,
        AccountBindingService binding,
        AntigravityStateProbe probe)
    {
        var runtimes = CreateRuntimes(time, composition, probe);
        return (runtimes, CreateEnrollment(runtimes, composition, store, binding));
    }

    private static AccountRuntimeSet CreateRuntimes(
        TimeProvider time,
        AntigravityProviderComposition composition,
        AntigravityStateProbe probe) =>
        new(
            time,
            new QuotaRefreshPolicy(minimumManualRefreshAge: TimeSpan.Zero),
            new QuotaProviderCompositionResolver([composition]),
            probe.Publish);

    private static AccountEnrollmentWorkflow CreateEnrollment(
        AccountRuntimeSet runtimes,
        AntigravityProviderComposition composition,
        LocalAccountStore store,
        AccountBindingService binding) =>
        new(
            runtimes,
            new AccountBindingWorkflow(
                store,
                binding,
                runtimes,
                new AccountLocalState(
                    (_, settings, _) =>
                        composition.RemoveLocalStateAsync(settings, CancellationToken.None),
                    (_, settings, cancellationToken) =>
                        composition.CreateLocalStateAsync(settings, cancellationToken))),
            composition,
            runtimes.OperationLimiter,
            TestProviders.Reservations());
}

internal sealed class AntigravityStateProbe
{
    private readonly object _gate = new();
    private readonly List<QuotaAccountState> _states = [];

    internal void Publish(QuotaAccountId accountId, QuotaAccountState? state, bool enabled)
    {
        _ = accountId;
        _ = enabled;
        if (state is null)
        {
            return;
        }

        lock (_gate)
        {
            _states.Add(state);
        }
    }

    internal void Clear()
    {
        lock (_gate)
        {
            _states.Clear();
        }
    }

    internal async Task<QuotaAccountState> WaitForStatusAsync(QuotaRefreshStatus status)
    {
        for (var attempt = 0; attempt < 500; attempt++)
        {
            lock (_gate)
            {
                var match = _states.LastOrDefault(state => state.Status == status);
                if (match is not null)
                {
                    return match;
                }
            }

            await Task.Delay(10).ConfigureAwait(false);
        }

        throw new TimeoutException($"The quota state did not become {status}.");
    }
}

internal static class AntigravityTestEnrollmentRequests
{
    internal static AccountEnrollmentRequest Create(
        string email = "developer@example.com",
        bool consent = true,
        IReadOnlyDictionary<string, string>? settings = null) =>
        new(
            "Antigravity",
            consent,
            settings ?? new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [AntigravityProviderComposition.IntendedEmailKey] = email,
            });
}
