using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class SameProviderFailureIsolationTests
{
    [Fact]
    public async Task FailedActivationAdoptsOnlyTheNewSiblingAndNotExistingCodexAccounts()
    {
        using var isolation = await SameProviderFailureIsolationFactory.CreateAsync();
        var result = await isolation.RunAsync();

        Assert.True(result.CleanupIncomplete);
        Assert.Equal(3, result.AccountCount);
        Assert.True(result.NewAccountAdopted);
        Assert.False(result.NewAccountEnabled);
        Assert.False(result.FirstSiblingHasRuntime);
        Assert.False(result.SecondSiblingHasRuntime);
        Assert.True(result.FirstSiblingKeysRetained);
        Assert.True(result.SecondSiblingKeysRetained);
    }
}

internal sealed record SameProviderFailureIsolationResult(
    bool CleanupIncomplete,
    int AccountCount,
    bool NewAccountAdopted,
    bool NewAccountEnabled,
    bool FirstSiblingHasRuntime,
    bool SecondSiblingHasRuntime,
    bool FirstSiblingKeysRetained,
    bool SecondSiblingKeysRetained);

internal sealed class SameProviderFailureIsolationCase : IDisposable
{
    private readonly AccountStoreTestSupport.TempStore _store;
    private readonly AccountConfiguration _first;
    private readonly AccountConfiguration _second;
    private readonly FaultingAccountKeyStore _keys;
    private readonly AccountRuntimeSet _runtimes;
    private readonly AccountEnrollmentWorkflow _enrollment;

    internal SameProviderFailureIsolationCase(
        AccountStoreTestSupport.TempStore store,
        AccountConfiguration first,
        AccountConfiguration second,
        FaultingAccountKeyStore keys,
        AccountRuntimeSet runtimes,
        AccountEnrollmentWorkflow enrollment)
    {
        _store = store;
        _first = first;
        _second = second;
        _keys = keys;
        _runtimes = runtimes;
        _enrollment = enrollment;
    }

    internal async Task<SameProviderFailureIsolationResult> RunAsync()
    {
        var result = await EnrollThirdAsync();
        var (load, third) = await LoadThirdAsync();
        return CreateResult(result, load, third);
    }

    private Task<AccountOperationResult> EnrollThirdAsync() =>
        _enrollment.EnrollAsync(
            new AccountEnrollmentRequest(
                "Third",
                consentGranted: true,
                new Dictionary<string, string>(StringComparer.Ordinal)),
            CancellationToken.None);

    private async Task<(LocalAccountLoadResult Load, AccountConfiguration Third)> LoadThirdAsync()
    {
        var load = await _store.Store.LoadAsync(CancellationToken.None);
        var third = load.Accounts.Single(account =>
            account.AccountId != _first.AccountId &&
            account.AccountId != _second.AccountId);
        return (load, third);
    }

    private SameProviderFailureIsolationResult CreateResult(
        AccountOperationResult result,
        LocalAccountLoadResult load,
        AccountConfiguration third)
    {
        var newAccountAdopted = _runtimes.TryGet(
            new QuotaAccountId(third.AccountId),
            out var thirdRuntime);
        return new SameProviderFailureIsolationResult(
            result.IsCleanupIncomplete,
            load.Accounts.Count,
            newAccountAdopted,
            thirdRuntime?.IsEnabled ?? false,
            _runtimes.TryGet(new QuotaAccountId(_first.AccountId), out _),
            _runtimes.TryGet(new QuotaAccountId(_second.AccountId), out _),
            _keys.Contains(BindingTarget(_first)),
            _keys.Contains(BindingTarget(_second)));
    }

    internal static string BindingTarget(AccountConfiguration configuration) =>
        AccountKeyTarget.Create(
            configuration.ProviderId,
            configuration.AccountId,
            configuration.BindingKeyId);

    public void Dispose()
    {
        _runtimes.Dispose();
        _store.Dispose();
    }
}

internal static class SameProviderFailureIsolationFactory
{
    internal static async Task<SameProviderFailureIsolationCase> CreateAsync()
    {
        var (store, first, second) = await CreateStoreAsync();
        var keys = CreateKeys(first, second);
        var composition = new SuccessfulComposition("codex");
        var runtimes = CreateRuntimes(composition);
        var enrollment = CreateEnrollment(store, keys, runtimes, composition);
        return new SameProviderFailureIsolationCase(
            store,
            first,
            second,
            keys,
            runtimes,
            enrollment);
    }

    private static async Task<(AccountStoreTestSupport.TempStore, AccountConfiguration, AccountConfiguration)>
        CreateStoreAsync()
    {
        var store = new AccountStoreTestSupport.TempStore();
        var first = store.CreateConfiguration("codex", "First");
        var second = store.CreateConfiguration("codex", "Second");
        Assert.True((await store.Store.AddAsync(first, CancellationToken.None)).IsSuccess);
        Assert.True((await store.Store.AddAsync(second, CancellationToken.None)).IsSuccess);
        return (store, first, second);
    }

    private static FaultingAccountKeyStore CreateKeys(
        AccountConfiguration first,
        AccountConfiguration second)
    {
        var keys = new FaultingAccountKeyStore();
        keys.Write(SameProviderFailureIsolationCase.BindingTarget(first), [1, 2, 3, 4]);
        keys.Write(SameProviderFailureIsolationCase.BindingTarget(second), [5, 6, 7, 8]);
        keys.FailDeleteOnCall(1);
        return keys;
    }

    private static AccountRuntimeSet CreateRuntimes(SuccessfulComposition composition) =>
        new(
            TimeProvider.System,
            QuotaRefreshPolicy.Default,
            new QuotaProviderCompositionResolver([composition]),
            static (_, _, _) => { });

    private static AccountEnrollmentWorkflow CreateEnrollment(
        AccountStoreTestSupport.TempStore store,
        FaultingAccountKeyStore keys,
        AccountRuntimeSet runtimes,
        SuccessfulComposition composition) =>
        new(
            runtimes,
            new AccountBindingWorkflow(
                store.Store,
                new AccountBindingService(keys, TimeProvider.System),
                new DeferredActivation()),
            composition,
            runtimes.OperationLimiter,
            TestProviders.Reservations());

    private sealed class DeferredActivation : IAccountActivation
    {
        public Task<QuotaActivationOutcome> ActivateAsync(
            AccountConfiguration configuration,
            byte[] key,
            CancellationToken cancellationToken)
        {
            _ = configuration;
            _ = key;
            _ = cancellationToken;
            return Task.FromResult(QuotaActivationOutcome.Deferred);
        }
    }
}
