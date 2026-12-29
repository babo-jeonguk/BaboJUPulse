using BaboJUPulse.Core.Providers.Codex;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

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
        private readonly TaskCompletionSource<QuotaAccountState> _ready =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly AccountRuntimeSet _runtimes;

        internal CodexSharedFixture()
        {
            (_runtimes, _binding, Enrollment) = CreateComponents(Keys, Store.Store, Publish);
        }

        private static (
            AccountRuntimeSet Runtimes,
            AccountBindingService Binding,
            AccountEnrollmentWorkflow Enrollment) CreateComponents(
            InMemoryAccountKeyStore keys,
            LocalAccountStore store,
            Action<QuotaAccountId, QuotaAccountState?, bool> publish)
        {
            var composition = new CodexProviderComposition(TimeProvider.System);
            var binding = new AccountBindingService(keys, TimeProvider.System);
            var runtimes = new AccountRuntimeSet(
                TimeProvider.System,
                QuotaRefreshPolicy.Default,
                new QuotaProviderCompositionResolver([composition]),
                publish);
            return (runtimes, binding, CreateEnrollment(store, binding, runtimes, composition));
        }

        private static AccountEnrollmentWorkflow CreateEnrollment(
            LocalAccountStore store,
            AccountBindingService binding,
            AccountRuntimeSet runtimes,
            CodexProviderComposition composition)
        {
            var bindingWorkflow = new AccountBindingWorkflow(store, binding, runtimes);
            return new AccountEnrollmentWorkflow(
                runtimes,
                bindingWorkflow,
                composition,
                runtimes.OperationLimiter,
                TestProviders.Reservations());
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

        private void Publish(QuotaAccountId accountId, QuotaAccountState? state, bool enabled)
        {
            _ = accountId;
            _ = enabled;
            if (state?.Status == QuotaRefreshStatus.Ready)
            {
                _ready.TrySetResult(state);
            }
        }

        public void Dispose()
        {
            _runtimes.Dispose();
            Store.Dispose();
            Home.Dispose();
        }
    }
}
