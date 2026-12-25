using BaboJUPulse.Core.Metrics;
using BaboJUPulse.Core.Notifications;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

/// <summary>
/// Drives the production delivery module with a scripted clock and a recording sink.
/// </summary>
internal sealed class NotificationDeliveryHarness
{
    internal static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    internal static readonly QuotaAccount First = CreateAccount("11111111-1111-1111-1111-111111111111");
    internal static readonly QuotaAccount Second = CreateAccount("22222222-2222-2222-2222-222222222222");

    internal NotificationDeliveryHarness(bool enableAlerts = true)
    {
        Delivery = new NotificationDelivery(Sink, Clock);
        if (enableAlerts)
        {
            Delivery.ApplyPreferences(AllAlertsOn());
        }
    }

    internal NotificationScriptedClock Clock { get; } = new(Start);

    internal NotificationScriptedSink Sink { get; } = new();

    internal NotificationDelivery Delivery { get; }

    internal static NotificationPreferences AllAlertsOn(int resourceHighPercent = 90) =>
        new(
            isEnabled: true,
            resourceAlertsEnabled: true,
            quotaAlertsEnabled: true,
            resourceHighPercent,
            resourceClearPercent: 85,
            quotaLowRemainingPercent: 10,
            quotaClearRemainingPercent: 15);

    /// <summary>Advances both clocks, evaluates, and returns how many alerts were attempted.</summary>
    internal int EvaluateAfter(double seconds)
    {
        Clock.Advance(TimeSpan.FromSeconds(seconds));
        return Evaluate();
    }

    internal int Evaluate()
    {
        var before = Sink.Messages.Count;
        Delivery.Evaluate();
        return Sink.Messages.Count - before;
    }

    internal void PublishCpu(double percent) =>
        Delivery.PublishCpu(CpuUtilizationReading.Available(new CpuUtilizationSample(percent, Clock.Now)));

    /// <summary>
    /// Publishes a high sample now and every five seconds, and evaluates each one except the
    /// last, which completes the thirty-second dwell.
    /// </summary>
    internal void SustainUntilTheNextEvaluation(Action publish)
    {
        publish();
        for (var second = 5; second <= 30; second += 5)
        {
            Assert.Equal(0, Evaluate());
            Clock.Advance(TimeSpan.FromSeconds(5));
            publish();
        }
    }

    internal void PublishQuota(
        QuotaAccount account,
        long? generation,
        params (string Label, decimal Consumed)[] windows) =>
        Delivery.PublishQuota(account.AccountId, State(account, generation, Clock.Now, windows), isEnabled: true);

    internal QuotaAccountState State(
        QuotaAccount account,
        long? generation,
        DateTimeOffset observedAt,
        params (string Label, decimal Consumed)[] windows) =>
        new()
        {
            Account = account,
            Observation = QuotaObservation.WithProviderSource(
                account,
                new QuotaSource("Fake", "1", QuotaDeliveryMode.OnDemand),
                observedAt,
                Clock.Now,
                Windows(windows),
                bankedResets: null,
                planLabel: null),
            Status = QuotaRefreshStatus.Ready,
            RuntimeGeneration = generation,
        };

    internal QuotaAccountState PassiveState(DateTimeOffset contentReceivedAt, decimal consumed) =>
        new()
        {
            Account = First,
            Observation = QuotaObservation.WithLocalContentReceipt(
                First,
                new QuotaSource("Passive", "1", QuotaDeliveryMode.Passive),
                contentReceivedAt,
                Clock.Now,
                Windows([("Primary", consumed)])),
            Status = QuotaRefreshStatus.Ready,
            RuntimeGeneration = 1,
        };

    private static QuotaWindow[] Windows((string Label, decimal Consumed)[] windows) =>
    [
        .. windows.Select(window => new QuotaWindow(
            window.Label,
            window.Label,
            QuotaWindowDirection.Consumed,
            QuotaWindowValueKind.Percent,
            window.Consumed,
            null,
            Start.AddHours(1),
            TimeSpan.FromHours(5))),
    ];

    private static QuotaAccount CreateAccount(string id) => new(
        new QuotaAccountId(Guid.Parse(id)),
        new ProviderId("codex"),
        "Work",
        QuotaAuthorizationKind.DelegatedProviderLogin);
}

/// <summary>
/// A wall clock and a monotonic clock that move separately. One action can run while
/// delivery reads the time for the admission of its first candidate.
/// </summary>
internal sealed class NotificationScriptedClock(DateTimeOffset start) : TimeProvider
{
    private Action? _duringAdmission;
    private int _readsUntilAdmission;
    private long _timestamp;

    internal DateTimeOffset Now { get; private set; } = start;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => _timestamp;

    public override DateTimeOffset GetUtcNow()
    {
        if (_duringAdmission is { } action && --_readsUntilAdmission == 0)
        {
            _duringAdmission = null;
            action();
        }

        return Now;
    }

    internal bool AdmissionWasRead => _duringAdmission is null;

    internal void Advance(TimeSpan duration)
    {
        _timestamp += duration.Ticks;
        MoveWallClock(duration);
    }

    internal void MoveWallClock(TimeSpan offset) => Now += offset;

    /// <summary>The next evaluation reads the time once for itself and then for admission.</summary>
    internal void RunDuringNextAdmission(Action action)
    {
        _duringAdmission = action;
        _readsUntilAdmission = 2;
    }
}

internal sealed class NotificationScriptedSink : INotificationSink
{
    internal List<NotificationMessage> Messages { get; } = [];

    /// <summary>Runs inside the sink call after the message is recorded.</summary>
    internal Func<NotificationDeliveryResult> OnPublish { get; set; } =
        () => NotificationDeliveryResult.Delivered;

    public NotificationDeliveryResult Publish(NotificationMessage message)
    {
        Messages.Add(message);
        return OnPublish();
    }
}
