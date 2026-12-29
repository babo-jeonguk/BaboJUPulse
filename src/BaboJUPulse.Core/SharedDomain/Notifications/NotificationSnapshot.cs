using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Notifications;

/// <summary>
/// <see cref="Percent"/> is null, not zero, without a current verified percentage.
/// <see cref="ContinuityInterrupted"/> reports a break between evaluations that the latest reading hides.
/// </summary>
internal sealed record NotificationResourceObservation(
    double? Percent,
    DateTimeOffset ObservedAt,
    bool ContinuityInterrupted = false);

/// <summary>
/// A null state is no evidence for an alert and no reason to forget one: the read could not be
/// resolved, or the **Account** is just being removed.
/// </summary>
internal sealed record NotificationQuotaSource(QuotaAccountId AccountId, QuotaAccountState? State);

internal sealed record NotificationSnapshot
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
    /// The app passes a source that wall-clock changes do not affect. Without one, as in tests, this is
    /// derived from <see cref="Now"/>.
    /// </summary>
    public long MonotonicTicks { get; }

    public NotificationResourceObservation? Cpu { get; }

    public NotificationResourceObservation? Ram { get; }

    public NotificationResourceObservation? GpuUtilization { get; }

    public NotificationResourceObservation? DedicatedGpuMemory { get; }

    public string? GpuAdapterLabel { get; }

    public IReadOnlyList<NotificationQuotaSource> Quotas { get; }
}
