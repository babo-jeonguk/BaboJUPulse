using BaboJUPulse.Core.Providers.Codex;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountRebindContextOwnershipTests
{
    [Fact]
    public async Task FailedRebindCannotReclaimAHomeAcquiredByASibling()
    {
        using var environment = await RebindContextFactory.CreateAsync();
        RebindContextOperations.SetSiblingThenDeferredActivation(environment);

        var result = await RebindContextOperations.RebindPrimaryAsync(environment);

        Assert.True(result.IsCleanupIncomplete);
        var snapshot = await RebindContextOperations.LoadSnapshotAsync(environment);
        Assert.Equal(2, snapshot.Accounts.Count);
        Assert.False(snapshot.Primary.Enabled);
        Assert.True(RebindContextAssertions.AreDistinctHomes(snapshot.Primary, snapshot.Sibling));
        Assert.Equal(environment.HomeY, RebindContextAssertions.HomeOf(snapshot.Primary));
        Assert.Equal(environment.HomeX, RebindContextAssertions.HomeOf(snapshot.Sibling));
        Assert.Contains(environment.Primary.OriginalBindingTarget, snapshot.Primary.PendingCleanupTargets ?? []);
        Assert.True(environment.Keys.Contains(environment.Primary.OriginalBindingTarget));
        Assert.True(environment.Keys.Contains(RebindContextAssertions.BindingTarget(snapshot.Primary)));
        Assert.True(environment.Keys.Contains(RebindContextAssertions.BindingTarget(snapshot.Sibling)));

        await environment.RestartAsync();

        Assert.False(RebindContextOperations.RuntimeIsEnabled(environment, snapshot.Primary.AccountId));
        Assert.True(RebindContextOperations.RuntimeIsEnabled(environment, snapshot.Sibling.AccountId));
        Assert.True((await RebindContextOperations.RemoveAsync(environment, snapshot.Primary.AccountId)).IsSuccess);
        Assert.True(environment.Keys.Contains(RebindContextAssertions.BindingTarget(snapshot.Sibling)));
        Assert.False(environment.Keys.Contains(environment.Primary.OriginalBindingTarget));
        var remaining = await environment.Store.LoadAsync(CancellationToken.None);
        Assert.Single(remaining.Accounts);
        Assert.Equal(snapshot.Sibling.AccountId, remaining.Accounts[0].AccountId);
    }

    [Fact]
    public async Task CanceledRebindAlsoPreservesTheSiblingHomeOwnership()
    {
        using var environment = await RebindContextFactory.CreateAsync();
        RebindContextOperations.SetSiblingThenCanceledActivation(environment);

        await Assert.ThrowsAsync<AccountCleanupException>(
            () => RebindContextOperations.RebindPrimaryAsync(environment));

        var snapshot = await RebindContextOperations.LoadSnapshotAsync(environment);
        Assert.Equal(2, snapshot.Accounts.Count);
        Assert.False(snapshot.Primary.Enabled);
        Assert.True(RebindContextAssertions.AreDistinctHomes(snapshot.Primary, snapshot.Sibling));
        Assert.Contains(environment.Primary.OriginalBindingTarget, snapshot.Primary.PendingCleanupTargets ?? []);
        Assert.True(environment.Keys.Contains(environment.Primary.OriginalBindingTarget));
        Assert.True(environment.Keys.Contains(RebindContextAssertions.BindingTarget(snapshot.Sibling)));
    }

    [Fact]
    public async Task FailedRebindCannotReclaimAHomeAcquiredByASiblingRebind()
    {
        using var environment = await RebindContextFactory.CreateAsync();
        Assert.True((await RebindContextOperations.EnrollSiblingAtHomeZAsync(environment)).IsSuccess);
        var initial = await RebindContextOperations.LoadSnapshotAsync(environment);
        RebindContextOperations.SetSiblingRebindThenDeferredActivation(
            environment,
            new QuotaAccountId(initial.Sibling.AccountId));

        var result = await RebindContextOperations.RebindPrimaryAsync(environment);

        Assert.True(result.IsCleanupIncomplete);
        var snapshot = await RebindContextOperations.LoadSnapshotAsync(environment);
        Assert.False(snapshot.Primary.Enabled);
        Assert.True(RebindContextAssertions.AreDistinctHomes(snapshot.Primary, snapshot.Sibling));
        Assert.Equal(environment.HomeY, RebindContextAssertions.HomeOf(snapshot.Primary));
        Assert.Equal(environment.HomeX, RebindContextAssertions.HomeOf(snapshot.Sibling));
        Assert.Contains(environment.Primary.OriginalBindingTarget, snapshot.Primary.PendingCleanupTargets ?? []);
        Assert.True(environment.Keys.Contains(environment.Primary.OriginalBindingTarget));
        Assert.True(environment.Keys.Contains(RebindContextAssertions.BindingTarget(snapshot.Sibling)));

        await environment.RestartAsync();

        Assert.False(RebindContextOperations.RuntimeIsEnabled(environment, snapshot.Primary.AccountId));
        Assert.True(RebindContextOperations.RuntimeIsEnabled(environment, snapshot.Sibling.AccountId));
    }

    [Fact]
    public async Task ProtectedKeyWriteFailureAfterTheDurableCommitRollsBackTheRecord()
    {
        using var environment = await RebindContextFactory.CreateAsync();
        Assert.True((await RebindContextOperations.EnrollSiblingAtHomeZAsync(environment)).IsSuccess);
        var before = await RebindContextOperations.LoadSnapshotAsync(environment);
        var activationCallsBeforeRebind = environment.ActivationCalls;
        environment.Keys.FailWriteOnCall(environment.Keys.WriteCalls + 1);

        var result = await RebindContextOperations.RebindPrimaryAsync(environment);

        Assert.True(result.IsStorageFailure);
        var snapshot = await RebindContextOperations.LoadSnapshotAsync(environment);
        Assert.Equal(2, snapshot.Accounts.Count);
        Assert.Equal(environment.Primary.OriginalBindingKeyId, snapshot.Primary.BindingKeyId);
        Assert.Equal(environment.Primary.HomeX, RebindContextAssertions.HomeOf(snapshot.Primary));
        Assert.True(snapshot.Primary.Enabled);
        Assert.Null(snapshot.Primary.PendingCleanupTargets);
        Assert.Equal(before.Sibling.BindingKeyId, snapshot.Sibling.BindingKeyId);
        Assert.Equal(environment.HomeZ, RebindContextAssertions.HomeOf(snapshot.Sibling));
        Assert.Equal(2, environment.Keys.Count);
        Assert.True(environment.Keys.Contains(environment.Primary.OriginalBindingTarget));
        Assert.True(environment.Keys.Contains(RebindContextAssertions.BindingTarget(snapshot.Sibling)));
        Assert.Equal(activationCallsBeforeRebind, environment.ActivationCalls);
    }
}

internal sealed class RebindContextEnvironment : IDisposable
{
    private readonly AccountStoreTestSupport.TempStore _store = new();
    private readonly CodexContextComposition _composition = new();
    private readonly AccountEnrollmentReservations _reservations = TestProviders.Reservations();
    private readonly ScriptedAccountActivation _activation = new();
    private readonly AccountBindingService _binding;
    private AccountRuntimeSet _runtimes;
    private AccountBindingWorkflow _workflow;
    private AccountSettingsService _settings;
    private AccountEnrollmentWorkflow _enrollment;

    internal RebindContextEnvironment()
    {
        HomeX = Path.Combine(_store.Directory, "home-x");
        HomeY = Path.Combine(_store.Directory, "home-y");
        HomeZ = Path.Combine(_store.Directory, "home-z");
        Directory.CreateDirectory(HomeX);
        Directory.CreateDirectory(HomeY);
        Directory.CreateDirectory(HomeZ);
        Executable = Path.Combine(_store.Directory, "codex.exe");
        File.WriteAllText(Executable, string.Empty);
        _binding = new AccountBindingService(Keys, TimeProvider.System);
        _runtimes = RebindContextFactory.CreateRuntimes(_composition);
        _workflow = RebindContextFactory.CreateWorkflow(_store.Store, _binding, _runtimes, _activation);
        _settings = RebindContextFactory.CreateSettings(_store.Store, _runtimes, _binding, _workflow);
        _enrollment = RebindContextFactory.CreateEnrollment(_runtimes, _workflow, _composition, _reservations);
    }

    internal FaultingAccountKeyStore Keys { get; } = new();

    private PrimaryAccount? _primary;

    internal PrimaryAccount Primary =>
        _primary ?? throw new InvalidOperationException("The primary account is not ready.");

    internal string HomeX { get; }

    internal string HomeY { get; }

    internal string HomeZ { get; }

    internal string Executable { get; }

    internal AccountEnrollmentWorkflow Enrollment => _enrollment;

    internal LocalAccountStore Store => _store.Store;

    internal AccountRuntimeSet Runtimes => _runtimes;

    internal AccountSettingsService Settings => _settings;

    internal void SetActivationHandler(
        Func<AccountConfiguration, CancellationToken, Task<QuotaActivationOutcome>> handler) =>
        _activation.Handler = handler;

    internal int ActivationCalls => _activation.Calls;

    internal void SetPrimary(PrimaryAccount primary) => _primary = primary;

    internal void ResetActivationCalls() => _activation.ResetCalls();

    internal async Task RestartAsync()
    {
        _runtimes.Dispose();
        _runtimes = RebindContextFactory.CreateRuntimes(_composition);
        _workflow = new AccountBindingWorkflow(
            _store.Store,
            _binding,
            new ImmediateAccountActivation());
        _settings = RebindContextFactory.CreateSettings(_store.Store, _runtimes, _binding, _workflow);
        _enrollment = RebindContextFactory.CreateEnrollment(_runtimes, _workflow, _composition, _reservations);
        _ = await _settings.LoadAsync(CancellationToken.None);
    }

    public void Dispose()
    {
        _runtimes.Dispose();
        _store.Dispose();
    }
}

internal static class RebindContextOperations
{
    internal static void SetSiblingThenDeferredActivation(RebindContextEnvironment environment) =>
        environment.SetActivationHandler(async (configuration, cancellationToken) =>
        {
            if (configuration.Alias != "Primary")
            {
                return QuotaActivationOutcome.Activated;
            }

            var sibling = await environment.Enrollment.EnrollAsync(
                RebindContextFactory.CreateRequest(
                    environment.Executable,
                    "Sibling",
                    environment.HomeX),
                cancellationToken);
            Assert.True(sibling.IsSuccess);
            return QuotaActivationOutcome.Deferred;
        });

    internal static void SetSiblingThenCanceledActivation(RebindContextEnvironment environment) =>
        environment.SetActivationHandler(async (configuration, cancellationToken) =>
        {
            if (configuration.Alias != "Primary")
            {
                return QuotaActivationOutcome.Activated;
            }

            var sibling = await environment.Enrollment.EnrollAsync(
                RebindContextFactory.CreateRequest(
                    environment.Executable,
                    "Sibling",
                    environment.HomeX),
                cancellationToken);
            Assert.True(sibling.IsSuccess);
            throw new OperationCanceledException("The test rebind was canceled.");
        });

    internal static void SetSiblingRebindThenDeferredActivation(
        RebindContextEnvironment environment,
        QuotaAccountId siblingId) =>
        environment.SetActivationHandler(async (configuration, cancellationToken) =>
        {
            if (configuration.Alias != "Primary")
            {
                return QuotaActivationOutcome.Activated;
            }

            var sibling = await environment.Enrollment.RebindAsync(
                siblingId,
                RebindContextFactory.CreateRequest(
                    environment.Executable,
                    "Sibling",
                    environment.HomeX),
                cancellationToken);
            Assert.True(sibling.IsSuccess);
            return QuotaActivationOutcome.Deferred;
        });

    internal static Task<AccountOperationResult> EnrollSiblingAtHomeZAsync(
        RebindContextEnvironment environment) =>
        environment.Enrollment.EnrollAsync(
            RebindContextFactory.CreateRequest(
                environment.Executable,
                "Sibling",
                environment.HomeZ),
            CancellationToken.None);

    internal static Task<AccountOperationResult> RebindPrimaryAsync(
        RebindContextEnvironment environment) =>
        environment.Enrollment.RebindAsync(
            new QuotaAccountId(environment.Primary.AccountId),
            RebindContextFactory.CreateRequest(
                environment.Executable,
                "Primary",
                environment.HomeY),
            CancellationToken.None);

    internal static async Task<RebindSnapshot> LoadSnapshotAsync(
        RebindContextEnvironment environment)
    {
        var load = await environment.Store.LoadAsync(CancellationToken.None);
        var primary = load.Accounts.Single(account =>
            account.AccountId == environment.Primary.AccountId);
        var sibling = load.Accounts.Single(account =>
            account.AccountId != environment.Primary.AccountId);
        return new RebindSnapshot(load.Accounts, primary, sibling);
    }

    internal static bool RuntimeIsEnabled(
        RebindContextEnvironment environment,
        Guid accountId) =>
        environment.Runtimes.TryGet(new QuotaAccountId(accountId), out var runtime) &&
        runtime.IsEnabled;

    internal static Task<AccountOperationResult> RemoveAsync(
        RebindContextEnvironment environment,
        Guid accountId) =>
        environment.Settings.RemoveAsync(
            new QuotaAccountId(accountId),
            CancellationToken.None);
}

internal static class RebindContextFactory
{
    internal static async Task<RebindContextEnvironment> CreateAsync()
    {
        var environment = new RebindContextEnvironment();
        var result = await environment.Enrollment.EnrollAsync(
            CreateRequest(environment.Executable, "Primary", environment.HomeX),
            CancellationToken.None);
        Assert.True(result.IsSuccess);
        var load = await environment.Store.LoadAsync(CancellationToken.None);
        var primary = load.Configuration ??
            throw new InvalidOperationException("The primary account was not persisted.");
        environment.SetPrimary(new PrimaryAccount(
            primary.AccountId,
            primary.BindingKeyId,
            AccountKeyTarget.Create(
                primary.ProviderId,
                primary.AccountId,
                primary.BindingKeyId),
            environment.HomeX));
        environment.ResetActivationCalls();
        return environment;
    }

    internal static AccountRuntimeSet CreateRuntimes(CodexContextComposition composition) =>
        new(
            TimeProvider.System,
            QuotaRefreshPolicy.Default,
            new QuotaProviderCompositionResolver([composition]),
            static (_, _, _) => { });

    internal static AccountBindingWorkflow CreateWorkflow(
        LocalAccountStore store,
        AccountBindingService binding,
        AccountRuntimeSet runtimes,
        IAccountActivation activation) =>
        new(store, binding, activation);

    internal static AccountSettingsService CreateSettings(
        LocalAccountStore store,
        AccountRuntimeSet runtimes,
        AccountBindingService binding,
        AccountBindingWorkflow workflow) =>
        new(store, runtimes, binding, workflow, static _ => { });

    internal static AccountEnrollmentWorkflow CreateEnrollment(
        AccountRuntimeSet runtimes,
        AccountBindingWorkflow workflow,
        CodexContextComposition composition,
        AccountEnrollmentReservations reservations) =>
        new(
            runtimes,
            workflow,
            composition,
            runtimes.OperationLimiter,
            reservations);

    internal static AccountEnrollmentRequest CreateRequest(
        string executable,
        string alias,
        string home) =>
        new(
            alias,
            consentGranted: true,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [CodexProviderComposition.ExecutablePathKey] = executable,
                [CodexProviderComposition.CodexHomeKey] = home,
            });
}

internal static class RebindContextAssertions
{
    internal static string HomeOf(AccountConfiguration configuration) =>
        configuration.ProviderSettings[CodexProviderComposition.CodexHomeKey];

    internal static bool AreDistinctHomes(
        AccountConfiguration first,
        AccountConfiguration second) =>
        !CodexHomeIdentity.AreSame(HomeOf(first), HomeOf(second));

    internal static string BindingTarget(AccountConfiguration configuration) =>
        AccountKeyTarget.Create(
            configuration.ProviderId,
            configuration.AccountId,
            configuration.BindingKeyId);
}

internal sealed record PrimaryAccount(
    Guid AccountId,
    Guid OriginalBindingKeyId,
    string OriginalBindingTarget,
    string HomeX);

internal sealed record RebindSnapshot(
    IReadOnlyList<AccountConfiguration> Accounts,
    AccountConfiguration Primary,
    AccountConfiguration Sibling);

internal sealed class ScriptedAccountActivation : IAccountActivation
{
    private int _calls;

    internal Func<AccountConfiguration, CancellationToken, Task<QuotaActivationOutcome>>? Handler { get; set; }

    internal int Calls => Volatile.Read(ref _calls);

    internal void ResetCalls() => Interlocked.Exchange(ref _calls, 0);

    public Task<QuotaActivationOutcome> ActivateAsync(
        AccountConfiguration configuration,
        byte[] key,
        CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _calls);
        _ = key;
        return Handler is { } handler
            ? handler(configuration, cancellationToken)
            : Task.FromResult(QuotaActivationOutcome.Activated);
    }
}

internal sealed class CodexContextComposition :
    IQuotaProviderComposition,
    IProviderEnrollmentContextValidator
{
    public ProviderId ProviderId { get; } = new("codex");

    public QuotaReadFailure? ValidateEnrollmentContext(
        AccountEnrollmentRequest request,
        IReadOnlyList<AccountConfiguration> existingAccounts,
        QuotaAccountId? rebindAccountId) =>
        CodexProviderComposition.ValidateEnrollmentContext(
            request,
            existingAccounts,
            rebindAccountId,
            userProfile: null);

    public Task<QuotaEnrollmentResult> EnrollAsync(
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var enrollment = new QuotaEnrollment(
            ProviderId,
            QuotaAuthorizationKind.DelegatedProviderLogin,
            new QuotaSource("Codex context test", "1.0", QuotaDeliveryMode.OnDemand),
            QuotaBindingMaterial.FromStableParts(ProviderId.Value, request.Alias),
            "Codex context plan",
            request.ProviderSettings);
        return Task.FromResult(QuotaEnrollmentResult.Success(enrollment));
    }

    public IQuotaProvider CreateProvider(
        AccountConfiguration configuration,
        IQuotaBindingVerifier bindingVerifier)
    {
        _ = bindingVerifier;
        var account = configuration.CreateQuotaAccount();
        return new FixedTestQuotaProvider(
            account.ProviderId,
            ProviderAgnosticActivationData.CreateObservation(account));
    }
}
