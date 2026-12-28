using System.Collections.ObjectModel;

namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// What the observation time represents. A provider source time is known only when the
/// provider actually supplied one; otherwise the local acquisition or local content
/// receipt time is a conservative fallback and must not be presented as a source time.
/// </summary>
public enum QuotaObservationTimeBasis
{
    ProviderSource,
    LocalContentReceipt,
    AcquisitionFallback,
}

/// <summary>
/// The observed quota state of one <see cref="QuotaAccount"/>. It carries the source
/// and acquisition times, zero or more provider-defined windows, and an optional
/// banked-reset count. It never contains a provider token, credential, raw protocol
/// field, or another account's data.
/// </summary>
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

    /// <summary>
    /// Creates an observation whose value time is a provider-supplied source time.
    /// </summary>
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

    /// <summary>
    /// Creates an observation whose value time is the actual acquisition time because
    /// the provider did not supply a source timestamp. Presentation must label it as an
    /// acquisition fallback rather than a provider source time.
    /// </summary>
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

    /// <summary>
    /// Creates a passive observation whose value time is a local content receipt. The
    /// last receipt remains separate and the backend source time stays unknown.
    /// </summary>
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
    /// The value-content time: the provider source time when known, a local content
    /// receipt for a passive source, or the acquisition time as an explicit fallback.
    /// It is not the time a later refresh ran.
    /// </summary>
    public DateTimeOffset ObservedAt { get; }

    /// <summary>
    /// When BaboJUPulse last received this observation. It is the last successful sync
    /// or local receipt time and is separate from the value-content time.
    /// </summary>
    public DateTimeOffset AcquiredAt { get; }

    public QuotaObservationTimeBasis TimeBasis { get; }

    public IReadOnlyList<QuotaWindow> Windows { get; }

    public BankedResets? BankedResets { get; }

    public string? PlanLabel { get; }
}
