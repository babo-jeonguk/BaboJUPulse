using BaboJUPulse.Core.Notifications;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class QuotaNotificationSourceSetTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly QuotaAccount Account = new(
        new QuotaAccountId(Guid.Parse("11111111-1111-1111-1111-111111111111")),
        new ProviderId("codex"),
        "Work",
        QuotaAuthorizationKind.DelegatedProviderLogin);

    [Fact]
    public void NewerRuntimeGenerationSupersedesOlderContent()
    {
        var sources = new QuotaNotificationSourceSet();
        sources.Publish(Account.AccountId, State(Start.AddMinutes(2), generation: 1), isEnabled: true);

        sources.Publish(Account.AccountId, State(Start, generation: 2), isEnabled: true);

        var source = Assert.Single(sources.ActiveSources);
        Assert.Equal(2, source.State?.RuntimeGeneration);
        Assert.Equal(Start, source.State?.Observation?.ObservedAt);
    }

    [Fact]
    public void SupersededRuntimeGenerationCannotOverwriteNewerContent()
    {
        var sources = new QuotaNotificationSourceSet();
        sources.Publish(Account.AccountId, State(Start, generation: 2), isEnabled: true);
        var current = Assert.Single(sources.ActiveSources);

        sources.Publish(Account.AccountId, State(Start.AddMinutes(2), generation: 1), isEnabled: true);

        var source = Assert.Single(sources.ActiveSources);
        Assert.Same(current, source);
    }

    [Fact]
    public void DisabledPublicationSupersedesOlderEnabledContent()
    {
        var sources = new QuotaNotificationSourceSet();
        sources.Publish(Account.AccountId, State(Start.AddMinutes(2), generation: 1), isEnabled: true);

        sources.Publish(Account.AccountId, State(Start, generation: 1), isEnabled: false);

        var source = Assert.Single(sources.ActiveSources);
        Assert.False(source.IsEnabled);
        Assert.Equal(Start, source.State?.Observation?.ObservedAt);
    }

    [Fact]
    public void ReEnabledPublicationAcceptsRetainedContent()
    {
        var sources = new QuotaNotificationSourceSet();
        sources.Publish(Account.AccountId, State(Start.AddMinutes(2), generation: 1), isEnabled: false);

        sources.Publish(Account.AccountId, State(Start, generation: 1), isEnabled: true);

        var source = Assert.Single(sources.ActiveSources);
        Assert.True(source.IsEnabled);
        Assert.Equal(Start, source.State?.Observation?.ObservedAt);
    }

    [Fact]
    public void AuthoritativeRemovalDropsTheSource()
    {
        var sources = new QuotaNotificationSourceSet();
        sources.Publish(Account.AccountId, State(Start, generation: 1), isEnabled: true);

        sources.Publish(Account.AccountId, state: null, isEnabled: false);

        Assert.Empty(sources.ActiveSources);
        Assert.Equal(0, sources.Count);
    }

    [Fact]
    public void FailureSupersedesEligibleContentWithOlderObservation()
    {
        var sources = new QuotaNotificationSourceSet();
        sources.Publish(Account.AccountId, State(Start.AddMinutes(2), generation: 1), isEnabled: true);

        sources.Publish(
            Account.AccountId,
            State(
                Start,
                generation: 1,
                failure: new QuotaReadFailure(QuotaFailureKind.Transient)),
            isEnabled: true);

        var source = Assert.Single(sources.ActiveSources);
        Assert.NotNull(source.State?.Failure);
    }

    [Fact]
    public void FreshnessInvalidationAtTheSameContentSupersedesEligibleState()
    {
        var sources = new QuotaNotificationSourceSet();
        sources.Publish(Account.AccountId, State(Start, generation: 1), isEnabled: true);

        sources.Publish(Account.AccountId, State(Start, generation: 1, isStale: true), isEnabled: true);

        var source = Assert.Single(sources.ActiveSources);
        Assert.True(source.State?.IsStale);
    }

    [Fact]
    public void EligibleContentAtTheSameTimestampDoesNotResurrectInvalidatedState()
    {
        var sources = new QuotaNotificationSourceSet();
        sources.Publish(Account.AccountId, State(Start, generation: 1, isStale: true), isEnabled: true);

        sources.Publish(Account.AccountId, State(Start, generation: 1), isEnabled: true);

        var source = Assert.Single(sources.ActiveSources);
        Assert.True(source.State?.IsStale);
    }

    [Fact]
    public void OlderEligibleContentDoesNotResurrectAfterFailure()
    {
        var sources = new QuotaNotificationSourceSet();
        sources.Publish(
            Account.AccountId,
            State(
                Start.AddMinutes(2),
                generation: 1,
                failure: new QuotaReadFailure(QuotaFailureKind.Transient)),
            isEnabled: true);

        sources.Publish(Account.AccountId, State(Start, generation: 1), isEnabled: true);

        var source = Assert.Single(sources.ActiveSources);
        Assert.NotNull(source.State?.Failure);
    }

    [Fact]
    public void NewerEligibleContentReplacesOlderContent()
    {
        var sources = new QuotaNotificationSourceSet();
        sources.Publish(Account.AccountId, State(Start, generation: 1), isEnabled: true);

        sources.Publish(Account.AccountId, State(Start.AddMinutes(1), generation: 1), isEnabled: true);

        var source = Assert.Single(sources.ActiveSources);
        Assert.Equal(Start.AddMinutes(1), source.State?.Observation?.ObservedAt);
    }

    [Fact]
    public void DisabledLocalLifecycleStateWithoutGenerationSupersedesEnabledGeneration()
    {
        var sources = new QuotaNotificationSourceSet();
        sources.Publish(Account.AccountId, State(Start.AddMinutes(1), generation: 5), isEnabled: true);

        sources.Publish(
            Account.AccountId,
            State(
                Start,
                generation: null,
                isSuspended: true,
                status: QuotaRefreshStatus.Waiting),
            isEnabled: false);

        var source = Assert.Single(sources.ActiveSources);
        Assert.False(source.IsEnabled);
        Assert.True(source.State?.IsSuspended);
        Assert.Null(source.State?.RuntimeGeneration);
    }

    [Fact]
    public void LocalFailureWithoutGenerationSupersedesEnabledGeneration()
    {
        var sources = new QuotaNotificationSourceSet();
        sources.Publish(Account.AccountId, State(Start.AddMinutes(1), generation: 5), isEnabled: true);

        sources.Publish(
            Account.AccountId,
            State(
                Start,
                generation: null,
                isSuspended: true,
                status: QuotaRefreshStatus.BindingUnavailable),
            isEnabled: true);

        var source = Assert.Single(sources.ActiveSources);
        Assert.True(source.State?.IsSuspended);
        Assert.Equal(QuotaRefreshStatus.BindingUnavailable, source.State?.Status);
    }

    [Fact]
    public void UnannotatedEligiblePublicationCannotOverwriteAGeneration()
    {
        var sources = new QuotaNotificationSourceSet();
        sources.Publish(Account.AccountId, State(Start.AddMinutes(1), generation: 5), isEnabled: true);
        var current = Assert.Single(sources.ActiveSources);

        sources.Publish(Account.AccountId, State(Start.AddMinutes(2), generation: null), isEnabled: true);

        Assert.Same(current, Assert.Single(sources.ActiveSources));
    }

    private static QuotaAccountState State(
        DateTimeOffset observedAt,
        long? generation,
        decimal consumedPercent = 95m,
        bool isStale = false,
        bool isSuspended = false,
        QuotaReadFailure? failure = null,
        QuotaRefreshStatus status = QuotaRefreshStatus.Ready)
    {
        var windows = new[]
        {
            new QuotaWindow(
                "primary",
                "Primary",
                QuotaWindowDirection.Consumed,
                QuotaWindowValueKind.Percent,
                consumedPercent,
                null,
                Start.AddHours(1),
                TimeSpan.FromHours(5)),
        };

        return new QuotaAccountState
        {
            Account = Account,
            Observation = QuotaObservation.WithProviderSource(
                Account,
                new QuotaSource("Fake", "1", QuotaDeliveryMode.OnDemand),
                observedAt,
                observedAt,
                windows,
                bankedResets: null,
                planLabel: null),
            Status = isStale ? QuotaRefreshStatus.Stale : status,
            Failure = failure,
            IsStale = isStale,
            IsSuspended = isSuspended,
            RuntimeGeneration = generation,
        };
    }
}
