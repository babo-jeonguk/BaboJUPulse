namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;

/// <summary>
/// Owns the CPU baseline and retained sample. A temporary acquisition failure keeps
/// the baseline so the next successful read can recover. An invalid delta is treated
/// as a counter reset or skew: the baseline is discarded, the next valid read becomes
/// the new baseline, and no value is fabricated for the invalid interval.
/// </summary>
public sealed class CpuUtilizationTracker
{
    private CpuTimes? _baseline;
    private CpuUtilizationSample? _lastAvailable;

    public CpuUtilizationSample? LastAvailable => _lastAvailable;

    public CpuUtilizationReading Observe(CpuTimesReadResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        switch (result.Status)
        {
            case CpuTimesReadStatus.UnsupportedAggregateCoverage:
                return CpuUtilizationReading.Unsupported(_lastAvailable);
            case CpuTimesReadStatus.Failed:
                return CpuUtilizationReading.Failed(_lastAvailable);
            case CpuTimesReadStatus.Success:
                return ObserveSuccess(RequireTimes(result));
            default:
                throw new ArgumentOutOfRangeException(nameof(result), result.Status, "Unknown CPU read status.");
        }
    }

    private CpuUtilizationReading ObserveSuccess(CpuTimes current)
    {
        if (_baseline is null)
        {
            _baseline = current;
            return CpuUtilizationReading.WarmingUp(_lastAvailable);
        }

        if (!CpuUtilizationCalculator.TryCalculate(_baseline, current, out var percent))
        {
            _baseline = null;
            return CpuUtilizationReading.Failed(_lastAvailable);
        }

        var sample = new CpuUtilizationSample(percent, current.ObservedAt);
        _baseline = current;
        _lastAvailable = sample;
        return CpuUtilizationReading.Available(sample);
    }

    private static CpuTimes RequireTimes(CpuTimesReadResult result) =>
        result.Times ?? throw new InvalidOperationException("A successful CPU read result must carry times.");
}
