using System.Text;
using BaboJUPulse.Core.Providers.OpenCodeGo;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

internal sealed record OpenCodeGoSharedEnrollmentResult(
    bool EnrollmentSucceeded,
    bool HasProviderSecretReference,
    int ProtectedEntryCount,
    bool SecretAbsentFromJson,
    string? WindowKey,
    decimal? WindowValue);

internal sealed record OpenCodeGoSecretFailureResult(
    QuotaRefreshStatus? Status,
    int HandlerCallsAfterFailure);

internal sealed record OpenCodeGoActiveCredentialResult(
    QuotaRefreshStatus? Status,
    int HandlerCallsAfterMutation);

internal static class OpenCodeGoSharedIntegrationScenario
{
    private static readonly byte[] Key =
        Encoding.UTF8.GetBytes("oc_sk_shared_integration_0123456789");

    internal static async Task<OpenCodeGoSharedEnrollmentResult> RunEnrollmentAsync()
    {
        using var fixture = new SharedFixture(secretReader: null);
        var enrollment = await fixture.EnrollAsync();
        var configuration = await fixture.LoadConfigurationAsync();
        var state = await fixture.Probe.WaitForReadyAsync();
        var json = await File.ReadAllTextAsync(fixture.Store.Store.FilePath);
        return CreateResult(enrollment, configuration, state, json, fixture.Keys.Count);
    }

    internal static async Task<OpenCodeGoSecretFailureResult> RunMissingSecretAsync() =>
        await RunSecretFailureAsync(secretReader: _ => null);

    internal static async Task<OpenCodeGoSecretFailureResult> RunChangedSecretAsync() =>
        await RunSecretFailureAsync(_ => Encoding.UTF8.GetBytes("oc_sk_changed_integration_0123456789"));

    internal static async Task<OpenCodeGoActiveCredentialResult> RunDeletedSecretWhileActiveAsync() =>
        await RunActiveCredentialChangeAsync(delete: true);

    internal static async Task<OpenCodeGoActiveCredentialResult> RunReplacedSecretWhileActiveAsync() =>
        await RunActiveCredentialChangeAsync(delete: false);

    private static async Task<OpenCodeGoActiveCredentialResult> RunActiveCredentialChangeAsync(
        bool delete)
    {
        using var fixture = new SharedFixture(secretReader: null, policy: ActivePolicy());
        Assert.True((await fixture.EnrollAsync()).IsSuccess);
        var configuration = await fixture.LoadConfigurationAsync();
        Assert.NotNull(configuration);
        _ = await fixture.Probe.WaitForReadyAsync();
        var callsBefore = fixture.HandlerCalls;
        var target = AccountKeyTarget.CreateProviderSecret(
            configuration.ProviderId,
            configuration.AccountId,
            configuration.ProviderSecretKeyId ??
                throw new InvalidOperationException("The provider secret reference is missing."));
        if (delete)
        {
            _ = fixture.Keys.Delete(target);
        }
        else
        {
            fixture.Keys.Write(
                target,
                Encoding.UTF8.GetBytes("oc_sk_replaced_integration_0123456789"));
        }

        Assert.True(fixture.RequestManualRefresh());
        var state = await fixture.Probe.WaitForSettledAsync();
        return new OpenCodeGoActiveCredentialResult(
            state.Status,
            fixture.HandlerCalls - callsBefore);
    }

    private static QuotaRefreshPolicy ActivePolicy() =>
        new(
            interval: TimeSpan.FromMinutes(10),
            staleAfter: TimeSpan.FromMinutes(30),
            minimumManualRefreshAge: TimeSpan.Zero);

    private static OpenCodeGoSharedEnrollmentResult CreateResult(
        AccountOperationResult enrollment,
        AccountConfiguration? configuration,
        QuotaAccountState state,
        string json,
        int protectedEntryCount)
    {
        var window = state.Observation?.Windows.Count > 0
            ? state.Observation.Windows[0]
            : null;
        return new OpenCodeGoSharedEnrollmentResult(
            enrollment.IsSuccess,
            configuration?.ProviderSecretKeyId is not null,
            protectedEntryCount,
            !json.Contains(Encoding.UTF8.GetString(Key), StringComparison.Ordinal),
            window?.Key,
            window?.Value);
    }

    private static async Task<OpenCodeGoSecretFailureResult> RunSecretFailureAsync(
        Func<AccountConfiguration, byte[]?> secretReader)
    {
        using var fixture = new SharedFixture(secretReader: null);
        Assert.True((await fixture.EnrollAsync()).IsSuccess);
        var configuration = await fixture.LoadConfigurationAsync();
        Assert.NotNull(configuration);
        await fixture.StopAsync();

        using var second = new SharedFixture(
            secretReader,
            configuration,
            fixture.Store,
            fixture.Keys,
            ownsStore: false);
        var activation = await second.ActivateAsync(configuration);
        Assert.Equal(QuotaActivationOutcome.Activated, activation);
        var state = await second.Probe.WaitForSettledAsync();
        return new OpenCodeGoSecretFailureResult(state.Status, second.HandlerCalls);
    }

    private sealed class SharedFixture : IDisposable
    {
        private readonly SharedSetup _setup;
        private readonly bool _ownsStore;

        internal SharedFixture(
            Func<AccountConfiguration, byte[]?>? secretReader,
            AccountConfiguration? configuration = null,
            AccountStoreTestSupport.TempStore? store = null,
            InMemoryAccountKeyStore? keys = null,
            bool ownsStore = true,
            QuotaRefreshPolicy? policy = null)
        {
            _setup = SharedSetup.Create(secretReader, configuration, store, keys, policy);
            _ownsStore = ownsStore;
        }

        internal AccountStoreTestSupport.TempStore Store => _setup.Store;

        internal InMemoryAccountKeyStore Keys => _setup.Keys;

        internal AccountEnrollmentWorkflow Enrollment => _setup.Enrollment;

        internal SharedPublicationProbe Probe => _setup.Probe;

        internal int HandlerCalls => _setup.HandlerCalls;

        internal Task<AccountOperationResult> EnrollAsync() =>
            Enrollment.EnrollAsync(OpenCodeGoTestSupport.CreateRequest(), Key, CancellationToken.None);

        internal async Task<AccountConfiguration?> LoadConfigurationAsync() =>
            (await Store.Store.LoadAsync(CancellationToken.None)).Configuration;

        internal Task<QuotaActivationOutcome> ActivateAsync(AccountConfiguration configuration) =>
            _setup.Runtime.ActivateAsync(
                configuration,
                _setup.ReadKey(configuration),
                CancellationToken.None);

        internal Task<bool> StopAsync() => _setup.Runtime.StopAsync();

        internal bool RequestManualRefresh() =>
            _setup.Runtime.TryRequestRefresh(QuotaRefreshTrigger.Manual);

        public void Dispose()
        {
            _setup.Dispose();
            if (_ownsStore)
            {
                Store.Dispose();
            }
        }
    }

    private sealed class SharedSetup : IDisposable
    {
        private readonly AccountBindingService _binding;
        private readonly AccountRuntimeSet _runtimes;
        private readonly int[] _handlerCalls;

        private SharedSetup(
            AccountStoreTestSupport.TempStore store,
            InMemoryAccountKeyStore keys,
            AccountBindingService binding,
            AccountRuntimeSet runtimes,
            AccountEnrollmentWorkflow enrollment,
            SharedPublicationProbe probe,
            int[] handlerCalls)
        {
            Store = store;
            Keys = keys;
            _binding = binding;
            _runtimes = runtimes;
            Enrollment = enrollment;
            Probe = probe;
            _handlerCalls = handlerCalls;
        }

        internal AccountStoreTestSupport.TempStore Store { get; }

        internal InMemoryAccountKeyStore Keys { get; }

        internal AccountRuntime Runtime => _runtimes.Runtimes[0];

        internal AccountEnrollmentWorkflow Enrollment { get; }

        internal SharedPublicationProbe Probe { get; }

        internal int HandlerCalls => Volatile.Read(ref _handlerCalls[0]);

        internal static SharedSetup Create(
            Func<AccountConfiguration, byte[]?>? secretReader,
            AccountConfiguration? configuration,
            AccountStoreTestSupport.TempStore? store,
            InMemoryAccountKeyStore? keys,
            QuotaRefreshPolicy? policy)
        {
            var actualStore = store ?? new AccountStoreTestSupport.TempStore();
            var actualKeys = keys ?? new InMemoryAccountKeyStore();
            var binding = CreateBinding(actualKeys);
            var probe = new SharedPublicationProbe();
            var handlerCalls = new int[1];
            var composition = CreateComposition(handlerCalls);
            var runtimes = CreateRuntimes(binding, composition, probe, secretReader, policy);
            var enrollment = CreateEnrollment(actualStore, binding, runtimes, composition);
            if (configuration is not null)
            {
                var runtime = runtimes.GetOrCreate(configuration);
                runtime.SetLocalAccount(configuration);
            }

            return new SharedSetup(
                actualStore,
                actualKeys,
                binding,
                runtimes,
                enrollment,
                probe,
                handlerCalls);
        }

        private static AccountBindingService CreateBinding(InMemoryAccountKeyStore keys) =>
            new(keys, TimeProvider.System);

        private static OpenCodeGoProviderComposition CreateComposition(int[] handlerCalls) =>
            new(
                TimeProvider.System,
                () => OpenCodeGoHttpTestSupport.CreateCountingHandler(handlerCalls));

        private static AccountRuntimeSet CreateRuntimes(
            AccountBindingService binding,
            OpenCodeGoProviderComposition composition,
            SharedPublicationProbe probe,
            Func<AccountConfiguration, byte[]?>? secretReader,
            QuotaRefreshPolicy? policy) =>
            new(
                TimeProvider.System,
                policy ?? QuotaRefreshPolicy.Default,
                new QuotaProviderCompositionResolver([composition]),
                probe.Publish,
                secretReader ?? (account => binding.ReadProviderSecret(account)));

        private static AccountEnrollmentWorkflow CreateEnrollment(
            AccountStoreTestSupport.TempStore store,
            AccountBindingService binding,
            AccountRuntimeSet runtimes,
            OpenCodeGoProviderComposition composition) =>
            new(
                runtimes,
                new AccountBindingWorkflow(store.Store, binding, runtimes),
                composition,
                runtimes.OperationLimiter,
                TestProviders.Reservations());

        internal byte[] ReadKey(AccountConfiguration configuration) =>
            _binding.ReadKey(configuration) ??
                throw new InvalidOperationException("The binding key is missing.");

        public void Dispose() => _runtimes.Dispose();
    }

    private sealed class SharedPublicationProbe
    {
        private readonly TaskCompletionSource<QuotaAccountState> _ready =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<QuotaAccountState> _settled =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal Task<QuotaAccountState> WaitForReadyAsync() =>
            _ready.Task.WaitAsync(TimeSpan.FromSeconds(10));

        internal Task<QuotaAccountState> WaitForSettledAsync() =>
            _settled.Task.WaitAsync(TimeSpan.FromSeconds(10));

        internal void Publish(QuotaAccountId accountId, QuotaAccountState? state, bool enabled)
        {
            _ = accountId;
            _ = enabled;
            if (state?.Status == QuotaRefreshStatus.Ready)
            {
                _ready.TrySetResult(state);
            }

            if (state?.Status is QuotaRefreshStatus.BindingUnavailable or QuotaRefreshStatus.AccountMismatch)
            {
                _settled.TrySetResult(state);
            }
        }
    }
}
