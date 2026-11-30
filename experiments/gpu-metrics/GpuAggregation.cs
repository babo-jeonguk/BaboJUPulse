using System.Globalization;

namespace GpuMetricsProbe;

public static class EngineInstanceParser
{
    public static bool TryParse(string name, out EngineInstance instance)
    {
        instance = default;
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        string[] parts = name.Split('_');
        if (parts.Length < 11)
        {
            return false;
        }

        if (parts[0] != "pid"
            || parts[2] != "luid"
            || parts[5] != "phys"
            || parts[7] != "eng"
            || parts[9] != "engtype")
        {
            return false;
        }

        if (!uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint processId))
        {
            return false;
        }

        // Windows renders the LUID as high part first and low part second in
        // these instance names. The tested adapter had a zero high part, so the
        // order could not be distinguished at runtime.
        if (!TryParseHex(parts[3], out uint highPart)
            || !TryParseHex(parts[4], out uint lowPart))
        {
            return false;
        }

        if (!uint.TryParse(parts[6], NumberStyles.None, CultureInfo.InvariantCulture, out uint physicalEngine)
            || !uint.TryParse(parts[8], NumberStyles.None, CultureInfo.InvariantCulture, out uint engineIndex))
        {
            return false;
        }

        string engineType = string.Join('_', parts.Skip(10));
        instance = new EngineInstance(
            processId,
            new Luid(lowPart, unchecked((int)highPart)),
            physicalEngine,
            engineIndex,
            engineType,
            name);
        return true;
    }

    private static bool TryParseHex(string value, out uint result)
    {
        result = 0;
        if (!value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return uint.TryParse(
            value.AsSpan(2),
            NumberStyles.AllowHexSpecifier,
            CultureInfo.InvariantCulture,
            out result);
    }
}

public static class AdapterMemoryInstanceParser
{
    public static bool TryParse(string name, out Luid luid, out uint physicalNode)
    {
        luid = default;
        physicalNode = 0;
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        string[] parts = name.Split('_');
        if (parts.Length != 5 || parts[0] != "luid" || parts[3] != "phys")
        {
            return false;
        }

        if (!TryParseHex(parts[1], out uint highPart)
            || !TryParseHex(parts[2], out uint lowPart)
            || !uint.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out physicalNode))
        {
            return false;
        }

        luid = new Luid(lowPart, unchecked((int)highPart));
        return true;
    }

    private static bool TryParseHex(string value, out uint result)
    {
        result = 0;
        if (!value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return uint.TryParse(
            value.AsSpan(2),
            NumberStyles.AllowHexSpecifier,
            CultureInfo.InvariantCulture,
            out result);
    }
}

public static class GpuAggregation
{
    private const double MaximumEngineUtilization = 100.0;

    // Per-process percentage values are independently rounded. Two processes
    // that each use about half of one engine can sum to slightly more than 100.
    // Keep the raw sum and mark it saturated; reject values clearly outside the
    // measurement tolerance instead of clamping them silently.
    private const double OverRangeTolerance = 2.0;

    public static AdapterUtilization? AggregateBusiestEngine(
        Luid adapterLuid,
        IReadOnlyList<EngineReading> readings,
        out string? unavailableReason)
    {
        unavailableReason = null;
        var matching = readings.Where(reading => reading.Instance.AdapterLuid == adapterLuid).ToList();
        if (matching.Count == 0)
        {
            unavailableReason = "no engine instances for adapter";
            return null;
        }

        if (matching.Select(reading => reading.Instance.InstanceName)
            .Distinct(StringComparer.Ordinal)
            .Count() != matching.Count)
        {
            unavailableReason = "duplicate engine instance names";
            return null;
        }

        foreach (var reading in matching)
        {
            if (!IsValidStatus(reading.Status))
            {
                unavailableReason = $"engine instance status 0x{reading.Status:X8}";
                return null;
            }
        }

        AdapterUtilization? result = null;
        foreach (var group in matching.GroupBy(reading => (reading.Instance.PhysicalEngine, reading.Instance.EngineIndex)))
        {
            var engineTypes = group.Select(reading => reading.Instance.EngineType)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            if (engineTypes.Count != 1)
            {
                unavailableReason = "engine type conflict for one physical engine";
                return null;
            }

            double sum = 0;
            double maximumProcess = 0;
            foreach (var reading in group)
            {
                if (double.IsNaN(reading.Utilization)
                    || double.IsInfinity(reading.Utilization)
                    || reading.Utilization < 0
                    || reading.Utilization > MaximumEngineUtilization + OverRangeTolerance)
                {
                    unavailableReason = "engine utilization outside 0..100";
                    return null;
                }

                sum += reading.Utilization;
                maximumProcess = Math.Max(maximumProcess, reading.Utilization);
            }

            if (sum > MaximumEngineUtilization + OverRangeTolerance)
            {
                unavailableReason = $"summed engine utilization {sum:F2} is outside the measurement tolerance";
                return null;
            }

            if (result is null || sum > result.Value.Percent)
            {
                result = new AdapterUtilization(
                    sum,
                    group.Key.PhysicalEngine,
                    group.Key.EngineIndex,
                    engineTypes[0],
                    matching.Select(reading => (reading.Instance.PhysicalEngine, reading.Instance.EngineIndex))
                        .Distinct()
                        .Count(),
                    group.Select(reading => reading.Instance.ProcessId).Distinct().Count(),
                    maximumProcess,
                    sum > MaximumEngineUtilization);
            }
        }

        return result;
    }

    public static AdapterMemory? AggregateAdapterMemory(
        Luid adapterLuid,
        IReadOnlyList<MemoryReading> readings,
        ulong dedicatedCapacity,
        out string? unavailableReason)
    {
        unavailableReason = null;
        var dedicated = readings
            .Where(reading => reading.AdapterLuid == adapterLuid && reading.Kind == GpuMemoryKind.DedicatedUsage)
            .ToList();
        var shared = readings
            .Where(reading => reading.AdapterLuid == adapterLuid && reading.Kind == GpuMemoryKind.SharedUsage)
            .ToList();

        if (dedicated.Count != 1 || shared.Count != 1)
        {
            unavailableReason = "missing or ambiguous adapter memory instance";
            return null;
        }

        if (!IsValidStatus(dedicated[0].Status) || !IsValidStatus(shared[0].Status))
        {
            unavailableReason = "adapter memory instance status is not valid";
            return null;
        }

        if (dedicated[0].PhysicalNode != shared[0].PhysicalNode)
        {
            unavailableReason = "dedicated and shared instances disagree on physical node";
            return null;
        }

        double? dedicatedPercent = null;
        string? percentReason = null;
        if (dedicatedCapacity == 0)
        {
            percentReason = "dedicated capacity is zero";
        }
        else if (dedicated[0].Value > dedicatedCapacity)
        {
            percentReason = "dedicated usage exceeds dedicated capacity";
        }
        else
        {
            dedicatedPercent = 100.0 * dedicated[0].Value / dedicatedCapacity;
        }

        return new AdapterMemory(
            dedicated[0].Value,
            shared[0].Value,
            dedicatedPercent,
            percentReason,
            dedicated[0].PhysicalNode);
    }

    public static bool IsValidStatus(uint status) => status is 0 or 1;
}
