using System.Text;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountCleanupRecoveryIntegrationTests
{
    private static readonly byte[] Key =
        Encoding.UTF8.GetBytes("oc_sk_cleanup_recovery_0123456789");

    [Fact]
    public async Task FailedEnrollmentPublishesARecoverableAccountThatRemovalCanRetry()
    {
        using var context = new RecoveryContext(new RecoveryKeyComposition());
        context.Composition.FailActivation = true;
        context.Keys.FailDeleteOnCall(1);

        var enrollment = await context.Enrollment.EnrollAsync(
            AccountBindingTestContext.Input,
            Key,
            CancellationToken.None);

        Assert.True(enrollment.IsCleanupIncomplete);
        Assert.True(context.Runtime.HasAccount);
        Assert.NotNull(await context.LoadAsync());
        Assert.Equal(2, context.Keys.Count);

        var removal = await context.Settings.RemoveAsync(CancellationToken.None);

        Assert.True(removal.IsSuccess);
        Assert.Equal(0, context.Keys.Count);
        Assert.Null(await context.LoadAsync());
    }

    [Fact]
    public async Task ReenrollmentAfterFailedEnrollmentDoesNotOverwriteRecoverableCleanupReferences()
    {
        using var context = new RecoveryContext(new RecoveryKeyComposition());
        context.Composition.FailActivation = true;
        context.Keys.FailDeleteOnCall(1);
        _ = await context.Enrollment.EnrollAsync(
            AccountBindingTestContext.Input,
            Key,
            CancellationToken.None);
        var recoverable = await context.LoadAsync();
        Assert.NotNull(recoverable);
        Assert.Equal(2, context.Keys.Count);

        var reenrollment = await context.Enrollment.EnrollAsync(
            AccountBindingTestContext.Input,
            Key,
            CancellationToken.None);

        Assert.False(reenrollment.IsSuccess);
        Assert.True(context.Runtime.HasAccount);
        var current = await context.LoadAsync();
        Assert.NotNull(current);
        Assert.Equal(recoverable.BindingKeyId, current.BindingKeyId);
        Assert.Equal(recoverable.AccountId, current.AccountId);
        Assert.Equal(2, context.Keys.Count);

        var removal = await context.Settings.RemoveAsync(CancellationToken.None);

        Assert.True(removal.IsSuccess);
        Assert.Equal(0, context.Keys.Count);
        Assert.Null(await context.LoadAsync());
    }

    [Fact]
    public async Task FailedRebindPublishesPendingTargetsThatRemovalCanRetry()
    {
        using var context = new RecoveryContext(new RecoveryDelegatedComposition());
        var observation = await FailRebindAsync(context);

        Assert.Equal(observation.PreviousBindingKeyId, observation.Updated.BindingKeyId);
        Assert.NotNull(observation.PendingTarget);
        Assert.True(observation.PendingTargetPresent);
        Assert.Equal(observation.Updated.BindingKeyId, observation.RuntimeBindingKeyId);
        Assert.Equal(2, observation.KeyCount);

        var removal = await context.Settings.RemoveAsync(CancellationToken.None);

        Assert.True(removal.IsSuccess);
        Assert.Equal(0, context.Keys.Count);
        Assert.Null(await context.LoadAsync());
    }

    private static async Task<FailedRebindObservation> FailRebindAsync(RecoveryContext context)
    {
        Assert.True((await context.Enrollment.EnrollAsync(
            AccountBindingTestContext.Input,
            CancellationToken.None)).IsSuccess);
        var previous = await context.LoadAsync();
        Assert.NotNull(previous);
        context.Composition.FailActivation = true;
        context.Keys.FailDeleteOnCall(1);

        Assert.True((await context.Enrollment.RebindAsync(
            AccountBindingTestContext.Input,
            CancellationToken.None)).IsCleanupIncomplete);

        var updated = await context.LoadAsync();
        Assert.NotNull(updated);
        var pendingTarget = updated.PendingCleanupTargets?.SingleOrDefault();
        return new FailedRebindObservation(
            previous.BindingKeyId,
            updated,
            pendingTarget,
            pendingTarget is not null && context.Keys.Contains(pendingTarget),
            context.Runtime.Configuration?.BindingKeyId,
            context.Keys.Count);
    }

    [Fact]
    public async Task RebindRetryAfterFailedCleanupPreservesEveryProtectedTarget()
    {
        using var context = new RecoveryContext(new RecoveryDelegatedComposition());
        Assert.True((await context.Enrollment.EnrollAsync(
            AccountBindingTestContext.Input,
            CancellationToken.None)).IsSuccess);
        context.Composition.FailActivation = true;
        context.Keys.FailDeleteOnCall(1);
        _ = await context.Enrollment.RebindAsync(
            AccountBindingTestContext.Input,
            CancellationToken.None);

        context.Composition.FailActivation = false;
        var retry = await context.Enrollment.RebindAsync(
            AccountBindingTestContext.Input,
            CancellationToken.None);

        Assert.True(retry.IsSuccess);
        var finalConfiguration = await context.LoadAsync();
        Assert.NotNull(finalConfiguration);
        Assert.Null(finalConfiguration.PendingCleanupTargets);
        Assert.Equal(1, context.Keys.Count);

        var removal = await context.Settings.RemoveAsync(CancellationToken.None);

        Assert.True(removal.IsSuccess);
        Assert.Equal(0, context.Keys.Count);
        Assert.Null(await context.LoadAsync());
    }

    [Fact]
    public async Task RestartAfterFailedEnrollmentRecoversThePendingProtectedEntries()
    {
        using var context = new RecoveryContext(new RecoveryKeyComposition());
        context.Composition.FailActivation = true;
        context.Keys.FailDeleteOnCall(1);
        _ = await context.Enrollment.EnrollAsync(
            AccountBindingTestContext.Input,
            Key,
            CancellationToken.None);
        Assert.Equal(2, context.Keys.Count);

        context.Composition.FailActivation = false;
        await context.RestartAsync();

        Assert.True(context.Runtime.HasAccount);
        Assert.NotNull(await context.LoadAsync());
        var removal = await context.Settings.RemoveAsync(CancellationToken.None);

        Assert.True(removal.IsSuccess);
        Assert.Equal(0, context.Keys.Count);
        Assert.Null(await context.LoadAsync());
    }

    [Fact]
    public async Task RestartAfterFailedRebindRecoversPendingAttributesAndRemovesBothBindings()
    {
        using var context = new RecoveryContext(new RecoveryDelegatedComposition());
        Assert.True((await context.Enrollment.EnrollAsync(
            AccountBindingTestContext.Input,
            CancellationToken.None)).IsSuccess);
        var previous = await context.LoadAsync();
        Assert.NotNull(previous);
        context.Composition.FailActivation = true;
        context.Keys.FailDeleteOnCall(1);
        _ = await context.Enrollment.RebindAsync(
            AccountBindingTestContext.Input,
            CancellationToken.None);
        Assert.Equal(2, context.Keys.Count);

        context.Composition.FailActivation = false;
        await context.RestartAsync();

        var recovered = await context.LoadAsync();
        Assert.NotNull(recovered);
        Assert.Equal(previous.BindingKeyId, recovered.BindingKeyId);
        Assert.NotNull(recovered.PendingCleanupTargets);
        Assert.Single(recovered.PendingCleanupTargets);
        Assert.DoesNotContain(
            AccountKeyTarget.Create(previous.ProviderId, previous.AccountId, previous.BindingKeyId),
            recovered.PendingCleanupTargets);
        var removal = await context.Settings.RemoveAsync(CancellationToken.None);

        Assert.True(removal.IsSuccess);
        Assert.Equal(0, context.Keys.Count);
        Assert.Null(await context.LoadAsync());
    }

    [Fact]
    public async Task SuccessfulRebindKeepsMonitoringEnabledForTheNextAliasChange()
    {
        using var context = new RecoveryContext(new RecoveryDelegatedComposition());
        Assert.True((await context.Enrollment.EnrollAsync(
            AccountBindingTestContext.Input,
            CancellationToken.None)).IsSuccess);
        Assert.True((await context.Enrollment.RebindAsync(
            AccountBindingTestContext.Input,
            CancellationToken.None)).IsSuccess);
        Assert.True(context.Runtime.IsEnabled);
        Assert.Null(context.Runtime.Configuration?.PendingCleanupTargets);

        var rename = await context.Settings.UpdateAliasAsync("Renamed", CancellationToken.None);

        Assert.True(rename.IsSuccess);
        Assert.True(context.Runtime.IsEnabled);
        var persisted = await context.LoadAsync();
        Assert.NotNull(persisted);
        Assert.Equal("Renamed", persisted.Alias);
        Assert.Null(persisted.PendingCleanupTargets);
        Assert.True((await context.Settings.RemoveAsync(CancellationToken.None)).IsSuccess);
        Assert.Equal(0, context.Keys.Count);
    }

    [Fact]
    public async Task UnreadableSavedConfigurationIsNotReplacedByExplicitReenrollment()
    {
        using var context = new RecoveryContext(new RecoveryKeyComposition());
        context.WriteUnreadableConfiguration();
        await context.Settings.LoadAsync(CancellationToken.None);
        Assert.True(context.ConfigurationFileExists);

        var enrollment = await context.Enrollment.EnrollAsync(
            AccountBindingTestContext.Input,
            Key,
            CancellationToken.None);

        Assert.True(enrollment.IsStorageFailure);
        Assert.True(context.ConfigurationFileExists);
        Assert.Equal(0, context.Keys.Count);
    }

    [Fact]
    public async Task UnreadableSavedConfigurationIsReadOnlyAndRemovalIsNonDestructive()
    {
        using var context = new RecoveryContext(new RecoveryDelegatedComposition());
        context.WriteUnreadableConfiguration();
        await context.Settings.LoadAsync(CancellationToken.None);

        var removal = await context.Settings.RemoveAsync(CancellationToken.None);

        Assert.True(removal.IsStorageFailure);
        Assert.True(context.ConfigurationFileExists);
    }

    [Fact]
    public async Task UnreadableSavedConfigurationRebindFailsClosedAndRemovalStaysNonDestructive()
    {
        using var context = new RecoveryContext(new RecoveryDelegatedComposition());
        Assert.True((await context.Enrollment.EnrollAsync(
            AccountBindingTestContext.Input,
            CancellationToken.None)).IsSuccess);
        context.WriteUnreadableConfiguration();

        var rebind = await context.Enrollment.RebindAsync(
            AccountBindingTestContext.Input,
            CancellationToken.None);
        var removal = await context.Settings.RemoveAsync(CancellationToken.None);

        Assert.True(rebind.IsStorageFailure);
        Assert.True(context.Runtime.IsEnabled);
        Assert.True(removal.IsStorageFailure);
        Assert.True(context.ConfigurationFileExists);
        Assert.Equal(1, context.Keys.Count);
    }

    [Fact]
    public async Task CanceledEnrollmentWithFailedCleanupPublishesARecoverableAccount()
    {
        using var context = new RecoveryContext(new RecoveryKeyComposition());
        context.Composition.CancelActivation = true;
        context.Keys.FailDeleteOnCall(1);

        await Assert.ThrowsAsync<AccountCleanupException>(() => context.Enrollment.EnrollAsync(
            AccountBindingTestContext.Input,
            Key,
            CancellationToken.None));

        Assert.True(context.Runtime.HasAccount);
        Assert.NotNull(await context.LoadAsync());
        Assert.Equal(2, context.Keys.Count);
        context.Composition.CancelActivation = false;
        Assert.True((await context.Settings.RemoveAsync(CancellationToken.None)).IsSuccess);
        Assert.Equal(0, context.Keys.Count);
        Assert.Null(await context.LoadAsync());
    }

    private sealed record FailedRebindObservation(
        Guid PreviousBindingKeyId,
        AccountConfiguration Updated,
        string? PendingTarget,
        bool PendingTargetPresent,
        Guid? RuntimeBindingKeyId,
        int KeyCount);

    private sealed class RecoveryContext : IDisposable
    {
        private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        private readonly AccountStoreTestSupport.TempStore _store = new();
        private readonly ManualTimeProvider _time = new(Start);
        private AccountRuntimeSet _runtimes;
        private AccountBindingWorkflow _workflow;
        private AccountSettingsService _settings;
        private AccountEnrollmentWorkflow _enrollment;

        internal RecoveryContext(RecoveryComposition composition)
        {
            Composition = composition;
            Binding = new AccountBindingService(Keys, _time);
            _runtimes = CreateRuntimes();
            _workflow = CreateWorkflow(_runtimes);
            _settings = CreateSettings(_runtimes, _workflow);
            _enrollment = CreateEnrollment(_runtimes, _workflow);
        }

        internal FaultingAccountKeyStore Keys { get; } = new();

        internal RecoveryComposition Composition { get; }

        internal AccountBindingService Binding { get; }

        internal AccountRuntime Runtime => _runtimes.Runtimes[0];

        internal AccountBindingWorkflow Workflow => _workflow;

        internal AccountSettingsService Settings => _settings;

        internal AccountEnrollmentWorkflow Enrollment => _enrollment;

        internal bool ConfigurationFileExists => File.Exists(_store.Store.FilePath);

        internal void WriteUnreadableConfiguration() => _store.WriteRaw("{");

        internal async Task<AccountConfiguration?> LoadAsync() =>
            (await _store.Store.LoadAsync(CancellationToken.None).ConfigureAwait(false)).Configuration;

        internal async Task RestartAsync()
        {
            _runtimes.Dispose();
            _runtimes = CreateRuntimes();
            _workflow = CreateWorkflow(_runtimes);
            _settings = CreateSettings(_runtimes, _workflow);
            _enrollment = CreateEnrollment(_runtimes, _workflow);
            await _settings.LoadAsync(CancellationToken.None).ConfigureAwait(false);
        }

        private AccountRuntimeSet CreateRuntimes() =>
            new(
                _time,
                QuotaRefreshPolicy.Default,
                new QuotaProviderCompositionResolver([Composition]),
                static (_, _, _) => { });

        private AccountBindingWorkflow CreateWorkflow(AccountRuntimeSet runtimes) =>
            new(_store.Store, Binding, runtimes);

        private AccountSettingsService CreateSettings(
            AccountRuntimeSet runtimes,
            AccountBindingWorkflow workflow) =>
            new(
                _store.Store,
                runtimes,
                Binding,
                workflow,
                static _ => { });

        private AccountEnrollmentWorkflow CreateEnrollment(
            AccountRuntimeSet runtimes,
            AccountBindingWorkflow workflow) =>
            new(
                runtimes,
                workflow,
                Composition,
                runtimes.OperationLimiter,
                TestProviders.Reservations());

        public void Dispose()
        {
            _runtimes.Dispose();
            _store.Dispose();
        }
    }

    private abstract class RecoveryComposition : IQuotaProviderComposition
    {
        internal bool FailActivation { get; set; }

        internal bool CancelActivation { get; set; }

        public abstract ProviderId ProviderId { get; }

        public virtual Task<QuotaEnrollmentResult> EnrollAsync(
            AccountEnrollmentRequest request,
            CancellationToken cancellationToken)
        {
            _ = cancellationToken;
            return Task.FromResult(QuotaEnrollmentResult.Success(
                CreateEnrollment(request, QuotaAuthorizationKind.DelegatedProviderLogin)));
        }

        public IQuotaProvider CreateProvider(
            AccountConfiguration configuration,
            IQuotaBindingVerifier bindingVerifier)
        {
            _ = bindingVerifier;
            if (CancelActivation)
            {
                throw new OperationCanceledException("The test activation was canceled.");
            }

            if (FailActivation)
            {
                throw new ArgumentException("The test activation was rejected.", nameof(configuration));
            }

            var account = configuration.CreateQuotaAccount();
            return new FixedTestQuotaProvider(
                account.ProviderId,
                ProviderAgnosticActivationData.CreateObservation(account));
        }

        protected QuotaEnrollment CreateEnrollment(
            AccountEnrollmentRequest request,
            QuotaAuthorizationKind authorizationKind) =>
            new(
                ProviderId,
                authorizationKind,
                new QuotaSource("Recovery provider", "1.0", QuotaDeliveryMode.OnDemand),
                QuotaBindingMaterial.FromStableParts(ProviderId.Value, request.Alias),
                planLabel: null,
                request.ProviderSettings);
    }

    private sealed class RecoveryKeyComposition :
        RecoveryComposition,
        IUserSuppliedKeyEnrollment
    {
        public override ProviderId ProviderId { get; } = new("opencode-go");

        public Task<QuotaEnrollmentResult> EnrollAsync(
            AccountEnrollmentRequest request,
            ReadOnlyMemory<byte> providerSecret,
            CancellationToken cancellationToken)
        {
            _ = providerSecret;
            _ = cancellationToken;
            return Task.FromResult(QuotaEnrollmentResult.Success(
                CreateEnrollment(request, QuotaAuthorizationKind.UserSuppliedKey)));
        }
    }

    private sealed class RecoveryDelegatedComposition : RecoveryComposition
    {
        public override ProviderId ProviderId { get; } = new("fake");
    }
}
