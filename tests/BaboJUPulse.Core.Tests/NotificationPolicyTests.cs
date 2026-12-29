using BaboJUPulse.Core.SharedDomain.Notifications;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class NotificationPolicyTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly QuotaAccount Account = new(
        new QuotaAccountId(Guid.Parse("11111111-1111-1111-1111-111111111111")),
        new ProviderId("codex"),
        "Work",
        QuotaAuthorizationKind.DelegatedProviderLogin);

    [Fact]
    public void ResourceAlertsOnceOnlyAfterSustainedDistinctFreshSamples()
    {
        var policy = Policy(resourceAlerts: true);

        IReadOnlyList<NotificationCandidate> result = [];
        for (var second = 0; second <= 30; second += 5)
        {
            var now = Start.AddSeconds(second);
            result = Evaluate(policy, Snapshot(now, cpu: (91, now)), now);
            if (second < 30)
            {
                Assert.Empty(result);
            }
        }

        var candidate = Assert.Single(result);
        Assert.Equal(NotificationCandidateKind.ResourceHigh, candidate.Kind);
        Assert.Equal(NotificationConditionKey.ForResource(NotificationMetric.CpuUtilization), candidate.Key);
        Accept(policy, candidate, Start.AddSeconds(30));

        Assert.Empty(Evaluate(
            policy,
            Snapshot(Start.AddSeconds(40), cpu: (94, Start.AddSeconds(40))),
            Start.AddSeconds(40)));
    }

    [Fact]
    public void ResourceThresholdAndClearBoundariesAreInclusive()
    {
        var policy = Policy(resourceAlerts: true);
        var candidates = BurnInCpu(policy, value: 90);
        var alert = Assert.Single(candidates);
        Accept(policy, alert, Start.AddSeconds(30));

        // Exactly the clear threshold rearms; one point above does not.
        Assert.Empty(Evaluate(policy, Snapshot(Start.AddSeconds(50), cpu: (86, Start.AddSeconds(50))), Start.AddSeconds(50)));
        policy.ApplyPreferences(Preferences(resourceAlerts: true));
        var beforeClear = BurnInCpu(policy, value: 90);
        Accept(policy, Assert.Single(beforeClear), Start.AddSeconds(30));
        Assert.Empty(Evaluate(policy, Snapshot(Start.AddSeconds(31), cpu: (86, Start.AddSeconds(31))), Start.AddSeconds(31)));
        Assert.Empty(Evaluate(policy, Snapshot(Start.AddSeconds(32), cpu: (85, Start.AddSeconds(32))), Start.AddSeconds(32)));

        // A new breach before the per-condition cooldown is suppressed; after it, it alerts.
        Assert.Empty(BurnInCpuAt(policy, Start.AddSeconds(60), value: 91));
        var afterCooldown = BurnInCpuAt(policy, Start.AddMinutes(10), value: 91);
        Assert.Single(afterCooldown);
    }

    [Fact]
    public void InvalidSampleBreaksStreakAndDoesNotRearmFiredCondition()
    {
        var policy = Policy(resourceAlerts: true);
        var alert = Assert.Single(BurnInCpu(policy, value: 95));
        Accept(policy, alert, Start.AddSeconds(30));

        Assert.Empty(Evaluate(policy, Snapshot(Start.AddSeconds(31)), Start.AddSeconds(31)));
        Assert.Empty(BurnInCpuAt(policy, Start.AddSeconds(40), value: 96));

        Assert.Empty(Evaluate(policy, Snapshot(Start.AddSeconds(80), cpu: (85, Start.AddSeconds(80))), Start.AddSeconds(80)));
        Assert.Single(BurnInCpuAt(policy, Start.AddMinutes(20), value: 96));
    }

    [Fact]
    public void LargeSampleGapBreaksTheSustainedStreak()
    {
        var policy = Policy(resourceAlerts: true);

        Assert.Empty(Evaluate(policy, Snapshot(Start, cpu: (95, Start)), Start));
        // A twenty-second gap is not a bounded successive sample sequence.
        Assert.Empty(Evaluate(
            policy,
            Snapshot(Start.AddSeconds(20), cpu: (95, Start.AddSeconds(20))),
            Start.AddSeconds(20)));

        IReadOnlyList<NotificationCandidate> result = [];
        for (var second = 25; second <= 50; second += 5)
        {
            var now = Start.AddSeconds(second);
            result = Evaluate(policy, Snapshot(now, cpu: (95, now)), now);
        }

        Assert.Single(result);
    }

    [Fact]
    public void RepeatedObservationTimeIsNotANewSample()
    {
        var policy = Policy(resourceAlerts: true);

        Assert.Empty(Evaluate(policy, Snapshot(Start, cpu: (95, Start)), Start));
        Assert.Empty(Evaluate(policy, Snapshot(Start.AddSeconds(31), cpu: (95, Start)), Start.AddSeconds(31)));
        Assert.Equal(1, policy.ConditionCount);
    }

    [Fact]
    public void StaleAndFutureSamplesDoNotStartAStreak()
    {
        var policy = Policy(resourceAlerts: true);
        var stale = Start.AddSeconds(-4);

        Assert.Empty(Evaluate(policy, Snapshot(Start, cpu: (99, stale)), Start));
        Assert.Empty(Evaluate(policy, Snapshot(Start, cpu: (99, Start.AddSeconds(1))), Start));
    }

    [Fact]
    public void GpuAdapterChangeDiscardsOldConditionState()
    {
        var policy = Policy(resourceAlerts: true);
        var alert = Assert.Single(BurnInGpu(policy, "Adapter A"));
        Accept(policy, alert, Start.AddSeconds(30));

        Assert.Empty(Evaluate(
            policy,
            Snapshot(Start.AddSeconds(31), gpu: (99, Start.AddSeconds(31)), adapter: "Adapter B"),
            Start.AddSeconds(31)));
        Assert.Empty(Evaluate(
            policy,
            Snapshot(Start.AddSeconds(40), gpu: (99, Start.AddSeconds(40)), adapter: "Adapter B"),
            Start.AddSeconds(40)));

        IReadOnlyList<NotificationCandidate> result = [];
        for (var second = 45; second <= 70; second += 5)
        {
            var now = Start.AddSeconds(second);
            result = Evaluate(policy, Snapshot(now, gpu: (99, now), adapter: "Adapter B"), now);
        }

        Assert.Single(result);
    }

    [Fact]
    public void DedicatedGpuMemoryWithoutAPercentageDoesNotTrigger()
    {
        var policy = Policy(resourceAlerts: true);

        Assert.Empty(Evaluate(
            policy,
            Snapshot(Start, dedicatedGpu: (null, Start)),
            Start));
        Assert.Equal(0, policy.ConditionCount);
    }

    [Fact]
    public void DisabledCategoriesAndGlobalOffProduceNoCandidates()
    {
        var allOff = new NotificationPreferences(false, true, true, 90, 85, 10, 15);
        var policy = TestProviders.Policy(allOff);
        Assert.Empty(BurnInCpu(policy, value: 99));

        var resourcesOff = new NotificationPreferences(true, false, true, 90, 85, 10, 15);
        policy = TestProviders.Policy(resourcesOff);
        Assert.Empty(BurnInCpu(policy, value: 99));
    }

    [Fact]
    public void QuotaNormalizesConsumedAndRemainingPercentageWindows()
    {
        var policy = Policy(quotaAlerts: true);
        var consumedLow = Evaluate(
            policy,
            QuotaSnapshot(Start, Account, identity: Generation(1),
                new QuotaWindow("primary", "Primary", QuotaWindowDirection.Consumed,
                    QuotaWindowValueKind.Percent, 95m, null, Start.AddHours(1), TimeSpan.FromHours(5))),
            Start);
        var consumed = Assert.Single(consumedLow);
        Assert.Equal(NotificationCandidateKind.QuotaLow, consumed.Kind);
        Assert.Contains("95% used", consumed.Body, StringComparison.Ordinal);

        policy = Policy(quotaAlerts: true);
        var remainingLow = Evaluate(
            policy,
            QuotaSnapshot(Start, Account, identity: Generation(1),
                new QuotaWindow("weekly", "Weekly", QuotaWindowDirection.Remaining,
                    QuotaWindowValueKind.Percent, 10m, null, null, TimeSpan.FromDays(7))),
            Start);
        Assert.Contains("90% used", Assert.Single(remainingLow).Body, StringComparison.Ordinal);
    }

    [Fact]
    public void QuotaZeroIsExhaustedAndHundredIsNotLow()
    {
        var policy = Policy(quotaAlerts: true);
        var exhausted = Evaluate(
            policy,
            QuotaSnapshot(Start, Account, identity: Generation(1),
                new QuotaWindow("primary", "Primary", QuotaWindowDirection.Consumed,
                    QuotaWindowValueKind.Percent, 100m, null, Start.AddHours(1), TimeSpan.FromHours(5))),
            Start);
        Assert.Equal(NotificationCandidateKind.QuotaExhausted, Assert.Single(exhausted).Kind);

        policy = Policy(quotaAlerts: true);
        Assert.Empty(Evaluate(
            policy,
            QuotaSnapshot(Start, Account, identity: Generation(1),
                new QuotaWindow("primary", "Primary", QuotaWindowDirection.Consumed,
                    QuotaWindowValueKind.Percent, 0m, null, Start.AddHours(1), TimeSpan.FromHours(5))),
            Start));
    }

    [Fact]
    public void AmountWindowsAndExpiredResetsDoNotTrigger()
    {
        var policy = Policy(quotaAlerts: true);
        Assert.Empty(Evaluate(
            policy,
            QuotaSnapshot(Start, Account, identity: Generation(1),
                new QuotaWindow("amount", "Amount", QuotaWindowDirection.Remaining,
                    QuotaWindowValueKind.Amount, 1m, "requests", null, null)),
            Start));

        Assert.Empty(Evaluate(
            policy,
            QuotaSnapshot(Start, Account, identity: Generation(1),
                new QuotaWindow("primary", "Primary", QuotaWindowDirection.Consumed,
                    QuotaWindowValueKind.Percent, 95m, null, Start.AddSeconds(-1), TimeSpan.FromHours(5))),
            Start));
    }

    [Fact]
    public void InvalidQuotaStatesDoNotTriggerOrRearm()
    {
        foreach (var state in InvalidQuotaStates())
        {
            var policy = Policy(quotaAlerts: true);
            Assert.Empty(Evaluate(policy, SnapshotWithState(Start, state), Start));
        }

        var disabled = Policy(quotaAlerts: true);
        Assert.Empty(Evaluate(
            disabled,
            SnapshotWithState(Start, State(Start, [LowWindow()]), enabled: false),
            Start));
    }

    [Fact]
    public void AliasChangeKeepsConditionButRuntimeIdentityChangeResetsIt()
    {
        var policy = Policy(quotaAlerts: true);
        var window = new QuotaWindow("primary", "Primary", QuotaWindowDirection.Consumed,
            QuotaWindowValueKind.Percent, 95m, null, Start.AddHours(1), TimeSpan.FromHours(5));
        var alert = Assert.Single(Evaluate(
            policy,
            QuotaSnapshot(Start, Account, identity: Generation(1), window),
            Start));
        Accept(policy, alert, Start);

        var renamed = new QuotaAccount(Account.AccountId, Account.ProviderId, "Renamed", Account.AuthorizationKind);
        Assert.Empty(Evaluate(policy, QuotaSnapshot(Start.AddMinutes(1), renamed, identity: Generation(1), window), Start.AddMinutes(1)));

        var rebound = Evaluate(
            policy,
            QuotaSnapshot(Start.AddMinutes(2), renamed, identity: Generation(2), window),
            Start.AddMinutes(2));
        Assert.Equal(NotificationCandidateKind.QuotaLow, Assert.Single(rebound).Kind);
    }

    [Fact]
    public void AccountRemovalDropsStateWithoutRecoveryAndReobservedLowAlertsOnce()
    {
        var policy = Policy(quotaAlerts: true);
        var window = new QuotaWindow("primary", "Primary", QuotaWindowDirection.Consumed,
            QuotaWindowValueKind.Percent, 95m, null, Start.AddHours(1), TimeSpan.FromHours(5));
        var alert = Assert.Single(Evaluate(policy, QuotaSnapshot(Start, Account, Generation(1), window), Start));
        Accept(policy, alert, Start);

        Assert.Empty(Evaluate(
            policy,
            new NotificationSnapshot(Start.AddMinutes(1), null, null, null, null, null, []),
            Start.AddMinutes(1)));
        var reobserved = Evaluate(policy, QuotaSnapshot(Start.AddMinutes(2), Account, Generation(1), window), Start.AddMinutes(2));
        Assert.Equal(NotificationCandidateKind.QuotaLow, Assert.Single(reobserved).Kind);
    }

    [Fact]
    public void MissingWindowExpiresStateAndReappearanceIsAFreshBaseline()
    {
        var policy = Policy(quotaAlerts: true);

        var alert = Assert.Single(Evaluate(policy, QuotaSnapshot(Start, Account, Generation(1), LowWindow()), Start));
        Accept(policy, alert, Start);

        // The window disappearing expires its condition state.
        Assert.Empty(Evaluate(
            policy,
            SnapshotWithState(Start.AddMinutes(1), State(Start.AddMinutes(1), [], identity: Generation(1))),
            Start.AddMinutes(1)));
        Assert.Equal(0, policy.ConditionCount);

        // A reappearing high window is a fresh baseline, not an observed recovery.
        Assert.Empty(Evaluate(
            policy,
            QuotaSnapshot(Start.AddMinutes(2), Account, Generation(1), HighWindow()),
            Start.AddMinutes(2)));

        // A later low observation may alert once as a new baseline.
        var reobserved = Evaluate(
            policy,
            QuotaSnapshot(Start.AddMinutes(3), Account, Generation(1), LowWindow()),
            Start.AddMinutes(3));
        Assert.Equal(NotificationCandidateKind.QuotaLow, Assert.Single(reobserved).Kind);
    }

    [Fact]
    public void AnExpiredWindowKeepsItsConditionButAnAmountUnderTheSameKeyEndsIt()
    {
        var policy = Policy(quotaAlerts: true);
        var alert = Assert.Single(Evaluate(policy, QuotaSnapshot(Start, Account, Generation(1), LowWindow()), Start));
        Accept(policy, alert, Start);

        var expired = new QuotaWindow("primary", "Primary", QuotaWindowDirection.Consumed,
            QuotaWindowValueKind.Percent, 95m, null, Start.AddMinutes(1), TimeSpan.FromHours(5));
        Assert.Empty(Evaluate(
            policy,
            QuotaSnapshot(Start.AddMinutes(1), Account, Generation(1), expired),
            Start.AddMinutes(1)));
        Assert.Equal(1, policy.ConditionCount);

        var amount = new QuotaWindow("primary", "Primary", QuotaWindowDirection.Consumed,
            QuotaWindowValueKind.Amount, 95m, "requests", Start.AddHours(1), TimeSpan.FromHours(5));
        Assert.Empty(Evaluate(
            policy,
            QuotaSnapshot(Start.AddMinutes(2), Account, Generation(1), amount),
            Start.AddMinutes(2)));
        Assert.Equal(0, policy.ConditionCount);
    }

    [Fact]
    public void ForwardClockJumpPreservesFiredStateWithoutReportingRecovery()
    {
        var policy = Policy(quotaAlerts: true);
        var alert = Assert.Single(Evaluate(policy, QuotaSnapshot(Start, Account, Generation(1), LowWindow()), Start));
        Accept(policy, alert, Start);

        // A sleep/resume or stalled dispatcher gap longer than the bounded clock jump keeps
        // the fired condition. The high reading silently rearms it instead of reporting a
        // recovery for a transition that was not observed.
        var afterGap = Start.AddMinutes(5);
        Assert.Empty(Evaluate(
            policy,
            SnapshotWithState(
                afterGap,
                State(afterGap, [HighWindow()], identity: Generation(1)),
                monotonicTicks: Start.UtcTicks + TimeSpan.FromSeconds(40).Ticks),
            afterGap));
        Assert.Equal(1, policy.ConditionCount);

        // The fresh high evidence established a new cooldown. A low observation inside that
        // cooldown does not alert, while one after it does.
        var insideCooldown = afterGap.AddSeconds(30);
        Assert.Empty(Evaluate(
            policy,
            SnapshotWithState(
                insideCooldown,
                State(insideCooldown, [LowWindow()], identity: Generation(1)),
                monotonicTicks: Start.UtcTicks + TimeSpan.FromSeconds(300).Ticks),
            insideCooldown));

        var afterCooldown = afterGap.AddMinutes(1);
        var repeated = Evaluate(
            policy,
            SnapshotWithState(
                afterCooldown,
                State(afterCooldown, [LowWindow()], identity: Generation(1)),
                monotonicTicks: Start.UtcTicks + TimeSpan.FromSeconds(360).Ticks),
            afterCooldown);
        Assert.Equal(NotificationCandidateKind.QuotaLow, Assert.Single(repeated).Kind);
    }

    [Fact]
    public void UnchangedContentAfterAGapDoesNotClearRecoverySuspension()
    {
        var policy = Policy(quotaAlerts: true);
        var content = PassiveState(Start.AddHours(-1), Start, 95m);
        var alert = Assert.Single(Evaluate(policy, SnapshotWithState(Start, content), Start));
        Accept(policy, alert, Start);

        var afterGap = Start.AddMinutes(5);
        Assert.Empty(Evaluate(
            policy,
            SnapshotWithState(
                afterGap,
                content,
                monotonicTicks: Start.UtcTicks + TimeSpan.FromSeconds(40).Ticks),
            afterGap));

        // Re-evaluating the same passive content is not new evidence. The later high
        // observation must silently rearm the condition rather than report a recovery.
        var later = afterGap.AddMinutes(1);
        Assert.Empty(Evaluate(
            policy,
            SnapshotWithState(
                later,
                State(later, [HighWindow()], identity: Generation(1))),
            later));
        Assert.Equal(1, policy.ConditionCount);
    }

    [Fact]
    public void CandidateValidationReflectsTheStateAtDelivery()
    {
        var policy = Policy(quotaAlerts: true);
        var snapshot = QuotaSnapshot(Start, Account, Generation(1), LowWindow());
        var candidate = Assert.Single(Evaluate(policy, snapshot, Start));

        Assert.True(policy.Validate(candidate, snapshot));
        Accept(policy, candidate, Start);
        Assert.False(policy.Validate(candidate, snapshot));
    }

    [Fact]
    public void ObservedRecoveryRequiresAFreshComparableObservation()
    {
        var policy = Policy(quotaAlerts: true);
        var alert = Assert.Single(Evaluate(policy, QuotaSnapshot(Start, Account, Generation(1), LowWindow()), Start));
        Accept(policy, alert, Start);

        // The same low content is not a recovery.
        Assert.Empty(Evaluate(
            policy,
            QuotaSnapshot(Start.AddMinutes(1), Account, Generation(1), LowWindow()),
            Start.AddMinutes(1)));

        var recovery = Evaluate(
            policy,
            QuotaSnapshot(Start.AddMinutes(2), Account, Generation(1), HighWindow()),
            Start.AddMinutes(2));
        var recovered = Assert.Single(recovery);
        Assert.Equal(NotificationCandidateKind.QuotaRecovery, recovered.Kind);
        Assert.Contains("not a guaranteed provider reset", recovered.Body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("observed recovery", recovered.Body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RepeatedPassiveContentDoesNotRepeatOrImplyRecovery()
    {
        var policy = Policy(quotaAlerts: true);
        var low = PassiveState(Start.AddHours(-1), Start, 95m);
        var alert = Assert.Single(Evaluate(
            policy,
            SnapshotWithState(Start, low),
            Start));
        Accept(policy, alert, Start);

        var repeated = PassiveState(Start.AddHours(-1), Start.AddSeconds(30), 95m);
        Assert.Empty(Evaluate(
            policy,
            SnapshotWithState(Start.AddSeconds(30), repeated),
            Start.AddSeconds(30)));
    }

    [Fact]
    public void DistinctAccountsAndWindowsNeverShareConditionState()
    {
        var policy = Policy(quotaAlerts: true);
        var first = new QuotaAccount(
            new QuotaAccountId(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa")),
            new ProviderId("codex"),
            "A",
            QuotaAuthorizationKind.DelegatedProviderLogin);
        var second = new QuotaAccount(
            new QuotaAccountId(Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb")),
            new ProviderId("codex"),
            "A",
            QuotaAuthorizationKind.DelegatedProviderLogin);
        var window = new QuotaWindow("primary", "Primary", QuotaWindowDirection.Consumed,
            QuotaWindowValueKind.Percent, 95m, null, Start.AddHours(1), TimeSpan.FromHours(5));

        var candidates = Evaluate(
            policy,
            new NotificationSnapshot(
                Start, null, null, null, null, null,
                [
                    QuotaSource(first, Generation(1), window),
                    QuotaSource(second, Generation(2), window),
                ]),
            Start);

        Assert.Equal(2, candidates.Count);
        Assert.Equal(2, policy.ConditionCount);
    }

    [Fact]
    public void BoundedQuotaStateOverflowDoesNotFabricateCandidates()
    {
        var options = new NotificationPolicyOptions(maximumQuotaConditions: 1);
        var policy = TestProviders.Policy(
            new NotificationPreferences(true, false, true, 90, 85, 10, 15),
            options);
        var first = new QuotaWindow("primary", "Primary", QuotaWindowDirection.Consumed,
            QuotaWindowValueKind.Percent, 95m, null, Start.AddHours(1), TimeSpan.FromHours(5));
        var second = new QuotaWindow("secondary", "Secondary", QuotaWindowDirection.Consumed,
            QuotaWindowValueKind.Percent, 96m, null, Start.AddHours(1), TimeSpan.FromHours(5));

        var candidates = Evaluate(policy, QuotaSnapshot(Start, Account, Generation(1), first, second), Start);
        Accept(policy, Assert.Single(candidates), Start);
        Assert.Equal(1, policy.ConditionCount);

        var more = new QuotaWindow("third", "Third", QuotaWindowDirection.Consumed,
            QuotaWindowValueKind.Percent, 97m, null, Start.AddHours(1), TimeSpan.FromHours(5));
        Assert.Empty(Evaluate(policy, QuotaSnapshot(Start.AddMinutes(1), Account, Generation(1), first), Start.AddMinutes(1)));
        var afterExpiry = Evaluate(
            policy,
            QuotaSnapshot(Start.AddMinutes(2), Account, Generation(1), more),
            Start.AddMinutes(2));
        Assert.Single(afterExpiry);
        Assert.Equal(1, policy.ConditionCount);
    }

    [Fact]
    public void RestartBaselineMayAlertOnceAndNeverReplaysHistory()
    {
        var first = Policy(quotaAlerts: true);
        var alert = Assert.Single(Evaluate(first, QuotaSnapshot(Start, Account, Generation(1), LowWindow()), Start));
        Accept(first, alert, Start);

        var restarted = Policy(quotaAlerts: true);
        var restartAt = Start.AddMinutes(1);
        var baseline = Evaluate(restarted, QuotaSnapshot(restartAt, Account, Generation(2), LowWindow()), restartAt);
        Accept(restarted, Assert.Single(baseline), restartAt);
        Assert.Empty(Evaluate(restarted, QuotaSnapshot(restartAt, Account, Generation(2), LowWindow()), restartAt));
    }

    [Fact]
    public void OlderQuotaObservationDoesNotExpireNewerConditionState()
    {
        var policy = Policy(quotaAlerts: true);
        var alert = Assert.Single(Evaluate(
            policy,
            QuotaSnapshot(Start.AddMinutes(2), Account, Generation(1), LowWindow()),
            Start.AddMinutes(2)));
        Accept(policy, alert, Start.AddMinutes(2));

        Assert.Empty(Evaluate(
            policy,
            SnapshotWithState(Start.AddMinutes(2), State(Start, [], identity: Generation(1))),
            Start.AddMinutes(2)));
        Assert.Equal(1, policy.ConditionCount);
    }

    [Fact]
    public void ResourceCandidateFailsDeliveryRevalidationAfterFreshnessExpires()
    {
        var policy = Policy(resourceAlerts: true);
        var now = Start.AddSeconds(30);
        var snapshot = Snapshot(now, cpu: (95, now));
        var candidate = Assert.Single(BurnInCpu(policy, value: 95));

        Assert.True(policy.Validate(candidate, snapshot));
        Assert.False(policy.Validate(candidate, Snapshot(now.AddSeconds(10), cpu: (95, now))));
    }

    [Fact]
    public void ApplyingPreferencesClearsConditionStateWithoutReplayingHistory()
    {
        var policy = Policy(resourceAlerts: true);
        var alert = Assert.Single(BurnInCpu(policy, value: 95));
        Accept(policy, alert, Start.AddSeconds(30));
        Assert.True(policy.ConditionCount > 0);

        policy.ApplyPreferences(Preferences(resourceAlerts: true));
        Assert.Equal(0, policy.ConditionCount);
        Assert.Empty(Evaluate(policy, Snapshot(Start.AddSeconds(31), cpu: (95, Start.AddSeconds(31))), Start.AddSeconds(31)));
    }

    [Fact]
    public void FiredQuotaConditionDoesNotRepeatAfterALongEvaluationGapOnUnchangedContent()
    {
        var policy = Policy(quotaAlerts: true);
        var content = PassiveState(Start.AddHours(-1), Start, 95m);
        var alert = Assert.Single(Evaluate(policy, SnapshotWithState(Start, content), Start));
        Accept(policy, alert, Start);

        var afterGap = Start.AddMinutes(5);
        Assert.Empty(Evaluate(
            policy,
            SnapshotWithState(
                afterGap,
                content,
                monotonicTicks: Start.UtcTicks + TimeSpan.FromSeconds(40).Ticks),
            afterGap));
    }

    [Fact]
    public void FiredQuotaConditionDoesNotRepeatAfterABackwardWallClockChange()
    {
        var policy = Policy(quotaAlerts: true);
        var content = PassiveState(Start.AddHours(-1), Start, 95m);
        var alert = Assert.Single(Evaluate(policy, SnapshotWithState(Start, content), Start));
        Accept(policy, alert, Start);

        var backward = Start.AddMinutes(-5);
        Assert.Empty(Evaluate(
            policy,
            SnapshotWithState(
                backward,
                content,
                monotonicTicks: Start.UtcTicks + TimeSpan.FromSeconds(40).Ticks),
            backward));
    }

    [Fact]
    public void QuotaRecoveryAfterATimeDiscontinuityIsRearmedWithoutARecoveryAlert()
    {
        var policy = Policy(quotaAlerts: true);
        var alert = Assert.Single(Evaluate(policy, QuotaSnapshot(Start, Account, Generation(1), LowWindow()), Start));
        Accept(policy, alert, Start);

        var afterGap = Start.AddMinutes(5);
        Assert.Empty(Evaluate(
            policy,
            SnapshotWithState(
                afterGap,
                State(afterGap, [HighWindow()], identity: Generation(1)),
                monotonicTicks: Start.UtcTicks + TimeSpan.FromSeconds(40).Ticks),
            afterGap));

        // The high observation silently rearmed the condition. A later low observation
        // alerts once because positive evidence, not missing data, established the rearm.
        var later = afterGap.AddMinutes(1);
        var repeated = Evaluate(
            policy,
            SnapshotWithState(later, State(later, [LowWindow()], identity: Generation(1))),
            later);
        Assert.Equal(NotificationCandidateKind.QuotaLow, Assert.Single(repeated).Kind);
    }

    [Fact]
    public void FiredResourceConditionDoesNotRepeatAfterALongEvaluationGap()
    {
        var policy = Policy(resourceAlerts: true);
        var alert = Assert.Single(BurnInCpu(policy, value: 95));
        Accept(policy, alert, Start.AddSeconds(30));

        var resume = Start.AddMinutes(5);
        for (var second = 0; second <= 40; second += 5)
        {
            var now = resume.AddSeconds(second);
            Assert.Empty(Evaluate(policy, Snapshot(now, cpu: (95, now)), now));
        }
    }

    [Fact]
    public void FiredResourceConditionDoesNotRepeatAfterABackwardWallClockChange()
    {
        var policy = Policy(resourceAlerts: true);
        var alert = Assert.Single(BurnInCpu(policy, value: 95));
        Accept(policy, alert, Start.AddSeconds(30));

        var backward = Start.AddMinutes(-5);
        for (var second = 0; second <= 40; second += 5)
        {
            var now = backward.AddSeconds(second);
            Assert.Empty(Evaluate(policy, Snapshot(now, cpu: (95, now)), now));
        }
    }

    [Fact]
    public void ResourceDwellUsesMonotonicElapsedTimeNotWallClockProgression()
    {
        var policy = Policy(resourceAlerts: true);
        IReadOnlyList<NotificationCandidate> result = [];

        for (var index = 0; index <= 6; index++)
        {
            var now = Start.AddSeconds(index * 5);
            result = Evaluate(
                policy,
                Snapshot(
                    now,
                    cpu: (95, now),
                    monotonicTicks: Start.UtcTicks + TimeSpan.FromSeconds(index).Ticks),
                now);
        }

        Assert.Empty(result);

        for (var index = 1; index <= 5; index++)
        {
            var now = Start.AddSeconds(30 + (index * 5));
            result = Evaluate(
                policy,
                Snapshot(
                    now,
                    cpu: (95, now),
                    monotonicTicks: Start.UtcTicks + TimeSpan.FromSeconds(6 + (index * 5)).Ticks),
                now);
            if (index < 5)
            {
                Assert.Empty(result);
            }
        }

        Assert.Single(result);
    }

    [Fact]
    public void SmallForwardWallClockJumpKeepsMonotonicContinuity()
    {
        var policy = Policy(resourceAlerts: true);

        for (var second = 0; second <= 10; second += 5)
        {
            var now = Start.AddSeconds(second);
            Assert.Empty(Evaluate(
                policy,
                Snapshot(
                    now,
                    cpu: (95, now),
                    monotonicTicks: Start.UtcTicks + TimeSpan.FromSeconds(second).Ticks),
                now));
        }

        // A forty-second wall/content jump stays under the one-minute discontinuity
        // threshold while only five seconds of monotonic time actually elapsed.
        var jumped = Start.AddSeconds(50);
        Assert.Empty(Evaluate(
            policy,
            Snapshot(
                jumped,
                cpu: (95, jumped),
                monotonicTicks: Start.UtcTicks + TimeSpan.FromSeconds(15).Ticks),
            jumped));

        IReadOnlyList<NotificationCandidate> result = [];
        for (var elapsed = 20; elapsed <= 30; elapsed += 5)
        {
            var now = Start.AddSeconds(elapsed + 35);
            result = Evaluate(
                policy,
                Snapshot(
                    now,
                    cpu: (95, now),
                    monotonicTicks: Start.UtcTicks + TimeSpan.FromSeconds(elapsed).Ticks),
                now);
            if (elapsed < 30)
            {
                Assert.Empty(result);
            }
        }

        Assert.Single(result);
    }

    [Fact]
    public void RepeatedIdenticalResourceObservationDoesNotAdvanceDwell()
    {
        var policy = Policy(resourceAlerts: true);
        var observedAt = Start;
        var now = Start.AddSeconds(1);

        Assert.Empty(Evaluate(
            policy,
            Snapshot(now, cpu: (95, observedAt), monotonicTicks: Start.UtcTicks),
            now));

        for (var elapsed = 1; elapsed <= 40; elapsed++)
        {
            Assert.Empty(Evaluate(
                policy,
                Snapshot(
                    now,
                    cpu: (95, observedAt),
                    monotonicTicks: Start.UtcTicks + TimeSpan.FromSeconds(elapsed).Ticks),
                now));
        }
    }

    [Fact]
    public void OutOfOrderResourceSampleBreaksIncompleteContinuity()
    {
        var policy = Policy(resourceAlerts: true);

        for (var second = 0; second <= 10; second += 5)
        {
            var now = Start.AddSeconds(second);
            Assert.Empty(Evaluate(
                policy,
                Snapshot(
                    now,
                    cpu: (95, now),
                    monotonicTicks: Start.UtcTicks + TimeSpan.FromSeconds(second).Ticks),
                now));
        }

        var disorder = Start.AddSeconds(11);
        Assert.Empty(Evaluate(
            policy,
            Snapshot(
                disorder,
                cpu: (95, Start.AddSeconds(9)),
                monotonicTicks: Start.UtcTicks + TimeSpan.FromSeconds(11).Ticks),
            disorder));

        IReadOnlyList<NotificationCandidate> result = [];
        for (var second = 12; second <= 45; second += 3)
        {
            var now = Start.AddSeconds(second);
            result = Evaluate(
                policy,
                Snapshot(
                    now,
                    cpu: (95, now),
                    monotonicTicks: Start.UtcTicks + TimeSpan.FromSeconds(second).Ticks),
                now);
            if (second < 42)
            {
                Assert.Empty(result);
            }
        }

        Assert.Single(result);
    }

    [Fact]
    public void UnobservedEvaluationGapBreaksSustainedContinuity()
    {
        var policy = Policy(resourceAlerts: true);

        for (var second = 0; second <= 15; second += 5)
        {
            var now = Start.AddSeconds(second);
            Assert.Empty(Evaluate(
                policy,
                Snapshot(
                    now,
                    cpu: (95, now),
                    monotonicTicks: Start.UtcTicks + TimeSpan.FromSeconds(second).Ticks),
                now));
        }

        // The dispatcher stalled: the next evaluated observation is only five seconds
        // newer in content time but twenty-five seconds later on the monotonic clock.
        var stalled = Start.AddSeconds(20);
        Assert.Empty(Evaluate(
            policy,
            Snapshot(
                stalled,
                cpu: (95, stalled),
                monotonicTicks: Start.UtcTicks + TimeSpan.FromSeconds(40).Ticks),
            stalled));

        IReadOnlyList<NotificationCandidate> result = [];
        for (var index = 1; index <= 6; index++)
        {
            var now = Start.AddSeconds(20 + (index * 5));
            result = Evaluate(
                policy,
                Snapshot(
                    now,
                    cpu: (95, now),
                    monotonicTicks: Start.UtcTicks + TimeSpan.FromSeconds(40 + (index * 5)).Ticks),
                now);
            if (index < 6)
            {
                Assert.Empty(result);
            }
        }

        Assert.Single(result);
    }

    [Fact]
    public void KnownLowResourceSampleBreaksSustainedContinuity()
    {
        var policy = Policy(resourceAlerts: true);

        for (var second = 0; second <= 15; second += 5)
        {
            var now = Start.AddSeconds(second);
            Assert.Empty(Evaluate(
                policy,
                Snapshot(
                    now,
                    cpu: (95, now),
                    monotonicTicks: Start.UtcTicks + TimeSpan.FromSeconds(second).Ticks),
                now));
        }

        var low = Start.AddSeconds(20);
        Assert.Empty(Evaluate(
            policy,
            Snapshot(
                low,
                cpu: (40, low),
                monotonicTicks: Start.UtcTicks + TimeSpan.FromSeconds(20).Ticks),
            low));

        IReadOnlyList<NotificationCandidate> result = [];
        for (var index = 1; index <= 7; index++)
        {
            var now = Start.AddSeconds(20 + (index * 5));
            result = Evaluate(
                policy,
                Snapshot(
                    now,
                    cpu: (95, now),
                    monotonicTicks: Start.UtcTicks + TimeSpan.FromSeconds(20 + (index * 5)).Ticks),
                now);
            if (index < 7)
            {
                Assert.Empty(result);
            }
        }

        Assert.Single(result);
    }

    [Fact]
    public void DisabledLocalLifecycleStateDiscardsPolicyConditionState()
    {
        var policy = Policy(quotaAlerts: true);
        var low = State(Start, [LowWindow()], identity: Generation(5));
        var candidate = Assert.Single(Evaluate(policy, SnapshotWithState(Start, low), Start));
        Accept(policy, candidate, Start);
        Assert.Equal(1, policy.ConditionCount);

        var later = Start.AddSeconds(30);
        Assert.Empty(Evaluate(
            policy,
            SnapshotWithState(
                later,
                low with { IsSuspended = true, Status = QuotaRefreshStatus.Waiting, RuntimeGeneration = null },
                enabled: false),
            later));
        Assert.Equal(0, policy.ConditionCount);
    }

    [Fact]
    public void AnUnresolvedAccountRaisesNothingAndKeepsItsFiredCondition()
    {
        var policy = Policy(quotaAlerts: true);
        var low = State(Start, [LowWindow()], identity: Generation(1));
        Accept(policy, Assert.Single(Evaluate(policy, SnapshotWithState(Start, low), Start)), Start);

        // Six minutes is longer than the per-condition cooldown, so only the kept condition
        // can keep the continuing breach silent.
        for (var second = 30; second < 360; second += 30)
        {
            Assert.Empty(policy.Evaluate(
                new NotificationSnapshot(
                    Start.AddSeconds(second), null, null, null, null, null,
                    [new NotificationQuotaSource(Account.AccountId, State: null)]),
                allowSubmission: true));
        }

        var resolved = Start.AddSeconds(360);
        Assert.Empty(Evaluate(policy, SnapshotWithState(resolved, low), resolved));
        Assert.Equal(1, policy.ConditionCount);
    }

    [Fact]
    public void QuotaCandidateFailsDeliveryValidationAfterItsResetExpires()
    {
        var policy = Policy(quotaAlerts: true);
        var candidate = Assert.Single(Evaluate(
            policy,
            QuotaSnapshot(Start, Account, Generation(1), LowWindow()),
            Start));

        var expiredAt = Start.AddHours(2);
        Assert.False(policy.Validate(
            candidate,
            SnapshotWithState(
                expiredAt,
                State(Start, [LowWindow()], identity: Generation(1)))));
    }

    [Fact]
    public void QuotaCandidateFailsDeliveryValidationForAChangedObservation()
    {
        var policy = Policy(quotaAlerts: true);
        var candidate = Assert.Single(Evaluate(
            policy,
            QuotaSnapshot(Start, Account, Generation(1), LowWindow()),
            Start));

        var changedAt = Start.AddMinutes(1);
        Assert.False(policy.Validate(
            candidate,
            SnapshotWithState(
                changedAt,
                State(changedAt, [LowWindow()], identity: Generation(1)))));
    }

    [Fact]
    public void QuotaCandidateFailsDeliveryValidationWhenTheSourceBecomesIneligible()
    {
        var policy = Policy(quotaAlerts: true);
        var candidate = Assert.Single(Evaluate(
            policy,
            QuotaSnapshot(Start, Account, Generation(1), LowWindow()),
            Start));

        Assert.False(policy.Validate(
            candidate,
            SnapshotWithState(
                Start,
                State(Start, [LowWindow()], identity: Generation(1)),
                enabled: false)));
        Assert.False(policy.Validate(
            candidate,
            SnapshotWithState(
                Start,
                State(
                    Start,
                    [LowWindow()],
                    status: QuotaRefreshStatus.Stale,
                    isStale: true,
                    identity: Generation(1)))));
    }

    private static NotificationPolicy Policy(bool resourceAlerts = false, bool quotaAlerts = false) =>
        TestProviders.Policy(Preferences(resourceAlerts, quotaAlerts));

    private static NotificationPreferences Preferences(bool resourceAlerts = false, bool quotaAlerts = false) =>
        new(
            isEnabled: true,
            resourceAlertsEnabled: resourceAlerts,
            quotaAlertsEnabled: quotaAlerts,
            resourceHighPercent: 90,
            resourceClearPercent: 85,
            quotaLowRemainingPercent: 10,
            quotaClearRemainingPercent: 15);

    private static void Accept(
        NotificationPolicy policy,
        NotificationCandidate candidate,
        DateTimeOffset acceptedAt) =>
        policy.Accept(candidate, acceptedAt, acceptedAt.UtcTicks);

    private static IReadOnlyList<NotificationCandidate> Evaluate(
        NotificationPolicy policy,
        NotificationSnapshot snapshot,
        DateTimeOffset now)
    {
        if (now != snapshot.Now)
        {
            throw new InvalidOperationException("The snapshot time must match the evaluation time.");
        }

        return policy.Evaluate(snapshot, allowSubmission: true);
    }

    private static NotificationSnapshot Snapshot(
        DateTimeOffset now,
        (double? Percent, DateTimeOffset ObservedAt)? cpu = null,
        (double? Percent, DateTimeOffset ObservedAt)? ram = null,
        (double? Percent, DateTimeOffset ObservedAt)? gpu = null,
        (double? Percent, DateTimeOffset ObservedAt)? dedicatedGpu = null,
        string? adapter = "Adapter",
        long? monotonicTicks = null)
    {
        return new NotificationSnapshot(
            now,
            Resource(cpu),
            Resource(ram),
            Resource(gpu),
            Resource(dedicatedGpu),
            adapter,
            [],
            monotonicTicks);
    }

    private static NotificationResourceObservation? Resource(
        (double? Percent, DateTimeOffset ObservedAt)? value) =>
        value is { } reading ? new NotificationResourceObservation(reading.Percent, reading.ObservedAt) : null;

    private static IReadOnlyList<NotificationCandidate> BurnInCpu(NotificationPolicy policy, double value) =>
        BurnInCpuAt(policy, Start, value);

    private static IReadOnlyList<NotificationCandidate> BurnInCpuAt(
        NotificationPolicy policy,
        DateTimeOffset start,
        double value)
    {
        IReadOnlyList<NotificationCandidate> result = [];
        for (var second = 0; second <= 30; second += 5)
        {
            var now = start.AddSeconds(second);
            result = policy.Evaluate(Snapshot(now, cpu: (value, now)), allowSubmission: true);
        }

        return result;
    }

    private static IReadOnlyList<NotificationCandidate> BurnInGpu(
        NotificationPolicy policy,
        string adapter)
    {
        IReadOnlyList<NotificationCandidate> result = [];
        for (var second = 0; second <= 30; second += 5)
        {
            var now = Start.AddSeconds(second);
            result = policy.Evaluate(
                Snapshot(now, gpu: (95, now), adapter: adapter),
                allowSubmission: true);
        }

        return result;
    }

    private static long Generation(long value) => value;

    private static NotificationSnapshot QuotaSnapshot(
        DateTimeOffset now,
        QuotaAccount account,
        long? identity,
        params QuotaWindow[] windows)
    {
        var state = State(now, windows, identity: identity);
        return SnapshotWithState(now, state, account: account);
    }

    private static NotificationSnapshot SnapshotWithState(
        DateTimeOffset now,
        QuotaAccountState state,
        bool enabled = true,
        QuotaAccount? account = null,
        long? monotonicTicks = null) =>
        new(
            now, null, null, null, null, null,
            [QuotaSource(state with { Account = account ?? Account, IsEnabled = enabled })],
            monotonicTicks);

    private static QuotaWindow LowWindow() => new(
        "primary", "Primary", QuotaWindowDirection.Consumed,
        QuotaWindowValueKind.Percent, 95m, null, Start.AddHours(1), TimeSpan.FromHours(5));

    private static QuotaWindow HighWindow() => new(
        "primary", "Primary", QuotaWindowDirection.Consumed,
        QuotaWindowValueKind.Percent, 80m, null, Start.AddHours(1), TimeSpan.FromHours(5));

    private static IReadOnlyList<QuotaAccountState> InvalidQuotaStates()
    {
        var windows = new[] { LowWindow() };
        return
        [
            State(Start, windows, status: QuotaRefreshStatus.Stale, isStale: true),
            State(Start, windows, status: QuotaRefreshStatus.Ready, suspended: true),
            State(Start, windows, status: QuotaRefreshStatus.Ready,
                failure: new QuotaReadFailure(QuotaFailureKind.Transient)),
            State(Start, windows, status: QuotaRefreshStatus.TransientFailure,
                failure: new QuotaReadFailure(QuotaFailureKind.Transient)),
            State(Start, windows, status: QuotaRefreshStatus.Conflict),
            State(Start, windows, status: QuotaRefreshStatus.AccountMismatch, suspended: true),
        ];
    }

    private static NotificationQuotaSource QuotaSource(
        QuotaAccount account,
        long? identity,
        params QuotaWindow[] windows) =>
        QuotaSource(State(Start, windows, identity: identity) with { Account = account, IsEnabled = true });

    private static NotificationQuotaSource QuotaSource(QuotaAccountState state) =>
        new(state.Account.AccountId, state);

    private static QuotaAccountState State(
        DateTimeOffset observedAt,
        IReadOnlyList<QuotaWindow> windows,
        QuotaRefreshStatus status = QuotaRefreshStatus.Ready,
        bool isStale = false,
        bool suspended = false,
        QuotaReadFailure? failure = null,
        long? identity = null) =>
        new()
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
            Status = status,
            IsStale = isStale,
            IsSuspended = suspended,
            Failure = failure,
            RuntimeGeneration = identity,
        };

    private static QuotaAccountState PassiveState(
        DateTimeOffset contentReceivedAt,
        DateTimeOffset lastReceivedAt,
        decimal consumedPercent) =>
        new()
        {
            Account = Account,
            Observation = QuotaObservation.WithLocalContentReceipt(
                Account,
                new QuotaSource("Passive", "1", QuotaDeliveryMode.Passive),
                contentReceivedAt,
                lastReceivedAt,
                [
                    new QuotaWindow("primary", "Primary", QuotaWindowDirection.Consumed,
                        QuotaWindowValueKind.Percent, consumedPercent, null,
                        Start.AddHours(1), TimeSpan.FromHours(5)),
                ]),
            Status = QuotaRefreshStatus.Ready,
            RuntimeGeneration = Generation(1),
        };
}
