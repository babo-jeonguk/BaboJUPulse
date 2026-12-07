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

        Assert.Single(orchestrator.Evaluate(TwoLowWindows(Start)));
        var first = sink.Messages[0].Body;
        Assert.Single(orchestrator.Evaluate(TwoLowWindows(Start.AddSeconds(40))));
        var second = sink.Messages[1].Body;

        Assert.NotEqual(first, second);
        Assert.Contains("Primary", first, StringComparison.Ordinal);
        Assert.Contains("Secondary", second, StringComparison.Ordinal);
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
            RuntimeIdentity = "runtime",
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
}
