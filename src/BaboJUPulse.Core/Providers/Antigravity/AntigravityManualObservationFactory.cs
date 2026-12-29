using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.Antigravity;

/// <summary>
/// Maps only bounded manual windows to the shared quota model. Bucket IDs stay opaque,
/// labels are display text, reset times are already validated, and the value time is the
/// local acquisition time because the response has no backend source time.
/// </summary>
internal static class AntigravityManualObservationFactory
{
    internal const string KeyPrefix = "antigravity.cli:";

    internal static QuotaObservation Create(
        QuotaAccount account,
        IReadOnlyList<AntigravityManualWindow> windows,
        string? version,
        DateTimeOffset acquiredAt)
    {
        var mapped = new List<QuotaWindow>(windows.Count);
        foreach (var window in windows)
        {
            mapped.Add(new QuotaWindow(
                KeyPrefix + window.BucketId,
                window.Label,
                QuotaWindowDirection.Remaining,
                QuotaWindowValueKind.Percent,
                window.RemainingFraction * QuotaWindow.MaximumPercent,
                unit: null,
                window.ResetsAt,
                window.Duration));
        }

        return QuotaObservation.WithAcquisitionFallback(
            account,
            new QuotaSource("Antigravity CLI usage", version, QuotaDeliveryMode.OnDemand),
            acquiredAt,
            mapped,
            bankedResets: null,
            planLabel: null);
    }
}
