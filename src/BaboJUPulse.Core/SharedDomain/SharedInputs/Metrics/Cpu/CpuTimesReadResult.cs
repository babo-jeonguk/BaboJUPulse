namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;

public enum CpuTimesReadStatus
{
    Success,
    UnsupportedAggregateCoverage,
    Failed,
}

/// <summary>
/// The outcome of one native CPU-time acquisition attempt. A failure and an
/// unsupported processor-group layout remain distinguishable.
/// </summary>
public sealed record CpuTimesReadResult
{
    private CpuTimesReadResult(CpuTimesReadStatus status, CpuTimes? times)
    {
        Status = status;
        Times = times;
    }

    public CpuTimesReadStatus Status { get; }

    public CpuTimes? Times { get; }

    public static CpuTimesReadResult Success(CpuTimes times)
    {
        ArgumentNullException.ThrowIfNull(times);
        return new CpuTimesReadResult(CpuTimesReadStatus.Success, times);
    }

    public static CpuTimesReadResult Unsupported() =>
        new(CpuTimesReadStatus.UnsupportedAggregateCoverage, null);

    public static CpuTimesReadResult Failed() =>
        new(CpuTimesReadStatus.Failed, null);
}
