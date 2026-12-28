namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Ram;

public enum MemoryStatusReadStatus
{
    Success,
    Failed,
}

/// <summary>
/// The outcome of one native physical-memory acquisition attempt.
/// </summary>
public sealed record MemoryStatusReadResult
{
    private MemoryStatusReadResult(MemoryStatusReadStatus status, MemoryStatus? memoryStatus)
    {
        Status = status;
        MemoryStatus = memoryStatus;
    }

    public MemoryStatusReadStatus Status { get; }

    public MemoryStatus? MemoryStatus { get; }

    public static MemoryStatusReadResult Success(MemoryStatus memoryStatus)
    {
        ArgumentNullException.ThrowIfNull(memoryStatus);
        return new MemoryStatusReadResult(MemoryStatusReadStatus.Success, memoryStatus);
    }

    public static MemoryStatusReadResult Failed() =>
        new(MemoryStatusReadStatus.Failed, null);
}
