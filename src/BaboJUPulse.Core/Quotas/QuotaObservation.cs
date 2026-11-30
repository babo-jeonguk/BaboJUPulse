using System.Collections.ObjectModel;

namespace BaboJUPulse.Core.Quotas;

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
        string? planLabel)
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

        Account = account;
        Source = source;
        ObservedAt = observedAt.ToUniversalTime();
        AcquiredAt = acquiredAt.ToUniversalTime();
        Windows = new ReadOnlyCollection<QuotaWindow>(copied);
        BankedResets = bankedResets;
        PlanLabel = trimmedPlan;
    }

    public QuotaAccount Account { get; }

    public QuotaSource Source { get; }

    /// <summary>
    /// When the provider data was observed, or the actual acquisition time when the
    /// provider has no observation timestamp. It is not the time a later refresh ran.
    /// </summary>
    public DateTimeOffset ObservedAt { get; }

    /// <summary>
    /// When BaboJUPulse received this observation. It is the last successful sync time.
    /// </summary>
    public DateTimeOffset AcquiredAt { get; }

    public IReadOnlyList<QuotaWindow> Windows { get; }

    public BankedResets? BankedResets { get; }

    public string? PlanLabel { get; }
}
