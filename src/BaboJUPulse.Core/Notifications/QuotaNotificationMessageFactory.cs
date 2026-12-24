using System.Globalization;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Notifications;

/// <summary>
/// Builds the bounded, privacy-preserving text for quota candidates. It is separate from
/// condition state so the policy keeps one concern and one small dependency surface.
/// </summary>
internal static class QuotaNotificationMessageFactory
{
    internal static NotificationCandidate CreateLow(
        NotificationConditionKey key,
        QuotaAccount account,
        QuotaWindow window,
        decimal remaining,
        DateTimeOffset observedAt)
    {
        var provider = ProviderDisplayName.Format(account.ProviderId);
        var windowLabel = WindowLabel(window);
        var exhausted = remaining <= 0m;
        return new NotificationCandidate(
            key,
            exhausted ? NotificationCandidateKind.QuotaExhausted : NotificationCandidateKind.QuotaLow,
            exhausted ? "Quota exhausted" : "Quota low",
            string.Create(
                CultureInfo.CurrentCulture,
                $"{provider}, {windowLabel}: {QuotaWindow.MaximumPercent - remaining:0.#}% used. This is an observation, not a guaranteed provider reset or banked reset."),
            exhausted ? NotificationSeverity.Warning : NotificationSeverity.Info,
            observedAt);
    }

    internal static NotificationCandidate CreateRecovery(
        NotificationConditionKey key,
        QuotaAccount account,
        QuotaWindow window,
        decimal remaining,
        DateTimeOffset observedAt)
    {
        var provider = ProviderDisplayName.Format(account.ProviderId);
        var windowLabel = WindowLabel(window);
        return new NotificationCandidate(
            key,
            NotificationCandidateKind.QuotaRecovery,
            "Observed quota recovery",
            string.Create(
                CultureInfo.CurrentCulture,
                $"{provider}, {windowLabel}: {QuotaWindow.MaximumPercent - remaining:0.#}% used in a fresh observation. This is an observed recovery, not a guaranteed provider reset or new banked reset."),
            NotificationSeverity.Info,
            observedAt);
    }

    internal static decimal RemainingPercent(QuotaWindow window) =>
        window.Direction == QuotaWindowDirection.Remaining
            ? window.Value
            : QuotaWindow.MaximumPercent - window.Value;

    private static string WindowLabel(QuotaWindow window) =>
        string.IsNullOrWhiteSpace(window.Label) ? "a quota window" : window.Label;
}
