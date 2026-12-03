using System.Collections.Concurrent;
using System.Security.Cryptography;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountRuntimeSetTests
{
    [Fact]
    public async Task TwoAccountsPublishIndependentlyAndRemovingOneDoesNotTouchTheOther()
    {
        var result = await AccountRuntimeIsolationScenario.RunAsync();

        Assert.True(result.FirstObserved);
        Assert.True(result.SecondObserved);
        Assert.False(result.FirstStillPublished);
        Assert.True(result.SecondStillEnabled);
    }

    [Fact]
    public async Task ProviderOperationLimiterReleasesSlotsOnlyOnCompletion()
    {
        using var limiter = new ProviderOperationLimiter(2);
        using var first = await limiter.AcquireAsync(CancellationToken.None);
        using var second = await limiter.AcquireAsync(CancellationToken.None);
        var waiting = limiter.AcquireAsync(CancellationToken.None);

        Assert.False(waiting.IsCompleted);
        first.Dispose();
        using var third = await waiting.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.True(waiting.IsCompleted);
        _ = second;
        _ = third;
    }

    [Fact]
    public async Task CoordinatorKeepsItsSlotAfterAReadTimesOutUntilTheReadCompletes()
    {
        var result = await ProviderLeaseScenario.RunAsync();

        Assert.True(result.SlotHeldDuringRead);
        Assert.True(result.SlotHeldAfterTimeout);
        Assert.True(result.SlotReleasedAfterCompletion);
    }

    [Fact]
    public async Task LateLeaseReleaseAfterDisposalDoesNotFault()
    {
        var limiter = new ProviderOperationLimiter(1);
        var lease = await limiter.AcquireAsync(CancellationToken.None);
        limiter.Dispose();

        lease.Dispose();
        limiter.Dispose();
        await Assert.ThrowsAsync<ObjectDisposedException>(
            () => limiter.AcquireAsync(CancellationToken.None));
    }

    [Fact]
    public async Task LateLifecycleGateReleaseAfterSetDisposalDoesNotFault()
    {
        using var set = CreateEmptySet();
        var accountId = new QuotaAccountId(Guid.NewGuid());
        var gate = set.GetLifecycleGate(accountId);
        await gate.WaitAsync(CancellationToken.None);

        set.Dispose();
        gate.Release();

        Assert.Throws<ObjectDisposedException>(
            () => set.GetLifecycleGate(accountId));
    }

    [Fact]
    public async Task StopAllClosesAdmissionBeforeTeardown()
    {
        using var set = CreateEmptySet();

        var timedOut = await set.StopAllAsync();

        Assert.False(timedOut);
        Assert.Throws<ObjectDisposedException>(
            () => set.GetLifecycleGate(new QuotaAccountId(Guid.NewGuid())));
        Assert.Throws<ObjectDisposedException>(
            () => set.GetOrCreate(TestAccount.Create("fake", "late").Configuration));
    }

    private static AccountRuntimeSet CreateEmptySet() =>
        new(
            new ManualTimeProvider(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero)),
            QuotaRefreshPolicy.Default,
            new QuotaProviderCompositionResolver([new FixedComposition("fake")]),
            static (_, _, _) => { });
}

internal sealed record ProviderLeaseResult(
    bool SlotHeldDuringRead,
    bool SlotHeldAfterTimeout,
    bool SlotReleasedAfterCompletion);

internal static class ProviderLeaseScenario
{
    internal static async Task<ProviderLeaseResult> RunAsync()
    {
        using var environment = ProviderLeaseEnvironment.Create();
        return await environment.ExerciseAsync();
    }
}

internal sealed class ProviderLeaseEnvironment : IDisposable
{
    private readonly QuotaRefreshFakeProvider _provider;
    private readonly ProviderOperationLimiter _limiter;
    private readonly QuotaRefreshCoordinator _coordinator;

    private ProviderLeaseEnvironment(
        QuotaRefreshFakeProvider provider,
        ProviderOperationLimiter limiter,
        QuotaRefreshCoordinator coordinator)
    {
        _provider = provider;
        _limiter = limiter;
        _coordinator = coordinator;
    }

    internal static ProviderLeaseEnvironment Create()
    {
        var account = ProviderAgnosticActivationData.CreateAccount();
        var provider = CreateProvider(account);
        var limiter = new ProviderOperationLimiter(1);
        var coordinator = CreateCoordinator(account, provider, limiter);
        return new ProviderLeaseEnvironment(provider, limiter, coordinator);
    }

    private static QuotaRefreshFakeProvider CreateProvider(QuotaAccount account)
    {
        var provider = new QuotaRefreshFakeProvider(
            account.ProviderId,
            ProviderAgnosticActivationData.CreateObservation(account));
        provider.Blocks();
        return provider;
    }

    private static QuotaRefreshCoordinator CreateCoordinator(
        QuotaAccount account,
        QuotaRefreshFakeProvider provider,
        ProviderOperationLimiter limiter) =>
        new(
            account,
            provider,
            new QuotaRefreshPolicy(
                readTimeout: TimeSpan.FromMilliseconds(50),
                cleanupGrace: TimeSpan.FromMilliseconds(20)),
            TimeProvider.System,
            static _ => { },
            acquireOperationLease: limiter.AcquireAsync);

    internal async Task<ProviderLeaseResult> ExerciseAsync()
    {
        _coordinator.Start();
        await _provider.WaitForCallsAsync(1);
        var heldDuringRead = _limiter.AvailableSlots == 0;
        await WaitUntilAsync(() => _coordinator.GetState().Failure is not null);
        var heldAfterTimeout = _limiter.AvailableSlots == 0;
        _provider.ReleaseSuccess();
        await WaitUntilAsync(() => _limiter.AvailableSlots == 1);
        return new ProviderLeaseResult(heldDuringRead, heldAfterTimeout, true);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 500; attempt++)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(10);
        }

        throw new TimeoutException("The expected provider lease state was not reached.");
    }

    public void Dispose()
    {
        _ = _coordinator.StopAsync(TimeSpan.FromSeconds(1));
        _coordinator.Dispose();
        _limiter.Dispose();
    }
}

internal sealed record AccountRuntimeIsolationResult(
    bool FirstObserved,
    bool SecondObserved,
    bool FirstStillPublished,
    bool SecondStillEnabled);

internal static class AccountRuntimeIsolationScenario
{
    internal static async Task<AccountRuntimeIsolationResult> RunAsync()
    {
        var environment = IsolationEnvironment.Create();
        try
        {
            return await environment.ExerciseAsync();
        }
        finally
        {
            environment.Dispose();
        }
    }
}

internal sealed class IsolationEnvironment : IDisposable
{
    private readonly AccountRuntimeSet _set;
    private readonly TestAccount _first;
    private readonly TestAccount _second;

    private IsolationEnvironment(
        AccountRuntimeSet set,
        TestAccount first,
        TestAccount second)
    {
        _set = set;
        _first = first;
        _second = second;
    }

    internal static IsolationEnvironment Create()
    {
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
        var publications = new ConcurrentDictionary<Guid, QuotaAccountState?>();
        var first = TestAccount.Create("provider-a", "First");
        var second = TestAccount.Create("provider-b", "Second");
        var set = new AccountRuntimeSet(
            time,
            QuotaRefreshPolicy.Default,
            new QuotaProviderCompositionResolver(
            [
                new FixedComposition("provider-a"),
                new FixedComposition("provider-b"),
            ]),
            (accountId, state, _) => publications[accountId.Value] = state);
        return new IsolationEnvironment(set, first, second)
        {
            Publications = publications,
        };
    }

    private ConcurrentDictionary<Guid, QuotaAccountState?> Publications { get; init; } = new();

    internal async Task<AccountRuntimeIsolationResult> ExerciseAsync()
    {
        var firstId = new QuotaAccountId(_first.Configuration.AccountId);
        var secondId = new QuotaAccountId(_second.Configuration.AccountId);
        _ = await _set.ActivateAsync(_first.Configuration, _first.Key);
        _ = await _set.ActivateAsync(_second.Configuration, _second.Key);
        await TestAccount.WaitForObservationAsync(_set, firstId);
        await TestAccount.WaitForObservationAsync(_set, secondId);

        var firstObserved = Publications[firstId.Value]?.Observation is not null;
        var secondObserved = Publications[secondId.Value]?.Observation is not null;
        _ = await _set.RemoveAsync(firstId);
        var firstStillPublished = Publications[firstId.Value] is not null;
        var secondStillEnabled = _set.TryGet(secondId, out var remaining) && remaining.IsEnabled;
        return new AccountRuntimeIsolationResult(
            firstObserved,
            secondObserved,
            firstStillPublished,
            secondStillEnabled);
    }

    public void Dispose() => _set.Dispose();
}

internal sealed record TestAccount(AccountConfiguration Configuration, byte[] Key)
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    internal static TestAccount Create(string providerId, string alias)
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var material = QuotaBindingMaterial.FromStableParts(providerId, alias);
        return new TestAccount(
            new AccountConfiguration
            {
                AccountId = Guid.NewGuid(),
                ProviderId = providerId,
                Alias = alias,
                Enabled = true,
                ProviderSettings = new Dictionary<string, string>(StringComparer.Ordinal),
                BindingKeyId = Guid.NewGuid(),
                BindingFingerprint = QuotaBindingFingerprint.Create(key, material),
                AuthorizationKind = QuotaAuthorizationKind.DelegatedProviderLogin,
                LastVerifiedAt = Start,
            },
            key);
    }

    internal static async Task WaitForObservationAsync(
        AccountRuntimeSet set,
        QuotaAccountId accountId)
    {
        for (var attempt = 0; attempt < 500; attempt++)
        {
            if (set.TryGet(accountId, out var runtime) &&
                runtime.GetCurrentState()?.Observation is not null)
            {
                return;
            }

            await Task.Delay(10);
        }

        throw new TimeoutException("The expected account observation was not published.");
    }
}

internal sealed class FixedComposition : IQuotaProviderComposition
{
    private readonly IQuotaProvider? _provider;

    internal FixedComposition(string providerId, IQuotaProvider? provider = null)
    {
        ProviderId = new ProviderId(providerId);
        _provider = provider;
    }

    public ProviderId ProviderId { get; }

    public Task<QuotaEnrollmentResult> EnrollAsync(
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken)
    {
        _ = request;
        _ = cancellationToken;
        return Task.FromResult(QuotaEnrollmentResult.Failed(
            new QuotaReadFailure(QuotaFailureKind.Unsupported)));
    }

    public IQuotaProvider CreateProvider(
        AccountConfiguration configuration,
        IQuotaBindingVerifier bindingVerifier)
    {
        _ = bindingVerifier;
        var account = configuration.CreateQuotaAccount();
        return _provider ?? new FixedTestQuotaProvider(
            account.ProviderId,
            ProviderAgnosticActivationData.CreateObservation(account));
    }
}
