using System.Collections.Concurrent;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountRuntimeIsolationTests
{
    [Fact]
    public async Task OneBlockedAccountDoesNotStopAnotherFromPublishing()
    {
        var result = await BlockedAccountIsolationScenario.RunAsync();

        Assert.True(result.BPublishedWhileABlocked);
        Assert.False(result.AObservedWhileBlocked);
    }

    [Fact]
    public async Task StopAllIsBoundedAcrossNonCooperativeAccounts()
    {
        var result = await BoundedShutdownScenario.RunAsync();

        Assert.True(result.TimedOut);
        Assert.True(result.Elapsed < TimeSpan.FromSeconds(10));
        Assert.True(result.BothStopped);
    }

    [Fact]
    public async Task RemovedAccountCannotPublishALateRead()
    {
        var result = await RemovedLateReadScenario.RunAsync();

        Assert.True(result.RemovalTimedOut);
        Assert.False(result.PublishedAfterRemoval);
        Assert.True(result.SlotReleasedAfterCompletion);
    }
}

internal sealed record BlockedAccountIsolationResult(
    bool BPublishedWhileABlocked,
    bool AObservedWhileBlocked);

internal static class BlockedAccountIsolationScenario
{
    internal static async Task<BlockedAccountIsolationResult> RunAsync()
    {
        using var environment = BlockedAccountEnvironment.Create();
        return await environment.ExerciseAsync();
    }
}

internal sealed class BlockedAccountEnvironment : IDisposable
{
    private readonly AccountRuntimeSet _set;
    private readonly TestAccount _accountA;
    private readonly TestAccount _accountB;
    private readonly QuotaRefreshFakeProvider _providerA;
    private readonly ConcurrentDictionary<Guid, QuotaAccountState?> _publications;

    private BlockedAccountEnvironment(
        AccountRuntimeSet set,
        TestAccount accountA,
        TestAccount accountB,
        QuotaRefreshFakeProvider providerA,
        ConcurrentDictionary<Guid, QuotaAccountState?> publications)
    {
        _set = set;
        _accountA = accountA;
        _accountB = accountB;
        _providerA = providerA;
        _publications = publications;
    }

    internal static BlockedAccountEnvironment Create() => Create(CreateInputs());

    private static BlockedAccountEnvironment Create(BlockedAccountInputs inputs) =>
        new(
            CreateSet(inputs),
            inputs.AccountA,
            inputs.AccountB,
            inputs.ProviderA,
            inputs.Publications);

    private static BlockedAccountInputs CreateInputs()
    {
        var accountA = TestAccount.Create("provider-a", "A");
        var accountB = TestAccount.Create("provider-b", "B");
        var publications = new ConcurrentDictionary<Guid, QuotaAccountState?>();
        return new BlockedAccountInputs(
            accountA,
            accountB,
            RuntimeIsolationSupport.CreateBlockedProvider(accountA.Configuration),
            publications,
            CreatePublisher(publications));
    }

    private static AccountRuntimeSet CreateSet(BlockedAccountInputs inputs) =>
        new(
            new ManualTimeProvider(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero)),
            QuotaRefreshPolicy.Default,
            new QuotaProviderCompositionResolver(
            [
                new FixedComposition("provider-a", inputs.ProviderA),
                new FixedComposition("provider-b"),
            ]),
            inputs.Publisher);

    private static Action<QuotaAccountId, QuotaAccountState?, bool> CreatePublisher(
        ConcurrentDictionary<Guid, QuotaAccountState?> publications) =>
        (accountId, state, _) => publications[accountId.Value] = state;

    private sealed record BlockedAccountInputs(
        TestAccount AccountA,
        TestAccount AccountB,
        QuotaRefreshFakeProvider ProviderA,
        ConcurrentDictionary<Guid, QuotaAccountState?> Publications,
        Action<QuotaAccountId, QuotaAccountState?, bool> Publisher);

    internal async Task<BlockedAccountIsolationResult> ExerciseAsync()
    {
        _ = await _set.ActivateAsync(_accountA.Configuration, _accountA.Key);
        _ = await _set.ActivateAsync(_accountB.Configuration, _accountB.Key);
        await _providerA.WaitForCallsAsync(1);
        await TestAccount.WaitForObservationAsync(
            _set,
            new QuotaAccountId(_accountB.Configuration.AccountId));
        return new BlockedAccountIsolationResult(
            _publications[_accountB.Configuration.AccountId]?.Observation is not null,
            _publications[_accountA.Configuration.AccountId]?.Observation is not null);
    }

    public void Dispose()
    {
        _providerA.ReleaseSuccess();
        _set.Dispose();
    }
}

internal sealed record BoundedShutdownResult(bool TimedOut, TimeSpan Elapsed, bool BothStopped);

internal static class BoundedShutdownScenario
{
    internal static async Task<BoundedShutdownResult> RunAsync()
    {
        using var environment = BoundedShutdownEnvironment.Create();
        return await environment.ExerciseAsync();
    }
}

internal sealed class BoundedShutdownEnvironment : IDisposable
{
    private readonly AccountRuntimeSet _set;
    private readonly TestAccount _accountA;
    private readonly TestAccount _accountB;
    private readonly QuotaRefreshFakeProvider _providerA;
    private readonly QuotaRefreshFakeProvider _providerB;

    private BoundedShutdownEnvironment(
        AccountRuntimeSet set,
        TestAccount accountA,
        TestAccount accountB,
        QuotaRefreshFakeProvider providerA,
        QuotaRefreshFakeProvider providerB)
    {
        _set = set;
        _accountA = accountA;
        _accountB = accountB;
        _providerA = providerA;
        _providerB = providerB;
    }

    internal static BoundedShutdownEnvironment Create() => Create(CreateInputs());

    private static BoundedShutdownEnvironment Create(BoundedShutdownInputs inputs) =>
        new(
            CreateSet(inputs.ProviderA, inputs.ProviderB),
            inputs.AccountA,
            inputs.AccountB,
            inputs.ProviderA,
            inputs.ProviderB);

    private static BoundedShutdownInputs CreateInputs()
    {
        var accountA = TestAccount.Create("provider-a", "A");
        var accountB = TestAccount.Create("provider-b", "B");
        return new BoundedShutdownInputs(
            accountA,
            accountB,
            RuntimeIsolationSupport.CreateBlockedProvider(accountA.Configuration),
            RuntimeIsolationSupport.CreateBlockedProvider(accountB.Configuration));
    }

    private sealed record BoundedShutdownInputs(
        TestAccount AccountA,
        TestAccount AccountB,
        QuotaRefreshFakeProvider ProviderA,
        QuotaRefreshFakeProvider ProviderB);

    private static AccountRuntimeSet CreateSet(
        QuotaRefreshFakeProvider providerA,
        QuotaRefreshFakeProvider providerB) =>
        new(
            TimeProvider.System,
            QuotaRefreshPolicy.Default,
            new QuotaProviderCompositionResolver(
            [
                new FixedComposition("provider-a", providerA),
                new FixedComposition("provider-b", providerB),
            ]),
            static (_, _, _) => { });

    internal async Task<BoundedShutdownResult> ExerciseAsync()
    {
        _ = await _set.ActivateAsync(_accountA.Configuration, _accountA.Key);
        _ = await _set.ActivateAsync(_accountB.Configuration, _accountB.Key);
        await _providerA.WaitForCallsAsync(1);
        await _providerB.WaitForCallsAsync(1);
        var started = DateTimeOffset.UtcNow;
        var timedOut = await _set.StopAllAsync().WaitAsync(TimeSpan.FromSeconds(10));
        var elapsed = DateTimeOffset.UtcNow - started;
        var bothStopped =
            _set.TryGet(new QuotaAccountId(_accountA.Configuration.AccountId), out var first) &&
            _set.TryGet(new QuotaAccountId(_accountB.Configuration.AccountId), out var second) &&
            !first.IsEnabled &&
            !second.IsEnabled;
        return new BoundedShutdownResult(timedOut, elapsed, bothStopped);
    }

    public void Dispose()
    {
        _providerA.ReleaseSuccess();
        _providerB.ReleaseSuccess();
        _set.Dispose();
    }
}

internal sealed record RemovedLateReadResult(
    bool RemovalTimedOut,
    bool PublishedAfterRemoval,
    bool SlotReleasedAfterCompletion);

internal static class RemovedLateReadScenario
{
    internal static async Task<RemovedLateReadResult> RunAsync()
    {
        using var environment = RemovedLateReadEnvironment.Create();
        return await environment.ExerciseAsync();
    }
}

internal sealed class RemovedLateReadEnvironment : IDisposable
{
    private readonly AccountRuntimeSet _set;
    private readonly TestAccount _account;
    private readonly QuotaRefreshFakeProvider _provider;
    private readonly ConcurrentDictionary<Guid, QuotaAccountState?> _publications;

    private RemovedLateReadEnvironment(
        AccountRuntimeSet set,
        TestAccount account,
        QuotaRefreshFakeProvider provider,
        ConcurrentDictionary<Guid, QuotaAccountState?> publications)
    {
        _set = set;
        _account = account;
        _provider = provider;
        _publications = publications;
    }

    internal static RemovedLateReadEnvironment Create()
    {
        var account = TestAccount.Create("provider-a", "A");
        var provider = RuntimeIsolationSupport.CreateBlockedProvider(account.Configuration);
        var publications = new ConcurrentDictionary<Guid, QuotaAccountState?>();
        ProviderOperationLimiter? limiter = new(1);
        AccountRuntimeSet? set = null;
        try
        {
            set = new AccountRuntimeSet(
                TimeProvider.System,
                QuotaRefreshPolicy.Default,
                new QuotaProviderCompositionResolver([new FixedComposition("provider-a", provider)]),
                (accountId, state, _) => publications[accountId.Value] = state,
                operationLimiter: limiter);
            limiter = null;
            var environment = new RemovedLateReadEnvironment(set, account, provider, publications);
            set = null;
            return environment;
        }
        finally
        {
            set?.Dispose();
            limiter?.Dispose();
        }
    }

    internal async Task<RemovedLateReadResult> ExerciseAsync()
    {
        var accountId = new QuotaAccountId(_account.Configuration.AccountId);
        _ = await _set.ActivateAsync(_account.Configuration, _account.Key);
        await _provider.WaitForCallsAsync(1);
        var removalTimedOut = await _set.RemoveAsync(accountId);
        var publishedAfterRemoval = _publications[accountId.Value] is not null;
        _provider.ReleaseSuccess();
        var limiter = (ProviderOperationLimiter)_set.OperationLimiter;
        await RuntimeIsolationSupport.WaitUntilAsync(() => limiter.AvailableSlots == 1);
        return new RemovedLateReadResult(
            removalTimedOut,
            _publications[accountId.Value] is not null,
            limiter.AvailableSlots == 1);
    }

    public void Dispose() => _set.Dispose();
}

internal static class RuntimeIsolationSupport
{
    internal static QuotaRefreshFakeProvider CreateBlockedProvider(AccountConfiguration configuration)
    {
        var provider = new QuotaRefreshFakeProvider(
            configuration.CreateQuotaAccount().ProviderId,
            ProviderAgnosticActivationData.CreateObservation(configuration.CreateQuotaAccount()));
        provider.Blocks();
        return provider;
    }

    internal static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 500; attempt++)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(10);
        }

        throw new TimeoutException("The expected retired-read completion was not observed.");
    }
}
