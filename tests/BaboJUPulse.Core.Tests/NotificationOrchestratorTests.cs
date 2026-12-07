using BaboJUPulse.Core.Notifications;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class NotificationOrchestratorTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void GlobalIntervalCountsFailedAttemptsAndSuppressesDuplicates()
    {
        var policy = Policy(quotaAlerts: true);
        var sink = new RecordingSink { Result = NotificationDeliveryResult.Rejected };
        var orchestrator = new NotificationOrchestrator(policy, sink, FastOptions());
        var snapshot = TwoLowWindows(Start);

        Assert.Single(orchestrator.Evaluate(snapshot));
        Assert.Single(sink.Messages);
        Assert.Empty(orchestrator.Evaluate(TwoLowWindows(Start.AddSeconds(1))));

        Assert.Single(orchestrator.Evaluate(TwoLowWindows(Start.AddSeconds(40))));
        Assert.Equal(2, sink.Messages.Count);
    }

    [Fact]
    public void SimultaneousConditionsUseDeterministicFairRotation()
    {
        var policy = Policy(quotaAlerts: true);
        var sink = new RecordingSink();
        var orchestrator = new NotificationOrchestrator(policy, sink, FastOptions());

        Assert.Single(orchestrator.Evaluate(ThreeLowWindows(Start)));
        Assert.Single(orchestrator.Evaluate(ThreeLowWindows(Start.AddSeconds(40))));
        Assert.Single(orchestrator.Evaluate(ThreeLowWindows(Start.AddSeconds(80))));

        Assert.Contains("Primary", sink.Messages[0].Body, StringComparison.Ordinal);
        Assert.Contains("Tertiary", sink.Messages[1].Body, StringComparison.Ordinal);
        Assert.Contains("Secondary", sink.Messages[2].Body, StringComparison.Ordinal);
    }

    [Fact]
    public void UnavailableSinkStillCountsTheAttempt()
    {
        var policy = Policy(quotaAlerts: true);
        var sink = new RecordingSink { Result = NotificationDeliveryResult.Unavailable };
        var orchestrator = new NotificationOrchestrator(policy, sink, FastOptions());

        Assert.Single(orchestrator.Evaluate(TwoLowWindows(Start)));
        Assert.Empty(orchestrator.Evaluate(TwoLowWindows(Start.AddSeconds(1))));
        Assert.Single(orchestrator.Evaluate(TwoLowWindows(Start.AddSeconds(40))));
        Assert.Equal(2, sink.Messages.Count);
    }

    [Fact]
    public void ThrowingSinkCannotEscapeTheDeliveryBoundary()
    {
        var policy = Policy(quotaAlerts: true);
        var sink = new ThrowingSink();
        var orchestrator = new NotificationOrchestrator(policy, sink, FastOptions());

        var delivered = orchestrator.Evaluate(TwoLowWindows(Start));

        Assert.Single(delivered);
    }

    [Fact]
    public void UnselectedQuotaSiblingStaysEligibleForIdenticalContent()
    {
        var policy = Policy(quotaAlerts: true);
        var sink = new RecordingSink();
        var orchestrator = new NotificationOrchestrator(policy, sink, FastOptions());

        var first = LowWindowsSnapshot(Start, Start, Start.UtcTicks);
        var second = LowWindowsSnapshot(
            Start,
            Start.AddSeconds(40),
            Start.UtcTicks + TimeSpan.FromSeconds(40).Ticks);

        Assert.Single(orchestrator.Evaluate(first));
        Assert.Single(orchestrator.Evaluate(second));
        Assert.Equal(2, sink.Messages.Count);
    }

    private static NotificationSnapshot LowWindowsSnapshot(
        DateTimeOffset observationAt,
        DateTimeOffset now,
        long monotonicTicks)
    {
        var account = Account();
        var state = new QuotaAccountState
        {
            Account = account,
            Observation = QuotaObservation.WithProviderSource(
                account,
                new QuotaSource("Fake", "1", QuotaDeliveryMode.OnDemand),
                observationAt,
                observationAt,
                [
                    new QuotaWindow("primary", "Primary", QuotaWindowDirection.Consumed,
                        QuotaWindowValueKind.Percent, 95m, null, observationAt.AddHours(1), TimeSpan.FromHours(5)),
                    new QuotaWindow("secondary", "Secondary", QuotaWindowDirection.Consumed,
                        QuotaWindowValueKind.Percent, 94m, null, observationAt.AddHours(1), TimeSpan.FromHours(5)),
                ],
                bankedResets: null,
                planLabel: null),
            Status = QuotaRefreshStatus.Ready,
            RuntimeGeneration = 1,
        };

        return new NotificationSnapshot(
            now, null, null, null, null, null,
            [new NotificationQuotaSource(account, true, state)],
            monotonicTicks);
    }

    [Fact]
    public void StopPreventsAnyFurtherSubmission()
    {
        var policy = Policy(quotaAlerts: true);
        var sink = new RecordingSink();
        var orchestrator = new NotificationOrchestrator(policy, sink, FastOptions());

        orchestrator.Stop();

        Assert.Empty(orchestrator.Evaluate(TwoLowWindows(Start)));
        Assert.Empty(sink.Messages);
    }

    [Fact]
    public void BackwardWallClockDoesNotAllowABurst()
    {
        var policy = Policy(quotaAlerts: true);
        var sink = new RecordingSink();
        var orchestrator = new NotificationOrchestrator(policy, sink, FastOptions());

        Assert.Single(orchestrator.Evaluate(TwoLowWindows(Start)));
        Assert.Empty(orchestrator.Evaluate(TwoLowWindows(Start.AddSeconds(-10))));
        Assert.Single(orchestrator.Evaluate(TwoLowWindows(Start.AddSeconds(40))));
    }

    [Fact]
    public void MessageTextIsBoundedAndStripsControlCharacters()
    {
        var message = new NotificationMessage(
            "Title\u0001 with\ncontrol",
            new string('x', 400) + "\r\n",
            NotificationSeverity.Warning);

        Assert.DoesNotContain('\u0001', message.Title);
        Assert.DoesNotContain('\n', message.Title);
        Assert.True(message.Body.Length <= NotificationMessage.MaximumBodyLength);
        Assert.Equal(NotificationSeverity.Warning, message.Severity);
    }

    private static NotificationPolicy Policy(bool quotaAlerts) =>
        new(new NotificationPreferences(
            isEnabled: true,
            resourceAlertsEnabled: false,
            quotaAlertsEnabled: quotaAlerts,
            resourceHighPercent: 90,
            resourceClearPercent: 85,
            quotaLowRemainingPercent: 10,
            quotaClearRemainingPercent: 15));

    private static NotificationPolicyOptions FastOptions() =>
        new(globalMinimumInterval: TimeSpan.FromSeconds(30));

    private static NotificationSnapshot TwoLowWindows(DateTimeOffset now)
    {
        var account = Account();
        var state = new QuotaAccountState
        {
            Account = account,
            Observation = QuotaObservation.WithProviderSource(
                account,
                new QuotaSource("Fake", "1", QuotaDeliveryMode.OnDemand),
                now,
                now,
                [
                    new QuotaWindow("primary", "Primary", QuotaWindowDirection.Consumed,
                        QuotaWindowValueKind.Percent, 95m, null, now.AddHours(1), TimeSpan.FromHours(5)),
                    new QuotaWindow("secondary", "Secondary", QuotaWindowDirection.Consumed,
                        QuotaWindowValueKind.Percent, 94m, null, now.AddHours(1), TimeSpan.FromHours(5)),
                ],
                bankedResets: null,
                planLabel: null),
            Status = QuotaRefreshStatus.Ready,
            RuntimeGeneration = 1,
        };

        return new NotificationSnapshot(
            now, null, null, null, null, null,
            [new NotificationQuotaSource(account, true, state)]);
    }

    private static NotificationSnapshot ThreeLowWindows(DateTimeOffset now)
    {
        var account = Account();
        var state = new QuotaAccountState
        {
            Account = account,
            Observation = QuotaObservation.WithProviderSource(
                account,
                new QuotaSource("Fake", "1", QuotaDeliveryMode.OnDemand),
                now,
                now,
                [
                    new QuotaWindow("primary", "Primary", QuotaWindowDirection.Consumed,
                        QuotaWindowValueKind.Percent, 95m, null, now.AddHours(1), TimeSpan.FromHours(5)),
                    new QuotaWindow("secondary", "Secondary", QuotaWindowDirection.Consumed,
                        QuotaWindowValueKind.Percent, 94m, null, now.AddHours(1), TimeSpan.FromHours(5)),
                    new QuotaWindow("tertiary", "Tertiary", QuotaWindowDirection.Consumed,
                        QuotaWindowValueKind.Percent, 93m, null, now.AddHours(1), TimeSpan.FromHours(5)),
                ],
                bankedResets: null,
                planLabel: null),
            Status = QuotaRefreshStatus.Ready,
            RuntimeGeneration = 1,
        };

        return new NotificationSnapshot(
            now, null, null, null, null, null,
            [new NotificationQuotaSource(account, true, state)]);
    }

    private static QuotaAccount Account() => new(
        new QuotaAccountId(Guid.Parse("11111111-1111-1111-1111-111111111111")),
        new ProviderId("codex"),
        "Work",
        QuotaAuthorizationKind.DelegatedProviderLogin);

    private sealed class RecordingSink : INotificationSink
    {
        internal List<NotificationMessage> Messages { get; } = [];

        internal NotificationDeliveryResult Result { get; set; } = NotificationDeliveryResult.Delivered;

        public NotificationDeliveryResult Publish(NotificationMessage message)
        {
            Messages.Add(message);
            return Result;
        }
    }

    private sealed class ThrowingSink : INotificationSink
    {
        public NotificationDeliveryResult Publish(NotificationMessage message) =>
            throw new InvalidOperationException("Injected notification sink failure.");
    }
}
