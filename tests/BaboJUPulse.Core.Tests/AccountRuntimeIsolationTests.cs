using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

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
        Assert.True(result.ConcurrentTimers >= 3);
        Assert.True(result.AllStopped);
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

internal sealed record BoundedShutdownResult(bool TimedOut, bool AllStopped, int ConcurrentTimers);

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
    private readonly BoundedShutdownInputs _inputs;
    private readonly ManualTimeProvider _time;

    private BoundedShutdownEnvironment(
        AccountRuntimeSet set,
        BoundedShutdownInputs inputs,
        ManualTimeProvider time)
    {
        _set = set;
        _inputs = inputs;
        _time = time;
    }

    internal static BoundedShutdownEnvironment Create() => Create(CreateInputs());

    private static BoundedShutdownEnvironment Create(BoundedShutdownInputs inputs)
    {
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
        return new BoundedShutdownEnvironment(CreateSet(inputs, time), inputs, time);
    }

    private static BoundedShutdownInputs CreateInputs()
    {
        var accounts = new[]
        {
            TestAccount.Create("provider-a", "A"),
            TestAccount.Create("provider-b", "B"),
            TestAccount.Create("provider-c", "C"),
        };
        var providers = accounts
            .Select(account => RuntimeIsolationSupport.CreateBlockedProvider(account.Configuration))
            .ToArray();
        return new BoundedShutdownInputs(accounts, providers);
    }

    private sealed record BoundedShutdownInputs(
        TestAccount[] Accounts,
        QuotaRefreshFakeProvider[] Providers);

    private static AccountRuntimeSet CreateSet(
        BoundedShutdownInputs inputs,
        TimeProvider time) =>
        new(
            time,
            CreatePolicy(),
            new QuotaProviderCompositionResolver(
                inputs.Accounts.Select((account, index) =>
                    new FixedComposition(account.Configuration.ProviderId, inputs.Providers[index]))),
            static (_, _, _) => { });

    private static QuotaRefreshPolicy CreatePolicy() =>
        new(cleanupGrace: TimeSpan.FromMilliseconds(100));

    internal async Task<BoundedShutdownResult> ExerciseAsync()
    {
        await StartAccountsAsync();
        var stopTask = _set.StopAllAsync();
        await RuntimeIsolationSupport.WaitUntilAsync(
            () => _time.CountPendingTimers(TimeSpan.FromSeconds(2)) >= _inputs.Providers.Length);
        var concurrentTimers = _time.CountPendingTimers(TimeSpan.FromSeconds(2));
        _time.Advance(TimeSpan.FromSeconds(2));
        var timedOut = await stopTask.WaitAsync(TimeSpan.FromSeconds(10));
        return new BoundedShutdownResult(timedOut, AllStopped(), concurrentTimers);
    }

    private async Task StartAccountsAsync()
    {
        foreach (var account in _inputs.Accounts)
        {
            _ = await _set.ActivateAsync(account.Configuration, account.Key);
        }

        foreach (var provider in _inputs.Providers)
        {
            await provider.WaitForCallsAsync(1);
        }
    }

    private bool AllStopped() =>
        _inputs.Accounts.All(account =>
            _set.TryGet(new QuotaAccountId(account.Configuration.AccountId), out var runtime) &&
            !runtime.IsEnabled);

    public void Dispose()
    {
        foreach (var provider in _inputs.Providers)
        {
            provider.ReleaseSuccess();
        }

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

    internal static async Task WaitUntilAsync(
        Func<bool> condition,
        [CallerArgumentExpression(nameof(condition))] string expression = "")
    {
        for (var attempt = 0; attempt < 500; attempt++)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(10);
        }

        throw new TimeoutException($"Not observed within five seconds: {expression}");
    }
}
