using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountRuntimeManualAdmissionTests
{
    [Fact]
    public async Task ActivationOfAManualAccountPublishesNotCheckedAndReadsNothing()
    {
        using var fixture = new RuntimeManualFixture();
        await fixture.ActivateAsync();

        var state = fixture.Runtime.GetCurrentState();
        Assert.NotNull(state);
        Assert.Equal(QuotaRefreshStatus.NotChecked, state.Status);
        Assert.True(state.IsExplicitManual);
        Assert.False(state.IsNotificationEligible);
        await fixture.AssertNoCallsAsync();

        Assert.False(fixture.Runtime.TryRequestRefresh(QuotaRefreshTrigger.Startup));
        Assert.False(fixture.Runtime.TryRequestRefresh(QuotaRefreshTrigger.Scheduled));
        Assert.False(fixture.Runtime.TryRequestRefresh(QuotaRefreshTrigger.PopupOpen));
        Assert.False(fixture.Runtime.TryRequestRefresh(QuotaRefreshTrigger.Manual));
        await fixture.AssertNoCallsAsync();
    }

    [Fact]
    public async Task OneManualRequestStartsExactlyOneRead()
    {
        using var fixture = new RuntimeManualFixture();
        await fixture.ActivateAsync();

        var coordinator = fixture.Runtime.ActiveCoordinator;
        Assert.NotNull(coordinator);
        Assert.True(coordinator.Manual.TryRequest());
        await fixture.Provider.WaitForCallsAsync(1);

        var state = await fixture.WaitForObservationAsync();
        Assert.NotNull(state.Observation);
        await fixture.AssertNoAdditionalCallsAsync();
        Assert.Equal(1, fixture.Provider.Calls);
    }

    [Fact]
    public async Task ASecondRequestWhileActiveIsIgnoredAndNotQueued()
    {
        using var fixture = new RuntimeManualFixture();
        fixture.Provider.Blocks();
        await fixture.ActivateAsync();

        var coordinator = fixture.Runtime.ActiveCoordinator;
        Assert.NotNull(coordinator);
        Assert.True(coordinator.Manual.TryRequest());
        Assert.False(coordinator.Manual.TryRequest());
        await fixture.Provider.WaitForCallsAsync(1);
        Assert.False(coordinator.Manual.TryRequest());

        fixture.Provider.ReleaseSuccess();
        await fixture.WaitForObservationAsync();
        await fixture.AssertNoAdditionalCallsAsync();
        Assert.Equal(1, fixture.Provider.Calls);
    }

    [Fact]
    public async Task AStoppedCoordinatorStartsNothing()
    {
        using var fixture = new RuntimeManualFixture();
        await fixture.ActivateAsync();
        var coordinator = fixture.Runtime.ActiveCoordinator;
        Assert.NotNull(coordinator);

        _ = await fixture.Runtime.StopAsync();

        Assert.Null(fixture.Runtime.ActiveCoordinator);
        Assert.False(coordinator.Manual.TryRequest());
        await fixture.AssertNoCallsAsync();
    }

    [Fact]
    public async Task AReplacedCoordinatorStartsNothingAndTheReplacementStartsOneRead()
    {
        using var fixture = new RuntimeManualFixture();
        await fixture.ActivateAsync();
        var oldCoordinator = fixture.Runtime.ActiveCoordinator;
        Assert.NotNull(oldCoordinator);

        await fixture.ActivateAsync();
        var coordinator = fixture.Runtime.ActiveCoordinator;
        Assert.NotNull(coordinator);
        Assert.NotSame(oldCoordinator, coordinator);

        Assert.False(oldCoordinator.Manual.TryRequest());
        await fixture.AssertNoCallsAsync();
        Assert.True(coordinator.Manual.TryRequest());
        await fixture.Provider.WaitForCallsAsync(1);

        var state = await fixture.WaitForObservationAsync();
        Assert.NotNull(state.Observation);
        await fixture.AssertNoAdditionalCallsAsync();
        Assert.Equal(1, fixture.Provider.Calls);
    }
}

internal sealed class RuntimeManualFixture : IDisposable
{
    private readonly ManualTimeProvider _time =
        new(new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero));
    private readonly AccountRuntimeSet _set;
    private readonly TestAccount _account;

    internal RuntimeManualFixture()
    {
        _account = TestAccount.Create("antigravity", "Manual");
        Provider = CreateProvider(_account);
        _set = CreateSet(Provider, _time);
        Runtime = _set.GetOrCreate(_account.Configuration);
    }

    private static QuotaRefreshFakeProvider CreateProvider(TestAccount account)
    {
        var quotaAccount = account.Configuration.CreateQuotaAccount();
        return new QuotaRefreshFakeProvider(
            quotaAccount.ProviderId,
            ProviderAgnosticActivationData.CreateObservation(quotaAccount));
    }

    private static AccountRuntimeSet CreateSet(
        QuotaRefreshFakeProvider provider,
        TimeProvider time) =>
        new(
            time,
            new QuotaRefreshPolicy(minimumManualRefreshAge: TimeSpan.Zero),
            new QuotaProviderCompositionResolver([new ManualComposition(provider)]),
            static (_, _, _) => { });

    internal AccountRuntime Runtime { get; }

    internal QuotaRefreshFakeProvider Provider { get; }

    internal async Task ActivateAsync()
    {
        _ = await Runtime.ActivateAsync(
            _account.Configuration,
            _account.Key,
            CancellationToken.None);
    }

    internal async Task<QuotaAccountState> WaitForObservationAsync()
    {
        for (var attempt = 0; attempt < 500; attempt++)
        {
            var state = Runtime.GetCurrentState();
            if (state?.Observation is not null)
            {
                return state;
            }

            await Task.Delay(10).ConfigureAwait(false);
        }

        throw new TimeoutException("The manual read did not publish an observation.");
    }

    internal async Task AssertNoCallsAsync()
    {
        await Task.Delay(100).ConfigureAwait(false);
        Assert.Equal(0, Provider.Calls);
    }

    internal async Task AssertNoAdditionalCallsAsync()
    {
        var before = Provider.Calls;
        await Task.Delay(100).ConfigureAwait(false);
        Assert.Equal(before, Provider.Calls);
    }

    public void Dispose() => _set.Dispose();
}

internal sealed class ManualComposition : IQuotaProviderComposition, IProviderRefreshPolicy
{
    private readonly QuotaRefreshFakeProvider _provider;

    internal ManualComposition(QuotaRefreshFakeProvider provider)
    {
        _provider = provider;
        ProviderId = provider.ProviderId;
    }

    public ProviderId ProviderId { get; }

    public QuotaRefreshCapability GetRefreshCapability(AccountConfiguration configuration)
    {
        _ = configuration;
        return QuotaRefreshCapability.ExplicitManual;
    }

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
        _ = configuration;
        _ = bindingVerifier;
        return _provider;
    }
}
