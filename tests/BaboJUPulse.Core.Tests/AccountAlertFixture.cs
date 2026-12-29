using System.Collections.Concurrent;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

/// <summary>
/// One Account with two low windows in a real runtime set, read by the alert delivery. The
/// second window waits for the global interval after the first alert.
/// </summary>
internal sealed class AccountAlertFixture : IDisposable
{
    private readonly TestAccount _account = TestAccount.Create("fake", "Work");
    private readonly QuotaAccountId _accountId;
    private readonly AccountRuntimeSet _set;
    private readonly NotificationDeliveryHarness _alerts;
    private readonly bool _explicitManual;

    internal AccountAlertFixture(bool explicitManual = false)
    {
        _explicitManual = explicitManual;
        var account = _account.Configuration.CreateQuotaAccount();
        _accountId = account.AccountId;
        _alerts = new NotificationDeliveryHarness(tryReadQuota: TryReadCurrentState);
        Provider = AccountAlertRuntimes.CreateLowProvider(_alerts, account);
        _set = AccountAlertRuntimes.Create(
            AccountAlertRuntimes.CreateComposition(Provider, explicitManual),
            Publications);
    }

    internal QuotaRefreshFakeProvider Provider { get; }

    internal PublicationHold Publications { get; } = new();

    internal AccountRuntime Runtime => _set.GetOrCreate(_account.Configuration);

    /// <summary>Activates the Account and waits until its low state is current.</summary>
    internal async Task ActivateAsync()
    {
        var runtime = Runtime;
        await BoundedWait.ForAsync(
            runtime.ActivateAsync(_account.Configuration, _account.Key, CancellationToken.None),
            "the account activation");
        if (_explicitManual)
        {
            Assert.True(runtime.TryRequestRowRefresh(out _));
        }

        _ = await RuntimeManualWaits.WaitForObservationAsync(runtime);
    }

    internal async Task RemoveAsync() =>
        Assert.False(await BoundedWait.ForAsync(_set.RemoveAsync(_accountId), "the account removal"));

    /// <summary>Evaluates and returns how many alerts were raised.</summary>
    internal int Evaluate() => _alerts.Evaluate();

    internal int EvaluateAfterTheInterval() => _alerts.EvaluateAfter(30);

    public void Dispose()
    {
        Publications.ReleaseAll();
        _set.Dispose();
    }

    private bool TryReadCurrentState(QuotaAccountId accountId, out QuotaAccountState? state) =>
        _set.TryReadCurrentState(accountId, out state);
}

internal static class AccountAlertRuntimes
{
    /// <summary>Names the Account to the alerts and makes it read as low.</summary>
    internal static QuotaRefreshFakeProvider CreateLowProvider(
        NotificationDeliveryHarness alerts,
        QuotaAccount account)
    {
        alerts.SetQuota(account, generation: null, ("5h", 95m), ("Weekly", 94m));
        var observation = alerts.Quotas[account.AccountId]?.Observation;
        Assert.NotNull(observation);
        return new QuotaRefreshFakeProvider(account.ProviderId, observation);
    }

    internal static IQuotaProviderComposition CreateComposition(
        QuotaRefreshFakeProvider provider,
        bool explicitManual) =>
        explicitManual
            ? new ManualComposition(provider.ProviderId.Value, () => provider)
            : new FakeQuotaProviderComposition { ProviderFactory = (_, _) => provider };

    internal static AccountRuntimeSet Create(
        IQuotaProviderComposition composition,
        PublicationHold publications) =>
        new(
            new ManualTimeProvider(NotificationDeliveryHarness.Start),
            new QuotaRefreshPolicy(minimumManualRefreshAge: TimeSpan.Zero),
            new QuotaProviderCompositionResolver([composition]),
            (_, state, isEnabled) => publications.Pass(state, isEnabled));
}

/// <summary>
/// Holds publications where the tray would only mark the Account as changed, so a test can act
/// while the runtime is in the middle of one.
/// </summary>
internal sealed class PublicationHold
{
    private readonly ConcurrentDictionary<bool, HeldPublication> _next = new();
    private readonly ConcurrentBag<HeldPublication> _all = [];

    /// <summary>Holds the next <c>Ready</c> state, or the next disabled one, until its release.</summary>
    internal HeldPublication HoldNext(bool isEnabled)
    {
        var held = new HeldPublication();
        _all.Add(held);
        _next[isEnabled] = held;
        return held;
    }

    internal void ReleaseAll()
    {
        foreach (var held in _all)
        {
            held.Release();
        }
    }

    internal void Pass(QuotaAccountState? state, bool isEnabled)
    {
        if ((!isEnabled || state?.Status == QuotaRefreshStatus.Ready) &&
            _next.TryRemove(isEnabled, out var held))
        {
            held.Pass();
        }
    }
}

internal sealed class HeldPublication
{
    private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly object _gate = new();
    private bool _released;

    internal Task WaitUntilReachedAsync() => BoundedWait.ForAsync(_reached.Task, "the held publication");

    internal void Release()
    {
        lock (_gate)
        {
            _released = true;
            Monitor.PulseAll(_gate);
        }
    }

    internal void Pass()
    {
        _reached.SetResult();
        lock (_gate)
        {
            while (!_released)
            {
                Assert.True(Monitor.Wait(_gate, TimeSpan.FromSeconds(30)));
            }
        }
    }
}
