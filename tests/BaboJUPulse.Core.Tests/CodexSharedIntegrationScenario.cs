using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.Codex;

namespace BaboJUPulse.Core.Tests;

internal sealed record CodexSharedIntegrationResult(
    bool EnrollmentSucceeded,
    bool ConfigurationPersisted,
    int ProtectedEntryCount,
    int WindowCount,
    int? BankedResetCount);

internal static class CodexSharedIntegrationScenario
{
    internal static async Task<CodexSharedIntegrationResult> RunAsync()
    {
        using var fixture = new CodexSharedFixture();
        var enrollment = await fixture.EnrollAsync();
        var configuration = await fixture.LoadConfigurationAsync();
        var state = await fixture.WaitForReadyAsync();
        return new CodexSharedIntegrationResult(
            enrollment.IsSuccess,
            configuration is not null,
            fixture.Keys.Count,
            state.Observation?.Windows.Count ?? 0,
            state.Observation?.BankedResets?.AvailableCount);
    }

    private sealed class CodexSharedFixture : IDisposable
    {
        private readonly AccountBindingService _binding;
        private readonly SemaphoreSlim _gate = new(1, 1);
        private readonly TaskCompletionSource<QuotaAccountState> _ready =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly AccountRuntime _runtime;

        internal CodexSharedFixture()
        {
            var composition = new CodexProviderComposition(TimeProvider.System);
            _binding = new AccountBindingService(Keys, TimeProvider.System);
            _runtime = AccountRuntimeFactory.Create(
                TimeProvider.System,
                QuotaRefreshPolicy.Default,
                composition,
                Publish);
            var bindingWorkflow = new AccountBindingWorkflow(Store.Store, _binding, _runtime);
            Enrollment = new AccountEnrollmentWorkflow(
                _runtime,
                bindingWorkflow,
                composition,
                _gate);
        }

        internal TempCodexHome Home { get; } = new("shared");

        internal AccountStoreTestSupport.TempStore Store { get; } = new();

        internal InMemoryAccountKeyStore Keys { get; } = new();

        internal AccountEnrollmentWorkflow Enrollment { get; }

        internal Task<AccountOperationResult> EnrollAsync() =>
            Enrollment.EnrollAsync(
                CodexTestSupport.CreateRequest(Home, consentGranted: true),
                CancellationToken.None);

        internal async Task<AccountConfiguration?> LoadConfigurationAsync() =>
            (await Store.Store.LoadAsync(CancellationToken.None)).Configuration;

        internal Task<QuotaAccountState> WaitForReadyAsync() =>
            _ready.Task.WaitAsync(TimeSpan.FromSeconds(20));

        private void Publish(QuotaAccountState? state, bool enabled)
        {
            _ = enabled;
            if (state?.Status == QuotaRefreshStatus.Ready)
            {
                _ready.TrySetResult(state);
            }
        }

        public void Dispose()
        {
            _runtime.Dispose();
            _gate.Dispose();
            Store.Dispose();
            Home.Dispose();
        }
    }
}
