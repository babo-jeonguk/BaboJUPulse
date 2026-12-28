using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class QuotaRefreshCorrectnessTests
{
    [Fact]
    public async Task OlderSourceObservationDoesNotReplaceTheRetainedSnapshot()
    {
        using var scenario = new QuotaRefreshScenario(intervalMinutes: 1, minimumManualMinutes: 0);
        scenario.Provider.ReturnsSuccess();
        scenario.StartScenario();
        var first = await scenario.WaitAsync();
        var firstObservedAt = first.Observation?.ObservedAt;
        var publishedBefore = scenario.PublishedCount;
        scenario.Provider.EnqueueObservation(
            QuotaRefreshObservationFactory.Create(
                scenario.Account,
                scenario.Start,
                scenario.Start.AddHours(-1),
                scenario.Start));

        Assert.True(scenario.RequestManual());
        await scenario.Provider.WaitForCallsAsync(2);
        await scenario.WaitForPublishedCountAsync(publishedBefore + 2);

        var state = scenario.GetState();
        Assert.Equal(firstObservedAt, state.Observation?.ObservedAt);
        Assert.Equal(QuotaRefreshStatus.Ready, state.Status);
        await scenario.StopAsync();
    }

    [Fact]
    public async Task OlderObservationAfterTransientFailureClearsFailureState()
    {
        using var scenario = new QuotaRefreshScenario(
            failure: QuotaFailureKind.Transient,
            waitForStatus: QuotaRefreshStatus.TransientFailure,
            intervalMinutes: 1,
            minimumManualMinutes: 0);
        scenario.StartScenario();
        _ = await scenario.WaitAsync();
        scenario.Provider.ReturnsSuccess();
        var publishedBefore = scenario.PublishedCount;
        scenario.Provider.EnqueueObservation(
            QuotaRefreshObservationFactory.Create(
                scenario.Account,
                scenario.Start,
                scenario.Start.AddHours(-1),
                scenario.Start));

        Assert.True(scenario.RequestScheduled());
        await scenario.Provider.WaitForCallsAsync(2);
        await scenario.WaitForPublishedCountAsync(publishedBefore + 2);

        var state = scenario.GetState();
        Assert.Null(state.Failure);
        Assert.True(state.IsStale);
        Assert.Equal(QuotaRefreshStatus.Stale, state.Status);
        await scenario.StopAsync();
    }

    [Fact]
    public async Task CrossAccountObservationFailsClosedAndKeepsThePreviousSnapshot()
    {
        using var scenario = new QuotaRefreshScenario(intervalMinutes: 1, minimumManualMinutes: 0);
        scenario.Provider.ReturnsSuccess();
        scenario.StartScenario();
        var first = await scenario.WaitAsync();
        scenario.Provider.EnqueueObservation(
            QuotaRefreshObservationFactory.Create(
                scenario.Account,
                scenario.Start,
                scenario.Start,
                scenario.Start,
                new QuotaAccount(
                    QuotaAccountId.New(),
                    scenario.Account.ProviderId,
                    scenario.Account.Alias,
                    scenario.Account.AuthorizationKind)));

        Assert.True(scenario.RequestManual());
        await scenario.Provider.WaitForCallsAsync(2);
        var state = await scenario.WaitForStatusAsync(QuotaRefreshStatus.AccountMismatch);

        Assert.Equal(QuotaFailureKind.AccountMismatch, state.Failure?.Kind);
        Assert.Equal(first.Observation?.ObservedAt, state.Observation?.ObservedAt);
        await scenario.StopAsync();
    }

    [Fact]
    public async Task UnexpectedProviderExceptionPublishesATransientFailure()
    {
        using var scenario = new QuotaRefreshScenario();
        scenario.Provider.ThrowsUnexpectedException();
        scenario.StartScenario();

        var state = await scenario.WaitForStatusAsync(QuotaRefreshStatus.TransientFailure);

        Assert.Equal(QuotaFailureKind.Transient, state.Failure?.Kind);
        await scenario.StopAsync();
    }

    [Fact]
    public async Task TimedOutReadBlocksAnotherReadUntilCleanupCompletes()
    {
        using var scenario = new QuotaRefreshScenario(
            waitForStatus: QuotaRefreshStatus.Refreshing,
            intervalMinutes: 1,
            minimumManualMinutes: 0,
            readTimeoutMilliseconds: 50,
            cleanupGraceMilliseconds: 50,
            timeProvider: TimeProvider.System);
        scenario.Provider.Blocks();
        scenario.StartScenario();
        _ = await scenario.WaitAsync();
        await scenario.Provider.WaitForCallsAsync(1);
        await Task.Delay(250);

        Assert.False(scenario.RequestScheduled());
        Assert.Equal(1, scenario.Calls);

        scenario.Provider.ReleaseSuccess();
        await Task.Delay(50);
        await scenario.StopAsync();
    }

    [Fact]
    public async Task SynchronousProviderExceptionPublishesATransientFailure()
    {
        using var scenario = new QuotaRefreshScenario();
        scenario.Provider.ThrowsSynchronously();
        scenario.StartScenario();

        var state = await scenario.WaitForStatusAsync(QuotaRefreshStatus.TransientFailure);

        Assert.Equal(QuotaFailureKind.Transient, state.Failure?.Kind);
        await scenario.StopAsync();
    }

    [Fact]
    public async Task CancellationAfterTimeoutFailureWaitsForTheOutstandingRead()
    {
        using var scenario = new QuotaRefreshScenario(
            waitForStatus: QuotaRefreshStatus.TransientFailure,
            intervalMinutes: 1,
            minimumManualMinutes: 0,
            readTimeoutMilliseconds: 50,
            cleanupGraceMilliseconds: 50,
            timeProvider: TimeProvider.System);
        scenario.Provider.Blocks();
        scenario.StartScenario();
        _ = await scenario.WaitAsync();

        var stopTask = scenario.StopAsync();
        await Task.Delay(100);
        Assert.False(stopTask.IsCompleted);

        scenario.Provider.ReleaseSuccess();
        await stopTask.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task RepeatedStopAndDisposeDoNotTouchADisposedWakeSemaphore()
    {
        var scenario = new QuotaRefreshScenario();
        try
        {
            scenario.Provider.ReturnsSuccess();
            scenario.StartScenario();
            _ = await scenario.WaitAsync();

            await scenario.StopAsync();
            await scenario.StopAsync();
            scenario.Dispose();
            await scenario.StopAsync();

            Assert.False(scenario.PublishedAfterStop);
        }
        finally
        {
            scenario.Dispose();
        }
    }
}
