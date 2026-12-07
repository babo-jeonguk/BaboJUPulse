using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Notifications;

/// <summary>
/// One current resource reading presented to the notification policy. <see cref="Percent"/>
/// is null when the reading is unavailable, unsupported, warming up, stale, retained, or has
/// no verified percentage. A null value is not zero.
/// </summary>
public sealed record NotificationResourceObservation(
    double? Percent,
    DateTimeOffset ObservedAt);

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
    public static NotificationQuotaSource For(
        QuotaAccount account,
        bool isEnabled,
        QuotaAccountState? state)
    {
        ArgumentNullException.ThrowIfNull(account);
        return new NotificationQuotaSource(account, isEnabled, state);
    }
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
        IReadOnlyList<NotificationQuotaSource> quotas)
    {
        ArgumentNullException.ThrowIfNull(quotas);

        var copied = new NotificationQuotaSource[quotas.Count];
        for (var index = 0; index < quotas.Count; index++)
        {
            copied[index] = quotas[index] ??
                throw new ArgumentException("A quota source is required.", nameof(quotas));
        }

        Now = now;
        Cpu = cpu;
        Ram = ram;
        GpuUtilization = gpuUtilization;
        DedicatedGpuMemory = dedicatedGpuMemory;
        GpuAdapterLabel = string.IsNullOrWhiteSpace(gpuAdapterLabel) ? null : gpuAdapterLabel.Trim();
        Quotas = copied;
    }

    public DateTimeOffset Now { get; }

    public NotificationResourceObservation? Cpu { get; }

    public NotificationResourceObservation? Ram { get; }

    public NotificationResourceObservation? GpuUtilization { get; }

    public NotificationResourceObservation? DedicatedGpuMemory { get; }

    public string? GpuAdapterLabel { get; }

    public IReadOnlyList<NotificationQuotaSource> Quotas { get; }
}

/// <summary>
/// The consumer seam between the tray UI delivery path and the notification runtime. The
/// app supplies one implementation; the UI updater only forwards the latest bounded
/// snapshot. No collector or provider request is started by this boundary.
/// </summary>
public interface INotificationObserver
{
    void Observe(NotificationSnapshot snapshot);
}
