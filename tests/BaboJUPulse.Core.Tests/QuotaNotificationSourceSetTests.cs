using BaboJUPulse.Core.Accounts;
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
    public void IneligibleManualSourceCannotSurviveAsNotificationEvidence()
    {
        var sources = new QuotaNotificationSourceSet();
        sources.Publish(Account.AccountId, State(Start, generation: 1), isEnabled: true);

        sources.Publish(
            Account.AccountId,
            State(Start, generation: 1) with { IsNotificationEligible = false },
            isEnabled: true);

        var source = Assert.Single(sources.ActiveSources);
        var state = source.State;
        Assert.NotNull(state);
        Assert.False(state.IsNotificationEligible);
        Assert.False(QuotaNotificationLookup.IsEligible(state));
    }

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
    public void ReEnabledPublicationRequiresANewerGenerationAndAcceptsRetainedContent()
    {
        var sources = new QuotaNotificationSourceSet();
        sources.Publish(
            Account.AccountId,
            State(Start.AddMinutes(2), generation: 1, lifecycleVersion: 1),
            isEnabled: false);

        sources.Publish(
            Account.AccountId,
            State(Start, generation: 1, lifecycleVersion: 1),
            isEnabled: true);
        Assert.False(Assert.Single(sources.ActiveSources).IsEnabled);

        sources.Publish(
            Account.AccountId,
            State(Start, generation: 2, lifecycleVersion: 2),
            isEnabled: true);

        var source = Assert.Single(sources.ActiveSources);
        Assert.True(source.IsEnabled);
        Assert.Equal(2, source.State?.RuntimeGeneration);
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
        Assert.Equal(5, source.State?.RuntimeGeneration);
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

    [Fact]
    public void LocalDisableThenRetiredGenerationCannotResurrect()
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
        sources.Publish(Account.AccountId, State(Start.AddMinutes(2), generation: 4), isEnabled: true);

        var source = Assert.Single(sources.ActiveSources);
        Assert.False(source.IsEnabled);
        Assert.Equal(5, source.State?.RuntimeGeneration);
        Assert.True(source.State?.IsSuspended);
    }

    [Fact]
    public void LocalFailureThenRetiredGenerationCannotResurrect()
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
        sources.Publish(Account.AccountId, State(Start.AddMinutes(2), generation: 4), isEnabled: true);

        var source = Assert.Single(sources.ActiveSources);
        Assert.True(source.State?.IsSuspended);
        Assert.Equal(QuotaRefreshStatus.BindingUnavailable, source.State?.Status);
        Assert.Equal(5, source.State?.RuntimeGeneration);
    }

    [Fact]
    public void StaleEnabledSnapshotCannotResurrectAfterALocalDisable()
    {
        var sources = new QuotaNotificationSourceSet();
        sources.Publish(
            Account.AccountId,
            State(Start.AddMinutes(1), generation: 5, lifecycleVersion: 5),
            isEnabled: true);
        sources.Publish(
            Account.AccountId,
            State(
                Start,
                generation: null,
                lifecycleVersion: 6,
                isSuspended: true,
                status: QuotaRefreshStatus.Waiting),
            isEnabled: false);

        // An in-flight freshness read captured before the disable carries version 5 even
        // though its content time is later. It must not turn the Account back on.
        sources.Publish(
            Account.AccountId,
            State(Start.AddMinutes(2), generation: 5, lifecycleVersion: 5),
            isEnabled: true);

        var source = Assert.Single(sources.ActiveSources);
        Assert.False(source.IsEnabled);
        Assert.Equal(6, source.State?.LifecycleVersion);
    }

    [Fact]
    public void StaleEnabledSnapshotCannotResurrectAfterALocalFailure()
    {
        var sources = new QuotaNotificationSourceSet();
        sources.Publish(
            Account.AccountId,
            State(Start.AddMinutes(2), generation: 5, lifecycleVersion: 5),
            isEnabled: true);
        sources.Publish(
            Account.AccountId,
            State(
                Start,
                generation: null,
                lifecycleVersion: 6,
                isSuspended: true,
                status: QuotaRefreshStatus.BindingUnavailable),
            isEnabled: true);

        // The delayed read still looks newer by content time, but its lifecycle version was
        // captured before the local failure. Version ordering rejects it.
        sources.Publish(
            Account.AccountId,
            State(Start.AddMinutes(2), generation: 5, lifecycleVersion: 5),
            isEnabled: true);

        var source = Assert.Single(sources.ActiveSources);
        Assert.True(source.State?.IsSuspended);
        Assert.Equal(QuotaRefreshStatus.BindingUnavailable, source.State?.Status);
        Assert.Equal(6, source.State?.LifecycleVersion);
    }

    [Fact]
    public void RemovalRetainsGenerationFenceAndAcceptsOnlyANewerGeneration()
    {
        var sources = new QuotaNotificationSourceSet();
        sources.Publish(
            Account.AccountId,
            State(Start.AddMinutes(1), generation: 5, lifecycleVersion: 6),
            isEnabled: true);

        sources.Publish(Account.AccountId, state: null, isEnabled: false);
        sources.Publish(Account.AccountId, State(Start.AddMinutes(2), generation: 4), isEnabled: true);

        Assert.Empty(sources.ActiveSources);

        sources.Publish(Account.AccountId, State(Start, generation: 6), isEnabled: true);

        var source = Assert.Single(sources.ActiveSources);
        Assert.Equal(6, source.State?.RuntimeGeneration);
        Assert.Equal(Start, source.State?.Observation?.ObservedAt);
    }

    [Fact]
    public void ReplacementGenerationStartsANewLifecycleVersionBaseline()
    {
        var sources = new QuotaNotificationSourceSet();
        sources.Publish(
            Account.AccountId,
            State(Start.AddMinutes(1), generation: 5, lifecycleVersion: 6),
            isEnabled: true);
        sources.Publish(Account.AccountId, state: null, isEnabled: false);

        // A new AccountRuntime has its own lifecycle counter, so its lower version must not
        // be compared with the retired runtime's larger value once the generation advances.
        sources.Publish(
            Account.AccountId,
            State(Start, generation: 6, lifecycleVersion: 2),
            isEnabled: true);

        var source = Assert.Single(sources.ActiveSources);
        Assert.Equal(6, source.State?.RuntimeGeneration);
        Assert.Equal(2, source.State?.LifecycleVersion);

        sources.Publish(
            Account.AccountId,
            State(Start.AddSeconds(1), generation: 6, lifecycleVersion: 2),
            isEnabled: true);
        Assert.Equal(Start.AddSeconds(1), Assert.Single(sources.ActiveSources).State?.Observation?.ObservedAt);

        sources.Publish(
            Account.AccountId,
            State(Start.AddMinutes(3), generation: 5, lifecycleVersion: 7),
            isEnabled: true);
        Assert.Equal(6, Assert.Single(sources.ActiveSources).State?.RuntimeGeneration);
    }

    [Fact]
    public void SameGenerationReEnableRequiresANewerLifecycleVersion()
    {
        var sources = new QuotaNotificationSourceSet();
        sources.Publish(
            Account.AccountId,
            State(Start, generation: 5, lifecycleVersion: 5),
            isEnabled: true);
        sources.Publish(
            Account.AccountId,
            State(
                Start,
                generation: 5,
                lifecycleVersion: 6,
                isSuspended: true,
                status: QuotaRefreshStatus.Waiting),
            isEnabled: false);

        sources.Publish(
            Account.AccountId,
            State(Start, generation: 5, lifecycleVersion: 5),
            isEnabled: true);
        Assert.False(Assert.Single(sources.ActiveSources).IsEnabled);

        sources.Publish(
            Account.AccountId,
            State(Start, generation: 5, lifecycleVersion: 7),
            isEnabled: true);
        Assert.True(Assert.Single(sources.ActiveSources).IsEnabled);
    }

    [Fact]
    public void GenuineSameGenerationRecoveryWithANewerReceiptBecomesEligible()
    {
        var sources = new QuotaNotificationSourceSet();
        sources.Publish(Account.AccountId, State(Start, generation: 5), isEnabled: true);
        sources.Publish(
            Account.AccountId,
            State(
                Start,
                generation: null,
                isSuspended: true,
                status: QuotaRefreshStatus.BindingUnavailable),
            isEnabled: true);

        sources.Publish(
            Account.AccountId,
            State(Start, generation: 5, acquiredAt: Start.AddSeconds(1)),
            isEnabled: true);

        var source = Assert.Single(sources.ActiveSources);
        Assert.True(source.IsEnabled);
        Assert.Equal(5, source.State?.RuntimeGeneration);
        Assert.Equal(Start, source.State?.Observation?.ObservedAt);
    }

    [Fact]
    public void IdenticalEvidenceAtTheSameReceiptDoesNotResurrectInvalidation()
    {
        var sources = new QuotaNotificationSourceSet();
        sources.Publish(Account.AccountId, State(Start, generation: 5), isEnabled: true);
        sources.Publish(
            Account.AccountId,
            State(Start, generation: 5, isStale: true),
            isEnabled: true);

        sources.Publish(Account.AccountId, State(Start, generation: 5), isEnabled: true);

        var source = Assert.Single(sources.ActiveSources);
        Assert.True(source.State?.IsStale);
    }

    [Fact]
    public void SiblingAccountFencesAreIndependent()
    {
        var sibling = new QuotaAccount(
            new QuotaAccountId(Guid.Parse("22222222-2222-2222-2222-222222222222")),
            new ProviderId("codex"),
            "Sibling",
            QuotaAuthorizationKind.DelegatedProviderLogin);
        var sources = new QuotaNotificationSourceSet();
        sources.Publish(Account.AccountId, State(Start.AddMinutes(1), generation: 5), isEnabled: true);
        sources.Publish(sibling.AccountId, StateFor(sibling, Start.AddMinutes(1), generation: 1), isEnabled: true);

        sources.Publish(Account.AccountId, state: null, isEnabled: false);
        sources.Publish(Account.AccountId, State(Start.AddMinutes(2), generation: 4), isEnabled: true);

        var current = Assert.Single(sources.ActiveSources);
        Assert.Equal(sibling.AccountId, current.Account.AccountId);
        Assert.Equal(1, current.State?.RuntimeGeneration);
    }

    [Fact]
    public void RetainedGenerationFencesAreBounded()
    {
        var sources = new QuotaNotificationSourceSet();

        for (var index = 0; index < ProviderEnrollmentPolicy.MaximumAccounts + 8; index++)
        {
            var account = new QuotaAccount(
                new QuotaAccountId(Guid.NewGuid()),
                new ProviderId("codex"),
                $"Account {index}",
                QuotaAuthorizationKind.DelegatedProviderLogin);
            sources.Publish(account.AccountId, StateFor(account, Start, generation: index + 1), isEnabled: true);
            sources.Publish(account.AccountId, state: null, isEnabled: false);
        }

        Assert.Empty(sources.ActiveSources);
        Assert.True(sources.RetainedGenerationCount <= ProviderEnrollmentPolicy.MaximumAccounts);
    }

    private static QuotaAccountState State(
        DateTimeOffset observedAt,
        long? generation,
        decimal consumedPercent = 95m,
        bool isStale = false,
        bool isSuspended = false,
        QuotaReadFailure? failure = null,
        QuotaRefreshStatus status = QuotaRefreshStatus.Ready,
        DateTimeOffset? acquiredAt = null,
        long lifecycleVersion = 0) =>
        StateFor(
            Account,
            observedAt,
            generation,
            consumedPercent,
            isStale,
            isSuspended,
            failure,
            status,
            acquiredAt,
            lifecycleVersion);

    private static QuotaAccountState StateFor(
        QuotaAccount account,
        DateTimeOffset observedAt,
        long? generation,
        decimal consumedPercent = 95m,
        bool isStale = false,
        bool isSuspended = false,
        QuotaReadFailure? failure = null,
        QuotaRefreshStatus status = QuotaRefreshStatus.Ready,
        DateTimeOffset? acquiredAt = null,
        long lifecycleVersion = 0)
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
            Account = account,
            Observation = QuotaObservation.WithProviderSource(
                account,
                new QuotaSource("Fake", "1", QuotaDeliveryMode.OnDemand),
                observedAt,
                acquiredAt ?? observedAt,
                windows,
                bankedResets: null,
                planLabel: null),
            Status = isStale ? QuotaRefreshStatus.Stale : status,
            Failure = failure,
            IsStale = isStale,
            IsSuspended = isSuspended,
            RuntimeGeneration = generation,
            LifecycleVersion = lifecycleVersion,
        };
    }
}
