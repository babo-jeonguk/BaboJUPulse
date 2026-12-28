namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

public enum GpuAcquisitionStatus
{
    Success,
    Failed,
    Unsupported,
}

/// <summary>
/// The immutable outcome of one native GPU acquisition. A successful acquisition can
/// still carry a per-counter failure; a failed or unsupported acquisition affects all
/// metrics for that observation.
/// </summary>
public sealed record GpuAcquisitionResult
{
    private GpuAcquisitionResult(
        GpuAcquisitionStatus status,
        GpuUnavailableReason reason,
        IReadOnlyList<GpuAdapterDescriptor> adapters,
        GpuCounterRead<GpuEngineCounterItem> engine,
        GpuCounterRead<GpuMemoryCounterItem> dedicated,
        GpuCounterRead<GpuMemoryCounterItem> shared,
        DateTimeOffset observedAt)
    {
        Status = status;
        Reason = reason;
        Adapters = adapters;
        Engine = engine;
        Dedicated = dedicated;
        Shared = shared;
        ObservedAt = observedAt;
    }

    public GpuAcquisitionStatus Status { get; }

    public GpuUnavailableReason Reason { get; }

    public IReadOnlyList<GpuAdapterDescriptor> Adapters { get; }

    public GpuCounterRead<GpuEngineCounterItem> Engine { get; }

    public GpuCounterRead<GpuMemoryCounterItem> Dedicated { get; }

    public GpuCounterRead<GpuMemoryCounterItem> Shared { get; }

    public DateTimeOffset ObservedAt { get; }

    public static GpuAcquisitionResult Success(
        IReadOnlyList<GpuAdapterDescriptor> adapters,
        GpuCounterRead<GpuEngineCounterItem> engine,
        GpuCounterRead<GpuMemoryCounterItem> dedicated,
        GpuCounterRead<GpuMemoryCounterItem> shared,
        DateTimeOffset observedAt)
    {
        ArgumentNullException.ThrowIfNull(adapters);
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(dedicated);
        ArgumentNullException.ThrowIfNull(shared);

        return new GpuAcquisitionResult(
            GpuAcquisitionStatus.Success,
            GpuUnavailableReason.None,
            adapters,
            engine,
            dedicated,
            shared,
            observedAt);
    }

    public static GpuAcquisitionResult Failed(GpuUnavailableReason reason, DateTimeOffset observedAt)
    {
        RequireFailureReason(reason);
        return new GpuAcquisitionResult(
            GpuAcquisitionStatus.Failed,
            reason,
            Array.Empty<GpuAdapterDescriptor>(),
            GpuCounterRead.CollectionFailed<GpuEngineCounterItem>(),
            GpuCounterRead.CollectionFailed<GpuMemoryCounterItem>(),
            GpuCounterRead.CollectionFailed<GpuMemoryCounterItem>(),
            observedAt);
    }

    public static GpuAcquisitionResult Unsupported(GpuUnavailableReason reason, DateTimeOffset observedAt)
    {
        RequireFailureReason(reason);
        return new GpuAcquisitionResult(
            GpuAcquisitionStatus.Unsupported,
            reason,
            Array.Empty<GpuAdapterDescriptor>(),
            GpuCounterRead.CounterUnavailable<GpuEngineCounterItem>(),
            GpuCounterRead.CounterUnavailable<GpuMemoryCounterItem>(),
            GpuCounterRead.CounterUnavailable<GpuMemoryCounterItem>(),
            observedAt);
    }

    private static void RequireFailureReason(GpuUnavailableReason reason)
    {
        if (reason == GpuUnavailableReason.None)
        {
            throw new ArgumentOutOfRangeException(nameof(reason), "A failed or unsupported acquisition needs a reason.");
        }
    }
}
