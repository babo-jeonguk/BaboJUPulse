namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

public enum GpuCounterReadStatus
{
    Available,
    Baseline,
    CounterUnavailable,
    CollectionFailed,
}

public sealed record GpuCounterRead<T>
{
    internal GpuCounterRead(GpuCounterReadStatus status, IReadOnlyList<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        Status = status;
        Items = items;
    }

    public GpuCounterReadStatus Status { get; }

    public IReadOnlyList<T> Items { get; }
}

public static class GpuCounterRead
{
    public static GpuCounterRead<T> Available<T>(IReadOnlyList<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return new GpuCounterRead<T>(GpuCounterReadStatus.Available, items);
    }

    public static GpuCounterRead<T> Baseline<T>() =>
        new(GpuCounterReadStatus.Baseline, Array.Empty<T>());

    public static GpuCounterRead<T> CounterUnavailable<T>() =>
        new(GpuCounterReadStatus.CounterUnavailable, Array.Empty<T>());

    public static GpuCounterRead<T> CollectionFailed<T>() =>
        new(GpuCounterReadStatus.CollectionFailed, Array.Empty<T>());
}
