using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AntigravityLifecycleTests
{
    [Fact]
    public async Task RealCompositionEnrollsWaitsForDataAndPreservesValueAgeAcrossRestart()
    {
        using var fixture = new AntigravityCompositionFixture();
        var enrollment = await fixture.EnrollAsync();
        var configuration = await fixture.LoadConfigurationAsync();
        Assert.True(enrollment.IsSuccess);
        Assert.NotNull(configuration);
        Assert.Equal(
            QuotaRefreshStatus.WaitingForData,
            (await fixture.Probe.WaitForStatusAsync(QuotaRefreshStatus.WaitingForData)).Status);

        var ready = await fixture.WriteDataAndRefreshAsync(configuration);
        Assert.Equal(QuotaRefreshStatus.Ready, ready.Status);
        Assert.Equal(2, ready.Observation?.Windows.Count);
        Assert.Equal("Pro", ready.Observation?.PlanLabel);
        var contentAge = ready.Observation?.ObservedAt;

        fixture.Time.Advance(TimeSpan.FromMinutes(5));
        var restarted = await fixture.RestartAndWaitAsync(configuration);

        Assert.Equal(QuotaRefreshStatus.Ready, restarted.Status);
        Assert.Equal(contentAge, restarted.Observation?.ObservedAt);
        Assert.False(restarted.IsStale);
    }

    [Fact]
    public async Task MissingIdentityStateIsDistinctFromMismatchInTheSharedRuntime()
    {
        using var fixture = new AntigravityCompositionFixture();
        var result = await fixture.EnrollAsync();
        var configuration = await fixture.LoadConfigurationAsync();
        Assert.True(result.IsSuccess);
        Assert.NotNull(configuration);
        _ = await fixture.Probe.WaitForStatusAsync(QuotaRefreshStatus.WaitingForData);

        await fixture.WritePayloadAsync(configuration, """{"email":null,"quota":{}}""");
        Assert.True(fixture.RequestManualRefresh());

        var state = await fixture.Probe.WaitForStatusAsync(QuotaRefreshStatus.IdentityUnavailable);
        Assert.False(state.IsSuspended);
        Assert.Equal(QuotaFailureKind.IdentityUnavailable, state.Failure?.Kind);
    }
}
