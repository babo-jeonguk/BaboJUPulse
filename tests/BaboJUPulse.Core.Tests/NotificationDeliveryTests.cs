using BaboJUPulse.Core.SharedDomain.Notifications;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;
using static BaboJUPulse.Core.Tests.NotificationDeliveryHarness;

namespace BaboJUPulse.Core.Tests;

public sealed class NotificationDeliveryTests
{
    [Fact]
    public void AlertsStayOffUntilPreferencesAreApplied()
    {
        var harness = new NotificationDeliveryHarness(enableAlerts: false);
        harness.SetQuota(First, generation: 1, ("Primary", 95m));
        Assert.Equal(0, harness.Evaluate());

        harness.Delivery.ApplyPreferences(AllAlertsOn());

        Assert.Equal(1, harness.Evaluate());
    }

    [Theory]
    [InlineData("cpu", "CPU")]
    [InlineData("ram", "RAM")]
    [InlineData("gpu", "GPU")]
    [InlineData("dedicated", "GPU")]
    public void EachResourceAlertsFromItsOwnCurrentReading(string resource, string label)
    {
        var harness = new NotificationDeliveryHarness();

        harness.SustainUntilTheNextEvaluation(() => harness.PublishResource(resource, usable: true));

        Assert.Equal(1, harness.Evaluate());
        Assert.Contains(label, harness.Sink.Messages[0].Title, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("cpu")]
    [InlineData("ram")]
    [InlineData("gpu")]
    [InlineData("dedicated")]
    public void AReadingWithoutACurrentPercentageNeverAlerts(string resource)
    {
        var harness = new NotificationDeliveryHarness();

        harness.SustainUntilTheNextEvaluation(() => harness.PublishResource(resource, usable: false));

        Assert.Equal(0, harness.Evaluate());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACoalescedInterruptionCannotSatisfySustainedDwell(bool interruptedByLowSample)
    {
        var harness = new NotificationDeliveryHarness();
        harness.PublishCpu(95);
        Assert.Equal(0, harness.Evaluate());
        for (var second = 5; second <= 25; second += 5)
        {
            harness.Clock.Advance(TimeSpan.FromSeconds(5));
            harness.PublishCpu(95);
            Assert.Equal(0, harness.Evaluate());
        }

        // The publisher saw an unusable sample, but only the later high reading reaches the
        // evaluation. The retained marker must break the incomplete dwell.
        harness.Clock.Advance(TimeSpan.FromSeconds(1));
        if (interruptedByLowSample)
        {
            harness.PublishCpu(40);
        }
        else
        {
            harness.Delivery.PublishCpu(CpuUtilizationReading.Failed(null));
        }

        harness.Clock.Advance(TimeSpan.FromSeconds(1));
        harness.PublishCpu(95);
        Assert.Equal(0, harness.Evaluate());

        // Without the hidden break the sample at t=30 would complete the t=0 streak. The new
        // streak starts at t=27, so the earliest alert is the evaluation at t=60.
        for (var second = 30; second <= 60; second += 5)
        {
            harness.Clock.Advance(TimeSpan.FromSeconds(second == 30 ? 3 : 5));
            harness.PublishCpu(95);
            Assert.Equal(second == 60 ? 1 : 0, harness.Evaluate());
        }
    }

    [Fact]
    public void RepeatedFreshEvaluationCannotAdvanceDwellWithoutANewObservation()
    {
        var harness = new NotificationDeliveryHarness();
        harness.PublishCpu(95);
        Assert.Equal(0, harness.Evaluate());

        for (var second = 5; second <= 45; second += 5)
        {
            Assert.Equal(0, harness.EvaluateAfter(5));
        }
    }

    [Fact]
    public void FiredConditionIsNotRearmedByAHiddenInterruption()
    {
        var harness = new NotificationDeliveryHarness();
        harness.SustainUntilTheNextEvaluation(() => harness.PublishCpu(95));
        Assert.Equal(1, harness.Evaluate());

        // Six minutes is longer than the per-condition cooldown, so only the missing rearm
        // can keep the continuing breach silent.
        harness.PublishCpu(40);
        for (var second = 5; second <= 360; second += 5)
        {
            harness.Clock.Advance(TimeSpan.FromSeconds(5));
            harness.PublishCpu(95);
            Assert.Equal(0, harness.Evaluate());
        }
    }

    [Theory]
    [InlineData("disabled")]
    [InlineData("removed")]
    [InlineData("unresolved")]
    [InlineData("newer generation")]
    [InlineData("newer observation")]
    public void AQuotaChangeKnownBeforeAdmissionRejectsTheOldCandidate(string change)
    {
        var harness = new NotificationDeliveryHarness();
        harness.SetQuota(First, generation: 1, ("Primary", 95m));
        harness.RunBeforeTheAdmissionQuotaRead(() => ChangeQuota(harness, change));

        Assert.Equal(0, harness.Evaluate());
        Assert.True(harness.QuotaReadActionRan);

        // A rejected candidate is not an attempt, so current evidence alerts at once.
        harness.Clock.Advance(TimeSpan.FromSeconds(1));
        harness.SetQuota(First, generation: 3, ("Primary", 95m));
        Assert.Equal(1, harness.Evaluate());
    }

    [Fact]
    public void AWindowThatResetsWhileAdmissionWaitsForItsStateIsNotSubmitted()
    {
        var harness = new NotificationDeliveryHarness();
        harness.Clock.Advance(TimeSpan.FromMinutes(59));
        harness.SetQuota(First, generation: 1, ("Primary", 95m));
        harness.RunBeforeTheAdmissionQuotaRead(() => harness.Clock.Advance(TimeSpan.FromMinutes(1)));

        Assert.Equal(0, harness.Evaluate());
        Assert.True(harness.QuotaReadActionRan);
    }

    [Fact]
    public void TheGlobalIntervalStartsAfterAdmissionWaitedForItsState()
    {
        var harness = new NotificationDeliveryHarness();
        harness.SetQuota(First, generation: 1, ("Primary", 95m), ("Secondary", 94m));
        harness.RunBeforeTheAdmissionQuotaRead(() => harness.Clock.Advance(TimeSpan.FromSeconds(30)));
        Assert.Equal(1, harness.Evaluate());
        Assert.True(harness.QuotaReadActionRan);

        Assert.Equal(0, harness.EvaluateAfter(29.9));
        Assert.Equal(1, harness.EvaluateAfter(0.1));
    }

    [Fact]
    public void AStatePublishedWhileAnEvaluationWaitsForItIsEvaluatedAtOnce()
    {
        var harness = new NotificationDeliveryHarness();
        harness.SetQuota(First, generation: 1, ("Primary", 40m));
        harness.RunBeforeTheNextQuotaRead(() =>
        {
            harness.Clock.Advance(TimeSpan.FromSeconds(1));
            harness.SetQuota(First, generation: 1, ("Primary", 95m));
        });

        Assert.Equal(1, harness.Evaluate());
    }

    [Fact]
    public void AResourceBreakKnownBeforeAdmissionRejectsTheAlertAndRestartsTheDwell()
    {
        var harness = new NotificationDeliveryHarness();
        harness.SustainUntilTheNextEvaluation(() => harness.PublishCpu(95));
        harness.Clock.RunDuringNextAdmission(() =>
        {
            harness.PublishCpu(40);
            harness.PublishCpu(95);
        });

        Assert.Equal(0, harness.Evaluate());
        Assert.True(harness.Clock.ActionRan);

        harness.Clock.Advance(TimeSpan.FromSeconds(5));
        harness.SustainUntilTheNextEvaluation(() => harness.PublishCpu(95));
        Assert.Equal(1, harness.Evaluate());
    }

    [Fact]
    public void ACandidateRejectedAtAdmissionGivesItsTurnToAValidOne()
    {
        var harness = new NotificationDeliveryHarness();
        harness.SetQuota(First, generation: 1, ("Primary", 95m));
        harness.SetQuota(Second, generation: 1, ("Weekly", 95m));
        harness.RunBeforeTheAdmissionQuotaRead(() => ChangeQuota(harness, "removed"));

        Assert.Equal(1, harness.Evaluate());

        Assert.Contains("Weekly", harness.Sink.Messages[0].Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheSameContentCountsAgainAfterAFailureButAlertsOnlyOnce(bool alertedBeforeTheFailure)
    {
        var harness = new NotificationDeliveryHarness();
        var ready = harness.State(First, generation: 1, Start.AddHours(-1), ("Primary", 95m));
        if (alertedBeforeTheFailure)
        {
            harness.Quotas[First.AccountId] = ready;
        }
        else
        {
            // The alert of another Account starts the global interval, so this one waits.
            harness.SetQuota(Second, generation: 1, ("Weekly", 95m));
        }

        Assert.Equal(1, harness.Evaluate());
        harness.Quotas[First.AccountId] = ready;
        Assert.Equal(0, harness.EvaluateAfter(1));

        harness.Quotas[First.AccountId] = ready with
        {
            IsSuspended = true,
            Status = QuotaRefreshStatus.TransientFailure,
            Failure = new QuotaReadFailure(QuotaFailureKind.Transient),
        };
        Assert.Equal(0, harness.EvaluateAfter(30));

        harness.Quotas[First.AccountId] = ready;
        Assert.Equal(alertedBeforeTheFailure ? 0 : 1, harness.EvaluateAfter(1));
        Assert.Equal(0, harness.EvaluateAfter(30));
    }

    [Theory]
    [InlineData("rejected")]
    [InlineData("unavailable")]
    [InlineData("throws")]
    public void AFailedAttemptUsesTheGlobalIntervalAndLeavesTheSiblingEligible(string failure)
    {
        var harness = new NotificationDeliveryHarness();
        harness.Sink.OnPublish = () => failure switch
        {
            "rejected" => NotificationDeliveryResult.Rejected,
            "unavailable" => NotificationDeliveryResult.Unavailable,
            _ => throw new InvalidOperationException("Injected notification sink failure."),
        };
        harness.SetQuota(First, generation: 1, ("Primary", 95m), ("Secondary", 94m));

        Assert.Equal(1, harness.Evaluate());
        Assert.Equal(0, harness.EvaluateAfter(29.9));
        Assert.Equal(1, harness.EvaluateAfter(0.1));
        Assert.Equal(0, harness.EvaluateAfter(30));

        Assert.Contains("Primary", harness.Sink.Messages[0].Body, StringComparison.Ordinal);
        Assert.Contains("Secondary", harness.Sink.Messages[1].Body, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnexpectedSinkFailurePropagatesAfterTheAttemptIsCounted()
    {
        var harness = new NotificationDeliveryHarness();
        var failure = new IOException("Injected unexpected sink failure.");
        harness.Sink.OnPublish = () => throw failure;
        harness.SetQuota(First, generation: 1, ("Primary", 95m), ("Secondary", 94m));

        Assert.Same(failure, Assert.Throws<IOException>(harness.Delivery.Evaluate));

        Assert.Equal(0, harness.EvaluateAfter(1));
    }

    [Fact]
    public void SimultaneousConditionsUseDeterministicFairRotation()
    {
        var harness = new NotificationDeliveryHarness();
        harness.SetQuota(First, generation: 1, ("Primary", 95m), ("Secondary", 94m), ("Tertiary", 93m));

        Assert.Equal(1, harness.Evaluate());
        Assert.Equal(1, harness.EvaluateAfter(40));
        Assert.Equal(1, harness.EvaluateAfter(40));

        Assert.Contains("Primary", harness.Sink.Messages[0].Body, StringComparison.Ordinal);
        Assert.Contains("Tertiary", harness.Sink.Messages[1].Body, StringComparison.Ordinal);
        Assert.Contains("Secondary", harness.Sink.Messages[2].Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-10)]
    [InlineData(45)]
    public void AWallClockChangeDoesNotOpenTheGlobalInterval(int wallClockSeconds)
    {
        var harness = new NotificationDeliveryHarness();
        harness.SetQuota(First, generation: 1, ("Primary", 95m), ("Secondary", 94m));
        Assert.Equal(1, harness.Evaluate());

        harness.Clock.MoveWallClock(TimeSpan.FromSeconds(wallClockSeconds));
        Assert.Equal(0, harness.EvaluateAfter(1));

        harness.Clock.Advance(TimeSpan.FromSeconds(29));
        harness.SetQuota(First, generation: 1, ("Primary", 95m), ("Secondary", 94m));
        Assert.Equal(1, harness.Evaluate());
    }

    [Fact]
    public void ReapplyingPreferencesStartsNewBaselinesButKeepsTheGlobalInterval()
    {
        var harness = new NotificationDeliveryHarness();
        harness.SetQuota(First, generation: 1, ("Primary", 95m));
        Assert.Equal(1, harness.Evaluate());

        harness.Delivery.ApplyPreferences(AllAlertsOn());

        Assert.Equal(0, harness.EvaluateAfter(1));
        Assert.Equal(1, harness.EvaluateAfter(29));
        Assert.Equal(0, harness.EvaluateAfter(30));
    }

    [Fact]
    public void ANewThresholdRestartsAnIncompleteDwell()
    {
        var harness = new NotificationDeliveryHarness();
        harness.SustainUntilTheNextEvaluation(() => harness.PublishCpu(95));

        harness.Delivery.ApplyPreferences(AllAlertsOn(resourceHighPercent: 94));
        Assert.Equal(0, harness.Evaluate());

        for (var second = 5; second <= 30; second += 5)
        {
            harness.Clock.Advance(TimeSpan.FromSeconds(5));
            harness.PublishCpu(95);
            Assert.Equal(second == 30 ? 1 : 0, harness.Evaluate());
        }
    }

    private static void ChangeQuota(NotificationDeliveryHarness harness, string change)
    {
        var now = harness.Clock.Now;
        switch (change)
        {
            case "disabled":
                harness.Quotas[First.AccountId] =
                    harness.State(First, generation: null, now, ("Primary", 95m)) with { IsEnabled = false };
                break;
            case "removed":
                Assert.True(harness.Quotas.Remove(First.AccountId));
                break;
            case "unresolved":
                harness.Quotas[First.AccountId] = null;
                break;
            case "newer generation":
                harness.Quotas[First.AccountId] =
                    harness.State(First, generation: 2, now.AddMinutes(-5), ("Primary", 95m));
                break;
            default:
                harness.Clock.Advance(TimeSpan.FromSeconds(1));
                harness.SetQuota(First, generation: 1, ("Primary", 95m));
                break;
        }
    }
}
