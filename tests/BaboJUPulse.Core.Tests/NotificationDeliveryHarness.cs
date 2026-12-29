using BaboJUPulse.Core.SharedDomain.Notifications;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

/// <summary>
/// Drives the production delivery module with a scripted clock, settable quota states, and a
/// recording sink.
/// </summary>
internal sealed class NotificationDeliveryHarness
{
    private Action? _beforeQuotaRead;

    internal static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    internal static readonly QuotaAccount First = CreateAccount("11111111-1111-1111-1111-111111111111");
    internal static readonly QuotaAccount Second = CreateAccount("22222222-2222-2222-2222-222222222222");

    /// <param name="tryReadQuota">
    /// Reads the quota states from their real owner. <see cref="Quotas"/> then only names the
    /// Accounts to ask for.
    /// </param>
    internal NotificationDeliveryHarness(bool enableAlerts = true, TryReadQuotaState? tryReadQuota = null)
    {
        Delivery = TestProviders.Delivery(Sink, Clock, () => [.. Quotas.Keys], tryReadQuota ?? TryReadQuota);
        if (enableAlerts)
        {
            Delivery.ApplyPreferences(AllAlertsOn());
        }
    }

    internal NotificationScriptedClock Clock { get; } = new(Start);

    internal NotificationScriptedSink Sink { get; } = new();

    internal NotificationDelivery Delivery { get; }

    /// <summary>The Accounts that exist. A null state is one that cannot be resolved now.</summary>
    internal Dictionary<QuotaAccountId, QuotaAccountState?> Quotas { get; } = [];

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

    internal void SetQuota(
        QuotaAccount account,
        long? generation,
        params (string Label, decimal Consumed)[] windows) =>
        Quotas[account.AccountId] = State(account, generation, Clock.Now, windows);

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
            IsEnabled = true,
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
            IsEnabled = true,
            RuntimeGeneration = 1,
        };

    /// <summary>Runs while the next evaluation waits for its first quota read.</summary>
    internal void RunBeforeTheNextQuotaRead(Action action) => _beforeQuotaRead = action;

    /// <summary>Runs while the admission of the next candidate waits for its quota read.</summary>
    internal void RunBeforeTheAdmissionQuotaRead(Action action) =>
        Clock.RunDuringNextEvaluation(() => _beforeQuotaRead = action);

    internal bool QuotaReadActionRan => Clock.ActionRan && _beforeQuotaRead is null;

    private bool TryReadQuota(QuotaAccountId accountId, out QuotaAccountState? state)
    {
        var action = _beforeQuotaRead;
        _beforeQuotaRead = null;
        action?.Invoke();
        return !Quotas.TryGetValue(accountId, out state) || state is not null;
    }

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
/// delivery reads the time for its evaluation or for the admission of its first candidate.
/// </summary>
internal sealed class NotificationScriptedClock(DateTimeOffset start) : TimeProvider
{
    private Action? _duringRead;
    private int _readsUntilAction;
    private long _timestamp;

    internal DateTimeOffset Now { get; private set; } = start;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => _timestamp;

    public override DateTimeOffset GetUtcNow()
    {
        if (_duringRead is { } action && --_readsUntilAction == 0)
        {
            _duringRead = null;
            action();
        }

        return Now;
    }

    internal bool ActionRan => _duringRead is null;

    internal void Advance(TimeSpan duration)
    {
        _timestamp += duration.Ticks;
        MoveWallClock(duration);
    }

    internal void MoveWallClock(TimeSpan offset) => Now += offset;

    internal void RunDuringNextEvaluation(Action action) => RunDuringRead(1, action);

    /// <summary>The next evaluation reads the time once for itself and then for admission.</summary>
    internal void RunDuringNextAdmission(Action action) => RunDuringRead(2, action);

    private void RunDuringRead(int read, Action action)
    {
        _duringRead = action;
        _readsUntilAction = read;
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
