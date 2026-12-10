using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class QuotaRefreshLifetimeTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task DisposeAloneStopsTheLoopAndReleasesTheOwnedResource()
    {
        var (coordinator, provider, owned) = CreateScenario();

        coordinator.Start();
        await provider.WaitForCallsAsync(1);
        coordinator.Dispose();
        provider.ReleaseSuccess();

        await coordinator.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        await WaitForDisposalAsync(owned);
    }

    [Fact]
    public async Task RepeatedStopAfterDisposalKeepsTheTimedOutOutcome()
    {
        var (coordinator, provider, owned) = CreateScenario();

        coordinator.Start();
        await provider.WaitForCallsAsync(1);
        var first = await coordinator.StopAsync(TimeSpan.FromMilliseconds(200));
        Assert.Equal(QuotaRefreshShutdownOutcome.TimedOut, first.Outcome);

        coordinator.Dispose();
        var second = await coordinator.StopAsync(TimeSpan.FromMilliseconds(200));
        var third = await coordinator.StopAsync(TimeSpan.FromMilliseconds(200));

        Assert.Equal(QuotaRefreshShutdownOutcome.TimedOut, second.Outcome);
        Assert.Equal(QuotaRefreshShutdownOutcome.TimedOut, third.Outcome);
        Assert.False(owned.Disposed);

        provider.ReleaseSuccess();
        await coordinator.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        await WaitForDisposalAsync(owned);
    }

    [Fact]
    public async Task RepeatedStopAfterCompletedDisposalStaysCompleted()
    {
        var (coordinator, provider, owned) = CreateScenario();
        provider.ReturnsSuccess();

        coordinator.Start();
        await provider.WaitForCallsAsync(1);
        var first = await coordinator.StopAsync(TimeSpan.FromSeconds(2));
        coordinator.Dispose();
        var second = await coordinator.StopAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(QuotaRefreshShutdownOutcome.Completed, first.Outcome);
        Assert.Equal(QuotaRefreshShutdownOutcome.Completed, second.Outcome);
        await WaitForDisposalAsync(owned);
    }

    [Fact]
    public async Task CancellationKeepsOwnedResourceUntilOutstandingReadFinishes()
    {
        var (coordinator, provider, owned) = CreateScenario();

        coordinator.Start();
        await provider.WaitForCallsAsync(1);
        var stop = await coordinator.StopAsync(TimeSpan.FromMilliseconds(200));

        Assert.Equal(QuotaRefreshShutdownOutcome.TimedOut, stop.Outcome);
        Assert.False(owned.Disposed);

        provider.ReleaseSuccess();
        await coordinator.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        await WaitForDisposalAsync(owned);
    }

    private static async Task WaitForDisposalAsync(TrackingDisposable owned)
    {
        for (var attempt = 0; attempt < 100 && !owned.Disposed; attempt++)
        {
            await Task.Delay(10);
        }

        Assert.True(owned.Disposed);
    }

    private static (QuotaRefreshCoordinator Coordinator, QuotaRefreshFakeProvider Provider, TrackingDisposable Owned) CreateScenario()
    {
        var account = CreateAccount();
        var provider = CreateProvider(account);
        var owned = new TrackingDisposable();
        return (CreateCoordinator(account, provider, owned), provider, owned);
    }

    private static QuotaAccount CreateAccount() =>
        new(
            QuotaAccountId.New(),
            new ProviderId("fake"),
            "Fake account",
            QuotaAuthorizationKind.DelegatedProviderLogin);

    private static QuotaRefreshFakeProvider CreateProvider(QuotaAccount account)
    {
        var provider = new QuotaRefreshFakeProvider(
            account.ProviderId,
            QuotaRefreshObservationFactory.Create(account, Start, QuotaTestShape.Default));
        provider.Blocks();
        return provider;
    }

    private static QuotaRefreshCoordinator CreateCoordinator(
        QuotaAccount account,
        QuotaRefreshFakeProvider provider,
        TrackingDisposable owned) =>
        new(
            account,
            provider,
            new QuotaRefreshCoordinatorOptions
            {
                Policy = new QuotaRefreshPolicy(
                    readTimeout: TimeSpan.FromMilliseconds(50),
                    cleanupGrace: TimeSpan.FromMilliseconds(50)),
                TimeProvider = TimeProvider.System,
                Delay = static (_, cancellationToken) => Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken),
                OwnedResource = owned,
            },
            _ => { });

    private sealed class TrackingDisposable : IDisposable
    {
        internal bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
    }
}
