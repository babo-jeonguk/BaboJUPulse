using System.Text;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.Antigravity;

namespace BaboJUPulse.Core.Tests;

internal sealed class AntigravityCompositionFixture : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly AccountStoreTestSupport.TempStore _store = new();
    private readonly InMemoryAccountKeyStore _keys = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly AccountBindingService _binding;
    private AccountRuntime _runtime;
    private AccountEnrollmentWorkflow _enrollment;

    internal AntigravityCompositionFixture()
    {
        Time = new ManualTimeProvider(Start);
        CaptureRoot = Path.Combine(_store.Directory, "capture");
        Composition = new AntigravityProviderComposition(Time, CaptureRoot);
        CaptureStore = new AntigravityCaptureStore(CaptureRoot, Time);
        _binding = new AccountBindingService(_keys, Time);
        Probe = new AntigravityStateProbe();
        (_runtime, _enrollment) = CreateServices();
    }

    internal ManualTimeProvider Time { get; }

    internal string CaptureRoot { get; }

    internal AntigravityProviderComposition Composition { get; }

    internal AntigravityCaptureStore CaptureStore { get; }

    internal AntigravityStateProbe Probe { get; }

    internal Task<AccountOperationResult> EnrollAsync() =>
        _enrollment.EnrollAsync(AntigravityTestEnrollmentRequests.Create(), CancellationToken.None);

    internal async Task<AccountConfiguration?> LoadConfigurationAsync() =>
        (await _store.Store.LoadAsync(CancellationToken.None)).Configuration;

    internal string ConfigurationPath => _store.Store.FilePath;

    internal bool RequestManualRefresh() =>
        _runtime.TryRequestRefresh(QuotaRefreshTrigger.Manual);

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
        _runtime.Dispose();
        Probe.Clear();
        (_runtime, _enrollment) = CreateServices();
        _runtime.SetLocalAccount(configuration);
        var key = _binding.ReadKey(configuration) ??
            throw new InvalidOperationException("The binding key is missing.");
        Assert.Equal(
            QuotaActivationOutcome.Activated,
            await _runtime.ActivateAsync(configuration, key, CancellationToken.None));
        return await Probe.WaitForStatusAsync(QuotaRefreshStatus.Ready);
    }

    internal Task WriteAsync(AccountConfiguration configuration) =>
        WritePayloadAsync(configuration, """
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
            """);

    internal async Task WritePayloadAsync(
        AccountConfiguration configuration,
        string json)
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(json));
        await AntigravitySharedCaptureWriter.WriteAsync(
            input,
            configuration,
            CaptureStore);
    }

    public void Dispose()
    {
        _runtime.Dispose();
        _gate.Dispose();
        _store.Dispose();
    }

    private (AccountRuntime Runtime, AccountEnrollmentWorkflow Enrollment) CreateServices() =>
        AntigravitySharedRuntimeFactory.Create(
            Time,
            Composition,
            _store.Store,
            _binding,
            _gate,
            Probe);
}

internal static class AntigravitySharedCaptureWriter
{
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
    internal static (AccountRuntime Runtime, AccountEnrollmentWorkflow Enrollment) Create(
        TimeProvider time,
        AntigravityProviderComposition composition,
        LocalAccountStore store,
        AccountBindingService binding,
        SemaphoreSlim gate,
        AntigravityStateProbe probe)
    {
        var runtime = CreateRuntime(time, composition, probe);
        return (runtime, CreateEnrollment(runtime, composition, store, binding, gate));
    }

    private static AccountRuntime CreateRuntime(
        TimeProvider time,
        AntigravityProviderComposition composition,
        AntigravityStateProbe probe) =>
        AccountRuntimeFactory.Create(
            time,
            new QuotaRefreshPolicy(minimumManualRefreshAge: TimeSpan.Zero),
            composition,
            probe.Publish);

    private static AccountEnrollmentWorkflow CreateEnrollment(
        AccountRuntime runtime,
        AntigravityProviderComposition composition,
        LocalAccountStore store,
        AccountBindingService binding,
        SemaphoreSlim gate) =>
        new(
            runtime,
            new AccountBindingWorkflow(
                store,
                binding,
                runtime,
                new AccountLocalState(
                    (_, settings, _) =>
                        composition.RemoveLocalStateAsync(settings, CancellationToken.None),
                    (_, settings, cancellationToken) =>
                        composition.CreateLocalStateAsync(settings, cancellationToken))),
            composition,
            gate);
}

internal sealed class AntigravityStateProbe
{
    private readonly object _gate = new();
    private readonly List<QuotaAccountState> _states = [];

    internal void Publish(QuotaAccountState? state, bool enabled)
    {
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
