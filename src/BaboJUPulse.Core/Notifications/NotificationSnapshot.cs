using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Notifications;

/// <summary>
/// One current resource reading presented to the notification policy. <see cref="Percent"/>
/// is null when the reading is unavailable, unsupported, warming up, stale, retained, or has
/// no verified percentage. A null value is not zero. <see cref="ContinuityInterrupted"/> is
/// set by the feed when a publication between evaluations was unavailable, invalid,
/// below-threshold, or out of order, so a coalesced latest reading cannot hide a break in
/// an incomplete sustained streak. It never supplies recovery evidence by itself.
/// </summary>
public sealed record NotificationResourceObservation(
    double? Percent,
    DateTimeOffset ObservedAt,
    bool ContinuityInterrupted = false);

/// <summary>
/// One Account's current published quota state for notification evaluation. The policy
/// requires an enabled, unsuspended, current Ready observation with no failure; it never
/// calls a provider or changes the account record.
/// </summary>
public sealed record NotificationQuotaSource(
    QuotaAccount Account,
    bool IsEnabled,
    QuotaAccountState? State)
{
}

/// <summary>
/// One bounded evaluation input assembled from the latest published readings and quota
/// states. It contains no sampling history, provider payload, account alias, or formatted
/// presentation string.
/// </summary>
public sealed record NotificationSnapshot
{
    public NotificationSnapshot(
        DateTimeOffset now,
        NotificationResourceObservation? cpu,
        NotificationResourceObservation? ram,
        NotificationResourceObservation? gpuUtilization,
        NotificationResourceObservation? dedicatedGpuMemory,
        string? gpuAdapterLabel,
        IReadOnlyList<NotificationQuotaSource> quotas,
        long? monotonicTicks = null)
    {
        ArgumentNullException.ThrowIfNull(quotas);

        var copied = new NotificationQuotaSource[quotas.Count];
        for (var index = 0; index < quotas.Count; index++)
        {
            copied[index] = quotas[index] ??
                throw new ArgumentException("A quota source is required.", nameof(quotas));
        }

        Now = now;
        MonotonicTicks = monotonicTicks ?? now.UtcTicks;
        Cpu = cpu;
        Ram = ram;
        GpuUtilization = gpuUtilization;
        DedicatedGpuMemory = dedicatedGpuMemory;
        GpuAdapterLabel = string.IsNullOrWhiteSpace(gpuAdapterLabel) ? null : gpuAdapterLabel.Trim();
        Quotas = copied;
    }

    public DateTimeOffset Now { get; }

    /// <summary>
    /// A monotonic timestamp used for cooldown and submission-rate decisions. The app
    /// supplies a source that is not affected by wall-clock changes; tests may omit it and
    /// receive a deterministic fallback derived from <see cref="Now"/>.
    /// </summary>
    public long MonotonicTicks { get; }

    public NotificationResourceObservation? Cpu { get; }

    public NotificationResourceObservation? Ram { get; }

    public NotificationResourceObservation? GpuUtilization { get; }

    public NotificationResourceObservation? DedicatedGpuMemory { get; }

    public string? GpuAdapterLabel { get; }

    public IReadOnlyList<NotificationQuotaSource> Quotas { get; }
}
