using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountRuntimeLocalStateTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void BindingFailureSurvivesRepeatedFreshnessReads()
    {
        var published = new List<QuotaAccountState?>();
        using var runtime = AccountRuntimeFactory.Create(
            new ManualTimeProvider(Start),
            QuotaRefreshPolicy.Default,
            new FakeQuotaProviderComposition(),
            (state, _) => published.Add(state));
        runtime.SetLocalAccount(Configuration("Work account"));

        runtime.PublishBindingFailure();

        var first = runtime.GetCurrentState();
        var second = runtime.GetCurrentState();
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(QuotaRefreshStatus.BindingUnavailable, first.Status);
        Assert.Null(first.Failure);
        Assert.Equal(QuotaRefreshStatus.BindingUnavailable, second.Status);
        Assert.Null(second.Failure);
        Assert.True(second.IsSuspended);
    }

    [Fact]
    public void FreshnessSnapshotKeepsStateAndEnablementFromTheSameLifecycle()
    {
        var published = new List<(QuotaAccountState? State, bool IsEnabled)>();
        using var runtime = AccountRuntimeFactory.Create(
            new ManualTimeProvider(Start),
            QuotaRefreshPolicy.Default,
            new FakeQuotaProviderComposition(),
            (state, isEnabled) => published.Add((state, isEnabled)));
        runtime.SetLocalAccount(Configuration("Work account"));
        runtime.PublishBindingFailure();

        var state = runtime.GetCurrentState();

        Assert.NotNull(state);
        Assert.Equal((state, state.IsEnabled), published[^1]);
        Assert.Null(state.RuntimeGeneration);
        Assert.False(state.IsEnabled);
        Assert.Equal(QuotaRefreshStatus.BindingUnavailable, state.Status);
        Assert.True(state.IsSuspended);
        Assert.True(state.LifecycleVersion > 0);
    }

    [Fact]
    public void LocalInvalidationAdvancesTheLifecycleVersion()
    {
        using var runtime = AccountRuntimeFactory.Create(
            new ManualTimeProvider(Start),
            QuotaRefreshPolicy.Default,
            new FakeQuotaProviderComposition(),
            (_, _) => { });
        runtime.SetLocalAccount(Configuration("Work account"));

        var before = runtime.GetCurrentState();
        runtime.PublishBindingFailure();
        var after = runtime.GetCurrentState();
        runtime.PublishBindingFailure();
        var repeated = runtime.GetCurrentState();

        Assert.NotNull(before);
        Assert.NotNull(after);
        Assert.NotNull(repeated);
        Assert.True(after.LifecycleVersion > before.LifecycleVersion);
        Assert.True(repeated.LifecycleVersion > after.LifecycleVersion);
        Assert.False(after.IsEnabled);
    }

    [Fact]
    public void AliasUpdateKeepsTheBindingFailureState()
    {
        var published = new List<QuotaAccountState?>();
        using var runtime = AccountRuntimeFactory.Create(
            new ManualTimeProvider(Start),
            QuotaRefreshPolicy.Default,
            new FakeQuotaProviderComposition(),
            (state, _) => published.Add(state));
        runtime.SetLocalAccount(Configuration("Old alias"));
        runtime.PublishBindingFailure();

        var failed = published[^1];
        UpdateAlias(runtime, "New alias");

        var state = runtime.GetCurrentState();
        Assert.NotNull(state);
        Assert.Equal(state, published[^1]);
        Assert.Equal(failed?.LifecycleVersion, state.LifecycleVersion);
        Assert.Equal("New alias", state.Account.Alias);
        Assert.Equal(QuotaRefreshStatus.BindingUnavailable, state.Status);
        Assert.Null(state.Failure);
    }

    private static void UpdateAlias(AccountRuntime runtime, string alias) =>
        runtime.UpdateAccount(new QuotaAccount(
            new QuotaAccountId(Guid.Parse("11111111-1111-1111-1111-111111111111")),
            new ProviderId("fake"),
            alias,
            QuotaAuthorizationKind.DelegatedProviderLogin));

    private static AccountConfiguration Configuration(string alias) =>
        new()
        {
            AccountId = Guid.Parse("11111111-1111-1111-1111-111111111111"),
            ProviderId = "fake",
            Alias = alias,
            Enabled = true,
            ProviderSettings = new Dictionary<string, string>(StringComparer.Ordinal),
            BindingKeyId = Guid.Parse("22222222-2222-2222-2222-222222222222"),
            BindingFingerprint = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=",
            AuthorizationKind = QuotaAuthorizationKind.DelegatedProviderLogin,
        };
}
