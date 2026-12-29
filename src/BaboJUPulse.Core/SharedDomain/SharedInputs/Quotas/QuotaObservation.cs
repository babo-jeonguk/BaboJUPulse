using System.Collections.ObjectModel;

namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// Without a provider time, a local time is the fallback. It must not be presented as a source time.
/// </summary>
public enum QuotaObservationTimeBasis
{
    ProviderSource,
    LocalContentReceipt,
    AcquisitionFallback,
}

public sealed record QuotaObservation
{
    public const int MaximumPlanLabelLength = 64;

    public QuotaObservation(
        QuotaAccount account,
        QuotaSource source,
        DateTimeOffset observedAt,
        DateTimeOffset acquiredAt,
        IReadOnlyList<QuotaWindow> windows,
        BankedResets? bankedResets,
        string? planLabel,
        QuotaObservationTimeBasis timeBasis = QuotaObservationTimeBasis.AcquisitionFallback)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(windows);

        var copied = new QuotaWindow[windows.Count];
        var keys = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < windows.Count; index++)
        {
            var window = windows[index];
            ArgumentNullException.ThrowIfNull(window);

            if (!keys.Add(window.Key))
            {
                throw new ArgumentException("Quota window keys must be unique.", nameof(windows));
            }

            copied[index] = window;
        }

        var trimmedPlan = string.IsNullOrWhiteSpace(planLabel) ? null : planLabel.Trim();
        if (trimmedPlan is { Length: > MaximumPlanLabelLength })
        {
            throw new ArgumentException("The plan label is too long.", nameof(planLabel));
        }

        if (!Enum.IsDefined(timeBasis))
        {
            throw new ArgumentOutOfRangeException(nameof(timeBasis), "The observation time basis is not supported.");
        }

        Account = account;
        Source = source;
        ObservedAt = observedAt.ToUniversalTime();
        AcquiredAt = acquiredAt.ToUniversalTime();
        Windows = new ReadOnlyCollection<QuotaWindow>(copied);
        BankedResets = bankedResets;
        PlanLabel = trimmedPlan;
        TimeBasis = timeBasis;
    }

    public QuotaAccount Account { get; }

    public QuotaSource Source { get; }

    public static QuotaObservation WithProviderSource(
        QuotaAccount account,
        QuotaSource source,
        DateTimeOffset observedAt,
        DateTimeOffset acquiredAt,
        IReadOnlyList<QuotaWindow> windows,
        BankedResets? bankedResets,
        string? planLabel) =>
        new(
            account,
            source,
            observedAt,
            acquiredAt,
            windows,
            bankedResets,
            planLabel,
            QuotaObservationTimeBasis.ProviderSource);

    /// <summary>Presentation must label this time as an acquisition time, not as a provider time.</summary>
    public static QuotaObservation WithAcquisitionFallback(
        QuotaAccount account,
        QuotaSource source,
        DateTimeOffset acquiredAt,
        IReadOnlyList<QuotaWindow> windows,
        BankedResets? bankedResets,
        string? planLabel) =>
        new(
            account,
            source,
            acquiredAt,
            acquiredAt,
            windows,
            bankedResets,
            planLabel,
            QuotaObservationTimeBasis.AcquisitionFallback);

    public static QuotaObservation WithLocalContentReceipt(
        QuotaAccount account,
        QuotaSource source,
        DateTimeOffset contentReceivedAt,
        DateTimeOffset lastReceivedAt,
        IReadOnlyList<QuotaWindow> windows,
        string? planLabel = null) =>
        new(
            account,
            source,
            contentReceivedAt,
            lastReceivedAt,
            windows,
            bankedResets: null,
            planLabel,
            QuotaObservationTimeBasis.LocalContentReceipt);

    /// <summary>
    /// The provider time, the content receipt of a passive source, or the acquisition time as a
    /// fallback. It is not the time of a later refresh.
    /// </summary>
    public DateTimeOffset ObservedAt { get; }

    /// <summary>The last successful sync or local receipt.</summary>
    public DateTimeOffset AcquiredAt { get; }

    public QuotaObservationTimeBasis TimeBasis { get; }

    public IReadOnlyList<QuotaWindow> Windows { get; }

    public BankedResets? BankedResets { get; }

    public string? PlanLabel { get; }
}
