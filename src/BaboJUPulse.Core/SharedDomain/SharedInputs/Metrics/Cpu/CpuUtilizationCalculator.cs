namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;

/// <summary>
/// Pure CPU delta arithmetic. The caller owns baseline selection and recovery.
/// </summary>
public static class CpuUtilizationCalculator
{
    /// <summary>
    /// Calculates busy-time utilization from a valid previous baseline and a later
    /// observation. Invalid, reset, skewed, or overflowing deltas return false
    /// instead of producing a clamped or substituted value.
    /// </summary>
    public static bool TryCalculate(CpuTimes previous, CpuTimes current, out double percent)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(current);

        percent = 0;
        if (current.Idle < previous.Idle ||
            current.Kernel < previous.Kernel ||
            current.User < previous.User)
        {
            return false;
        }

        var deltaIdle = current.Idle - previous.Idle;
        var deltaKernel = current.Kernel - previous.Kernel;
        var deltaUser = current.User - previous.User;

        if (deltaKernel > ulong.MaxValue - deltaUser)
        {
            return false;
        }

        var total = deltaKernel + deltaUser;
        if (total == 0 || deltaIdle > total)
        {
            return false;
        }

        var utilization = 100.0 * (1.0 - ((double)deltaIdle / total));
        if (!double.IsFinite(utilization) || utilization is < 0 or > 100)
        {
            return false;
        }

        percent = utilization;
        return true;
    }
}
