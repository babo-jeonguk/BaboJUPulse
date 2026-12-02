using System.Text;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.Core.Tests;

internal sealed record ClaudeCodeSharedIntegrationResult(
    bool EnrollmentSucceeded,
    bool ConfigurationPersisted,
    bool WaitingBeforeData,
    bool ReadyAfterData,
    bool RestartPreservedValueAge,
    int WindowCount);

internal static class ClaudeCodeSharedIntegrationScenario
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    internal static async Task<ClaudeCodeSharedIntegrationResult> RunAsync()
    {
        using var fixture = new Fixture();
        var enrollment = await fixture.EnrollAsync();
        var configuration = await fixture.LoadConfigurationAsync();
        Assert.NotNull(configuration);
        var waiting = await fixture.Probe.WaitForStatusAsync(QuotaRefreshStatus.WaitingForData);
        var ready = await fixture.WriteDataAndRefreshAsync(configuration);
        var contentAge = ready.Observation?.ObservedAt;
        fixture.Time.Advance(TimeSpan.FromMinutes(5));
        var restarted = await fixture.RestartAndWaitAsync(configuration);
        return CreateResult(enrollment, configuration, waiting, ready, restarted, contentAge);
    }

    private static ClaudeCodeSharedIntegrationResult CreateResult(
        AccountOperationResult enrollment,
        AccountConfiguration configuration,
        QuotaAccountState waiting,
        QuotaAccountState ready,
        QuotaAccountState restarted,
        DateTimeOffset? contentAge) =>
        new(
            enrollment.IsSuccess,
            configuration.ProviderId == ClaudeCodeQuotaProvider.ClaudeCodeProviderId.Value,
            waiting.Status == QuotaRefreshStatus.WaitingForData,
            ready.Status == QuotaRefreshStatus.Ready,
            restarted.Observation?.ObservedAt == contentAge,
            ready.Observation?.Windows.Count ?? 0);

    private sealed class Fixture : IDisposable
    {
        private readonly AccountStoreTestSupport.TempStore _store = new();
        private readonly InMemoryAccountKeyStore _keys = new();
        private readonly SemaphoreSlim _gate = new(1, 1);
        private readonly ClaudeCodeProviderComposition _composition;
        private readonly AccountBindingService _binding;
        private readonly ClaudeCodeCaptureStore _captureStore;
        private AccountRuntime _runtime;
        private AccountEnrollmentWorkflow _enrollment;

        internal Fixture()
        {
            Time = new ManualTimeProvider(Start);
            var captureRoot = Path.Combine(_store.Directory, "capture");
            _composition = new ClaudeCodeProviderComposition(Time, captureRoot);
            _captureStore = new ClaudeCodeCaptureStore(captureRoot, Time);
            _binding = new AccountBindingService(_keys, Time);
            Probe = new Probe();
            (_runtime, _enrollment) = SharedRuntimeFactory.Create(
                Time,
                _composition,
                _store.Store,
                _binding,
                _gate,
                Probe);
        }

        internal ManualTimeProvider Time { get; }

        internal Probe Probe { get; }

        internal Task<AccountOperationResult> EnrollAsync() =>
            _enrollment.EnrollAsync(SharedEnrollmentRequest.Create(), CancellationToken.None);

        internal async Task<AccountConfiguration?> LoadConfigurationAsync() =>
            (await _store.Store.LoadAsync(CancellationToken.None)).Configuration;

        internal async Task<QuotaAccountState> WriteDataAndRefreshAsync(
            AccountConfiguration configuration)
        {
            await SharedCaptureWriter.WriteAsync(configuration, _captureStore);
            Assert.True(_runtime.TryRequestRefresh(QuotaRefreshTrigger.Manual));
            return await Probe.WaitForStatusAsync(QuotaRefreshStatus.Ready);
        }

        internal async Task<QuotaAccountState> RestartAndWaitAsync(
            AccountConfiguration configuration)
        {
            await RestartAsync(configuration);
            return await Probe.WaitForStatusAsync(QuotaRefreshStatus.Ready);
        }

        private async Task RestartAsync(AccountConfiguration configuration)
        {
            _runtime.Dispose();
            (_runtime, _enrollment) = SharedRuntimeFactory.Create(
                Time,
                _composition,
                _store.Store,
                _binding,
                _gate,
                Probe);
            _runtime.SetLocalAccount(configuration);
            var key = _binding.ReadKey(configuration) ??
                throw new InvalidOperationException("The binding key is missing.");
            Assert.Equal(
                QuotaActivationOutcome.Activated,
                await _runtime.ActivateAsync(configuration, key, CancellationToken.None));
        }

        public void Dispose()
        {
            _runtime.Dispose();
            _gate.Dispose();
            _store.Dispose();
        }
    }

    private static class SharedEnrollmentRequest
    {
        internal static AccountEnrollmentRequest Create() =>
            new(
                "Claude Code",
                consentGranted: true,
                new Dictionary<string, string>(StringComparer.Ordinal));
    }

    private static class SharedCaptureWriter
    {
        internal static async Task WriteAsync(
            AccountConfiguration configuration,
            ClaudeCodeCaptureStore captureStore)
        {
            using var input = new MemoryStream(Encoding.UTF8.GetBytes("""
                {"session_id":"shared-session","version":"2.1.312","rate_limits":{
                  "five_hour":{"used_percentage":25,"resets_at":1893456000},
                  "seven_day":{"used_percentage":0}
                }}
                """));
            var generation = Guid.ParseExact(
                configuration.ProviderSettings[ClaudeCodeProviderComposition.CaptureGenerationKey],
                "D");
            var context = Guid.ParseExact(
                configuration.ProviderSettings[ClaudeCodeProviderComposition.CaptureContextKey],
                "D");
            await ClaudeCodeStatusLineForwarder.RunAsync(
                input,
                generation,
                context,
                captureStore,
                CancellationToken.None);
        }
    }

    private static class SharedRuntimeFactory
    {
        internal static (AccountRuntime Runtime, AccountEnrollmentWorkflow Enrollment) Create(
            TimeProvider time,
            ClaudeCodeProviderComposition composition,
            LocalAccountStore store,
            AccountBindingService binding,
            SemaphoreSlim gate,
            Probe probe)
        {
            var runtime = CreateRuntime(time, composition, probe);
            return (runtime, CreateEnrollment(runtime, composition, store, binding, gate));
        }

        private static AccountRuntime CreateRuntime(
            TimeProvider time,
            ClaudeCodeProviderComposition composition,
            Probe probe) =>
            AccountRuntimeFactory.Create(
                time,
                new QuotaRefreshPolicy(minimumManualRefreshAge: TimeSpan.Zero),
                composition,
                probe.Publish);

        private static AccountEnrollmentWorkflow CreateEnrollment(
            AccountRuntime runtime,
            ClaudeCodeProviderComposition composition,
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

    internal sealed class Probe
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
}
