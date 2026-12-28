using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

internal static class QuotaRefreshObservationFactory
{
    internal static QuotaObservation Create(
        QuotaAccount account,
        DateTimeOffset start,
        QuotaTestShape shape)
    {
        if (shape == QuotaTestShape.FakeSecondProvider)
        {
            return new QuotaObservation(
                account,
                new QuotaSource("Passive fake", "1.0", QuotaDeliveryMode.Passive),
                start.AddHours(-2),
                start,
                [
                    new QuotaWindow(
                        "alpha",
                        "Alpha",
                        QuotaWindowDirection.Remaining,
                        QuotaWindowValueKind.Amount,
                        42m,
                        "requests",
                        resetsAt: null,
                        duration: null),
                    new QuotaWindow(
                        "beta",
                        "Beta",
                        QuotaWindowDirection.Consumed,
                        QuotaWindowValueKind.Percent,
                        25m,
                        unit: null,
                        start.AddHours(1),
                        TimeSpan.FromHours(3)),
                ],
                bankedResets: null,
                planLabel: "Plus");
        }

        return new QuotaObservation(
            account,
            new QuotaSource("Fake provider", "1.0", QuotaDeliveryMode.OnDemand),
            start,
            start,
            [
                new QuotaWindow(
                    "codex:primary",
                    "Codex primary",
                    QuotaWindowDirection.Consumed,
                    QuotaWindowValueKind.Percent,
                    25m,
                    unit: null,
                    start.AddHours(1),
                    TimeSpan.FromHours(5)),
            ],
            bankedResets: new BankedResets(0, null),
            planLabel: "Plus");
    }

    internal static QuotaObservation Create(
        QuotaAccount account,
        DateTimeOffset start,
        DateTimeOffset observedAt,
        DateTimeOffset acquiredAt,
        QuotaAccount? alternateAccount = null) =>
        new(
            alternateAccount ?? account,
            new QuotaSource("Fake provider", "1.0", QuotaDeliveryMode.OnDemand),
            observedAt,
            acquiredAt,
            [
                new QuotaWindow(
                    "codex:primary",
                    "Codex primary",
                    QuotaWindowDirection.Consumed,
                    QuotaWindowValueKind.Percent,
                    25m,
                    unit: null,
                    start.AddHours(1),
                    TimeSpan.FromHours(5)),
            ],
            bankedResets: null,
            planLabel: "Plus");
}
