using BaboJUPulse.Core.Notifications;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class NotificationFeedTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly QuotaAccount Account = new(
        new QuotaAccountId(Guid.Parse("11111111-1111-1111-1111-111111111111")),
        new ProviderId("codex"),
        "Work",
        QuotaAuthorizationKind.DelegatedProviderLogin);

    [Fact]
    public void CoalescedHighLowHighCannotSatisfySustainedDwell()
    {
        var harness = new FeedHarness();

        harness.PublishCpu(95);
        Assert.Empty(harness.Evaluate());

        for (var second = 5; second <= 25; second += 5)
        {
            harness.AdvanceSeconds(5);
            harness.PublishCpu(95);
            Assert.Empty(harness.Evaluate());
        }

        // The publisher saw a low sample but only the later high reading reaches the
        // evaluation. The retained marker must break the incomplete dwell.
        harness.AdvanceSeconds(1);
        harness.PublishCpu(40);
        harness.AdvanceSeconds(1);
        harness.PublishCpu(95);
        Assert.Empty(harness.Evaluate());

        // Without the hidden break the fresh high sample at t=30 would complete the
        // original t=0 streak. A new streak starts at t=27, so the earliest alert is t=60.
        for (var second = 30; second <= 60; second += 5)
        {
            harness.AdvanceSeconds(second == 30 ? 3 : 5);
            harness.PublishCpu(95);
            var result = harness.Evaluate();
            if (second < 60)
            {
                Assert.Empty(result);
            }
        }

        Assert.Single(harness.Messages);
    }

    [Fact]
    public void CoalescedHighInvalidHighCannotSatisfySustainedDwell()
    {
        var harness = new FeedHarness();

        harness.PublishCpu(95);
        Assert.Empty(harness.Evaluate());

        for (var second = 5; second <= 25; second += 5)
        {
            harness.AdvanceSeconds(5);
            harness.PublishCpu(95);
            Assert.Empty(harness.Evaluate());
        }

        harness.AdvanceSeconds(1);
        harness.PublishInvalidCpu();
        harness.AdvanceSeconds(1);
        harness.PublishCpu(95);
        Assert.Empty(harness.Evaluate());

        for (var second = 30; second <= 60; second += 5)
        {
            harness.AdvanceSeconds(second == 30 ? 3 : 5);
            harness.PublishCpu(95);
            var result = harness.Evaluate();
            if (second < 60)
            {
                Assert.Empty(result);
            }
        }

        Assert.Single(harness.Messages);
    }

    [Fact]
    public void RepeatedFreshEvaluationCannotAdvanceDwellWithoutANewObservation()
    {
        var harness = new FeedHarness();

        harness.PublishCpu(95);
        Assert.Empty(harness.Evaluate());

        for (var second = 5; second <= 45; second += 5)
        {
            harness.AdvanceSeconds(5);
            Assert.Empty(harness.Evaluate());
        }

        Assert.Empty(harness.Messages);
    }

    [Fact]
    public void FiredConditionIsNotRearmedByAHiddenInterruption()
    {
        var harness = new FeedHarness();

        harness.PublishCpu(95);
        Assert.Empty(harness.Evaluate());
        for (var second = 5; second <= 30; second += 5)
        {
            harness.AdvanceSeconds(5);
            harness.PublishCpu(95);
            var result = harness.Evaluate();
            if (second < 30)
            {
                Assert.Empty(result);
            }
        }

        Assert.Single(harness.Messages);

        harness.AdvanceSeconds(1);
        harness.PublishCpu(40);
        harness.AdvanceSeconds(1);
        harness.PublishCpu(95);
        Assert.Empty(harness.Evaluate());
        Assert.Single(harness.Messages);
    }

    [Fact]
    public void AdmissionRevalidationRejectsADisablePublicationKnownBeforeSubmission()
    {
        var harness = new FeedHarness();
        harness.PublishLowQuota(generation: 1);
        harness.QueueDisableOnFirstAdmission();

        Assert.Empty(harness.Evaluate());
        Assert.Empty(harness.Messages);
        Assert.Equal(1, harness.AdmissionReads);
    }

    [Fact]
    public void AdmissionRevalidationRejectsANewerGenerationKnownBeforeSubmission()
    {
        var harness = new FeedHarness();
        harness.PublishLowQuota(generation: 1);
        harness.QueueNewerGenerationOnFirstAdmission();

        Assert.Empty(harness.Evaluate());
        Assert.Empty(harness.Messages);
        Assert.Equal(1, harness.AdmissionReads);
    }

    [Fact]
    public void AdmissionRevalidationRejectsANewerObservationKnownBeforeSubmission()
    {
        var harness = new FeedHarness();
        harness.PublishLowQuota(generation: 1);
        harness.QueueNewerObservationOnFirstAdmission();

        Assert.Empty(harness.Evaluate());
        Assert.Empty(harness.Messages);
        Assert.Equal(1, harness.AdmissionReads);
    }

    [Fact]
    public void AdmissionRevalidationRejectsARemovalKnownBeforeSubmission()
    {
        var harness = new FeedHarness();
        harness.PublishLowQuota(generation: 1);
        harness.QueueRemovalOnFirstAdmission();

        Assert.Empty(harness.Evaluate());
        Assert.Empty(harness.Messages);
        Assert.Equal(1, harness.AdmissionReads);
    }

    [Fact]
    public void AdmissionRevalidationRejectsAResourceContinuityBreakKnownBeforeSubmission()
    {
        var harness = new FeedHarness();
        harness.PublishCpu(95);
        Assert.Empty(harness.Evaluate());
        for (var second = 5; second <= 30; second += 5)
        {
            harness.AdvanceSeconds(5);
            harness.PublishCpu(95);
            if (second < 30)
            {
                Assert.Empty(harness.Evaluate());
            }
        }

        harness.QueueCpuBreakOnFirstAdmission();

        Assert.Empty(harness.Evaluate());
        Assert.Empty(harness.Messages);
        Assert.Equal(1, harness.AdmissionReads);
    }

    [Fact]
    public void StopDuringAdmissionPreventsSubmission()
    {
        var harness = new FeedHarness();
        harness.PublishCpu(95);
        Assert.Empty(harness.Evaluate());
        for (var second = 5; second <= 30; second += 5)
        {
            harness.AdvanceSeconds(5);
            harness.PublishCpu(95);
            if (second < 30)
            {
                Assert.Empty(harness.Evaluate());
            }
        }

        harness.QueueStopOnFirstAdmission();

        Assert.Empty(harness.Evaluate());
        Assert.Empty(harness.Messages);
        Assert.Equal(1, harness.AdmissionReads);
    }

    [Fact]
    public void IdenticalPassiveReceiptBecomesEligibleWithoutADuplicateAlert()
    {
        var harness = new FeedHarness();
        var contentReceivedAt = Start.AddHours(-1);
        harness.PublishPassiveLow(contentReceivedAt);
        Assert.Single(harness.Evaluate());

        harness.PublishPassiveFailure(contentReceivedAt);
        harness.AdvanceSeconds(30);
        Assert.Empty(harness.Evaluate());

        harness.PublishPassiveLow(contentReceivedAt);
        harness.AdvanceSeconds(30);
        Assert.Empty(harness.Evaluate());

        var source = Assert.Single(harness.CurrentQuotaSources);
        Assert.True(source.IsEnabled);
        Assert.Equal(QuotaRefreshStatus.Ready, source.State?.Status);
        Assert.Null(source.State?.Failure);
        Assert.Single(harness.Messages);
    }

    private static NotificationPreferences Preferences() =>
        new(
            isEnabled: true,
            resourceAlertsEnabled: true,
            quotaAlertsEnabled: true,
            resourceHighPercent: 90,
            resourceClearPercent: 85,
            quotaLowRemainingPercent: 10,
            quotaClearRemainingPercent: 15);

    private static NotificationPolicyOptions Options() => new();

    private static QuotaAccountState LowState(
        DateTimeOffset observedAt,
        DateTimeOffset acquiredAt,
        long? generation) =>
        State(observedAt, acquiredAt, generation, 95m);

    private static QuotaAccountState PassiveState(
        DateTimeOffset contentReceivedAt,
        DateTimeOffset acquiredAt,
        decimal consumedPercent) =>
        new()
        {
            Account = Account,
            Observation = QuotaObservation.WithLocalContentReceipt(
                Account,
                new QuotaSource("Passive", "1", QuotaDeliveryMode.Passive),
                contentReceivedAt,
                acquiredAt,
                [
                    new QuotaWindow(
                        "primary",
                        "Primary",
                        QuotaWindowDirection.Consumed,
                        QuotaWindowValueKind.Percent,
                        consumedPercent,
                        null,
                        Start.AddHours(1),
                        TimeSpan.FromHours(5)),
                ]),
            Status = QuotaRefreshStatus.Ready,
            RuntimeGeneration = 1,
        };

    private static QuotaAccountState State(
        DateTimeOffset observedAt,
        DateTimeOffset acquiredAt,
        long? generation,
        decimal consumedPercent) =>
        new()
        {
            Account = Account,
            Observation = QuotaObservation.WithProviderSource(
                Account,
                new QuotaSource("Fake", "1", QuotaDeliveryMode.OnDemand),
                observedAt,
                acquiredAt,
                [
                    new QuotaWindow(
                        "primary",
                        "Primary",
                        QuotaWindowDirection.Consumed,
                        QuotaWindowValueKind.Percent,
                        consumedPercent,
                        null,
                        Start.AddHours(1),
                        TimeSpan.FromHours(5)),
                ],
                bankedResets: null,
                planLabel: null),
            Status = QuotaRefreshStatus.Ready,
            RuntimeGeneration = generation,
        };

    private sealed class FeedHarness
    {
        private readonly FeedClock _clock = new(Start);
        private readonly NotificationFeed _feed = new(Preferences());
        private readonly RecordingSink _sink = new();
        private readonly NotificationOrchestrator _orchestrator;
        private Action<NotificationFeed>? _firstAdmission;
        private int _admissionReads;
        private bool _stopOnFirstAdmission;

        internal FeedHarness()
        {
            var policy = new NotificationPolicy(Preferences(), Options());
            _orchestrator = new NotificationOrchestrator(
                policy,
                _sink,
                Options(),
                AdmissionSnapshot);
        }

        internal int AdmissionReads => _admissionReads;

        internal IReadOnlyList<NotificationMessage> Messages => _sink.Messages;

        internal IReadOnlyList<NotificationQuotaSource> CurrentQuotaSources =>
            _feed.CreateCurrentSnapshot(_clock.Now, _clock.MonotonicTicks).Quotas;

        internal void AdvanceSeconds(int seconds) =>
            _clock.Advance(TimeSpan.FromSeconds(seconds));

        internal void PublishCpu(double percent) =>
            _feed.PublishCpu(new NotificationResourceObservation(percent, _clock.Now));

        internal void PublishInvalidCpu() => _feed.PublishCpu(observation: null);

        internal void PublishLowQuota(long? generation) =>
            _feed.PublishQuota(
                Account.AccountId,
                LowState(_clock.Now, _clock.Now, generation),
                isEnabled: true);

        internal void PublishPassiveLow(DateTimeOffset contentReceivedAt) =>
            _feed.PublishQuota(
                Account.AccountId,
                PassiveState(contentReceivedAt, _clock.Now, 95m),
                isEnabled: true);

        internal void PublishPassiveFailure(DateTimeOffset contentReceivedAt) =>
            _feed.PublishQuota(
                Account.AccountId,
                PassiveState(contentReceivedAt, _clock.Now, 95m) with
                {
                    IsSuspended = true,
                    Status = QuotaRefreshStatus.TransientFailure,
                    Failure = new QuotaReadFailure(QuotaFailureKind.Transient),
                },
                isEnabled: true);

        internal void QueueDisableOnFirstAdmission() =>
            _firstAdmission = feed => feed.PublishQuota(
                Account.AccountId,
                LowState(_clock.Now, _clock.Now, generation: null) with
                {
                    IsSuspended = true,
                    Status = QuotaRefreshStatus.Waiting,
                },
                isEnabled: false);

        internal void QueueNewerGenerationOnFirstAdmission() =>
            _firstAdmission = feed => feed.PublishQuota(
                Account.AccountId,
                LowState(_clock.Now.AddMinutes(-5), _clock.Now, generation: 2),
                isEnabled: true);

        internal void QueueNewerObservationOnFirstAdmission() =>
            _firstAdmission = feed =>
            {
                _clock.Advance(TimeSpan.FromSeconds(1));
                feed.PublishQuota(
                    Account.AccountId,
                    LowState(_clock.Now, _clock.Now, generation: 1),
                    isEnabled: true);
            };

        internal void QueueRemovalOnFirstAdmission() =>
            _firstAdmission = feed => feed.PublishQuota(
                Account.AccountId,
                state: null,
                isEnabled: false);

        internal void QueueCpuBreakOnFirstAdmission() =>
            _firstAdmission = feed =>
            {
                feed.PublishCpu(new NotificationResourceObservation(40, _clock.Now));
                feed.PublishCpu(new NotificationResourceObservation(95, _clock.Now));
            };

        internal void QueueStopOnFirstAdmission() => _stopOnFirstAdmission = true;

        internal IReadOnlyList<NotificationCandidate> Evaluate() =>
            _orchestrator.Evaluate(_feed.CreateEvaluationSnapshot(_clock.Now, _clock.MonotonicTicks));

        private NotificationSnapshot AdmissionSnapshot()
        {
            _admissionReads++;
            if (_admissionReads == 1)
            {
                _firstAdmission?.Invoke(_feed);
                if (_stopOnFirstAdmission)
                {
                    _orchestrator.Stop();
                }
            }

            return _feed.CreateCurrentSnapshot(_clock.Now, _clock.MonotonicTicks);
        }
    }

    private sealed class FeedClock
    {
        internal FeedClock(DateTimeOffset start)
        {
            Now = start;
            MonotonicTicks = start.UtcTicks;
        }

        internal DateTimeOffset Now { get; private set; }

        internal long MonotonicTicks { get; private set; }

        internal void Advance(TimeSpan duration)
        {
            Now = Now.Add(duration);
            MonotonicTicks += duration.Ticks;
        }
    }

    private sealed class RecordingSink : INotificationSink
    {
        internal List<NotificationMessage> Messages { get; } = [];

        public NotificationDeliveryResult Publish(NotificationMessage message)
        {
            Messages.Add(message);
            return NotificationDeliveryResult.Delivered;
        }
    }
}
