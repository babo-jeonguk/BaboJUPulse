namespace GpuMetricsProbe;

public static class SelfTest
{
    public static int Run()
    {
        var failures = new List<string>();
        var first = new Luid(0xF961, 0);
        var second = new Luid(0x1121D, 0);

        Check(
            EngineInstanceParser.TryParse(
                "pid_1234_luid_0x00000000_0x0000F961_phys_0_eng_0_engtype_3D",
                out EngineInstance parsed)
            && parsed.ProcessId == 1234
            && parsed.AdapterLuid == first
            && parsed.PhysicalEngine == 0
            && parsed.EngineIndex == 0
            && parsed.EngineType == "3D",
            "observed engine instance shape parses",
            failures);

        Check(
            EngineInstanceParser.TryParse(
                "pid_7_luid_0x00000000_0x0000F961_phys_0_eng_12_engtype_",
                out EngineInstance emptyType)
            && emptyType.EngineType.Length == 0,
            "empty engine type parses",
            failures);

        Check(
            !EngineInstanceParser.TryParse(
                "pid_1_luid_0x00000000_0x0000F961_eng_0_engtype_3D",
                out _),
            "engine instance without phys is rejected",
            failures);

        Check(
            AdapterMemoryInstanceParser.TryParse(
                "luid_0x00000000_0x0000F961_phys_0",
                out Luid memoryLuid,
                out uint memoryNode)
            && memoryLuid == first
            && memoryNode == 0,
            "adapter memory instance shape parses",
            failures);

        Check(
            !AdapterMemoryInstanceParser.TryParse(
                "luid_0x00000000_0x0000F961_phys_0_part_0",
                out _,
                out _),
            "partitioned memory instance is rejected by the adapter parser",
            failures);

        CheckSameEngineSum(first, failures);
        CheckDifferentEnginesDoNotSum(first, failures);
        CheckAdaptersRemainSeparate(first, second, failures);
        CheckInvalidStatusIsUnavailable(first, failures);
        CheckOverRangeIsRejected(first, failures);
        CheckSaturationNoiseIsAccepted(first, failures);
        CheckObservedSaturationNoiseIsAccepted(first, failures);
        CheckAvailableZero(first, failures);
        CheckDuplicateInstanceNames(first, failures);
        CheckEmptyIsUnavailable(first, failures);
        CheckEngineTypeConflict(first, failures);
        CheckMemoryAggregation(first, failures);
        CheckMemoryZeroCapacity(first, failures);
        CheckMemoryOverCapacity(first, failures);
        CheckMemoryMissing(first, failures);
        CheckMemoryAmbiguous(first, failures);
        CheckMemoryInvalidStatus(first, failures);
        CheckSharedIsNotDedicated(first, failures);
        CheckSoftwareFlag(failures);

        foreach (string failure in failures)
        {
            Console.WriteLine($"self-test FAIL: {failure}");
        }

        int total = 24;
        Console.WriteLine($"self-test: {(failures.Count == 0 ? "PASS" : "FAIL")} ({total - failures.Count}/{total})");
        return failures.Count == 0 ? 0 : 1;
    }

    private static void CheckSameEngineSum(Luid luid, List<string> failures)
    {
        var readings = new[]
        {
            Reading(luid, 0, 0, "3D", 10, 40),
            Reading(luid, 0, 0, "3D", 11, 35),
            Reading(luid, 0, 0, "3D", 12, 10),
            Reading(luid, 0, 1, "Copy", 10, 20),
        };

        AdapterUtilization? result = GpuAggregation.AggregateBusiestEngine(luid, readings, out string? reason);
        Check(
            result is not null
            && Math.Abs(result.Value.Percent - 85.0) < 0.0001
            && result.Value.ProcessCount == 3
            && Math.Abs(result.Value.MaxProcessPercent - 40.0) < 0.0001,
            $"same-engine process contributions sum to 85 (reason={reason})",
            failures);
    }

    private static void CheckDifferentEnginesDoNotSum(Luid luid, List<string> failures)
    {
        var readings = new[]
        {
            Reading(luid, 0, 0, "3D", 10, 80),
            Reading(luid, 0, 1, "Copy", 10, 100),
            Reading(luid, 0, 2, "VideoDecode", 10, 30),
        };

        AdapterUtilization? result = GpuAggregation.AggregateBusiestEngine(luid, readings, out _);
        Check(
            result is not null && Math.Abs(result.Value.Percent - 100.0) < 0.0001,
            "distinct engines use the busiest engine rather than their sum",
            failures);
    }

    private static void CheckAdaptersRemainSeparate(Luid first, Luid second, List<string> failures)
    {
        var readings = new[]
        {
            Reading(first, 0, 0, "3D", 10, 90),
            Reading(second, 0, 0, "3D", 10, 70),
        };

        AdapterUtilization? firstResult = GpuAggregation.AggregateBusiestEngine(first, readings, out _);
        AdapterUtilization? secondResult = GpuAggregation.AggregateBusiestEngine(second, readings, out _);
        Check(
            firstResult is not null
            && secondResult is not null
            && Math.Abs(firstResult.Value.Percent - 90.0) < 0.0001
            && Math.Abs(secondResult.Value.Percent - 70.0) < 0.0001,
            "adapters are aggregated separately",
            failures);
    }

    private static void CheckInvalidStatusIsUnavailable(Luid luid, List<string> failures)
    {
        var readings = new[]
        {
            Reading(luid, 0, 0, "3D", 10, 50),
            Reading(luid, 0, 0, "3D", 11, 0, PdhStatus.CStatusInvalidData),
        };

        AdapterUtilization? result = GpuAggregation.AggregateBusiestEngine(luid, readings, out string? reason);
        Check(
            result is null && reason is not null,
            "an invalid engine instance status makes the adapter unavailable",
            failures);
    }

    private static void CheckOverRangeIsRejected(Luid luid, List<string> failures)
    {
        var readings = new[]
        {
            Reading(luid, 0, 0, "3D", 10, 70),
            Reading(luid, 0, 0, "3D", 11, 60),
        };

        AdapterUtilization? result = GpuAggregation.AggregateBusiestEngine(luid, readings, out string? reason);
        Check(
            result is null && reason is not null,
            "summed engine utilization above 100 is rejected without clamping",
            failures);
    }

    private static void CheckSaturationNoiseIsAccepted(Luid luid, List<string> failures)
    {
        var readings = new[]
        {
            Reading(luid, 0, 0, "3D", 10, 50.4),
            Reading(luid, 0, 0, "3D", 11, 50.2),
        };

        AdapterUtilization? result = GpuAggregation.AggregateBusiestEngine(luid, readings, out string? reason);
        Check(
            result is not null
            && result.Value.Saturated
            && Math.Abs(result.Value.Percent - 100.6) < 0.0001,
            $"sums within the saturation tolerance keep the raw value and a saturation flag (reason={reason})",
            failures);
    }

    private static void CheckObservedSaturationNoiseIsAccepted(Luid luid, List<string> failures)
    {
        var readings = new[]
        {
            Reading(luid, 0, 0, "3D", 10, 50.9),
            Reading(luid, 0, 0, "3D", 11, 50.9),
        };

        AdapterUtilization? result = GpuAggregation.AggregateBusiestEngine(luid, readings, out string? reason);
        Check(
            result is not null
            && result.Value.Saturated
            && Math.Abs(result.Value.Percent - 101.8) < 0.0001,
            $"the observed 101.8 saturation noise is inside the documented tolerance (reason={reason})",
            failures);
    }

    private static void CheckAvailableZero(Luid luid, List<string> failures)
    {
        var readings = new[]
        {
            Reading(luid, 0, 0, "3D", 10, 0),
        };

        AdapterUtilization? result = GpuAggregation.AggregateBusiestEngine(luid, readings, out _);
        Check(
            result is not null && result.Value.Percent == 0,
            "a valid zero utilization is available zero",
            failures);
    }

    private static void CheckDuplicateInstanceNames(Luid luid, List<string> failures)
    {
        const string name = "pid_10_luid_0x00000000_0x0000F961_phys_0_eng_0_engtype_3D";
        var readings = new[]
        {
            Reading(luid, 0, 0, "3D", 10, 30, name: name),
            Reading(luid, 0, 0, "3D", 10, 30, name: name),
        };

        AdapterUtilization? result = GpuAggregation.AggregateBusiestEngine(luid, readings, out string? reason);
        Check(
            result is null && reason is not null,
            "duplicate engine instance names are rejected",
            failures);
    }

    private static void CheckEmptyIsUnavailable(Luid luid, List<string> failures)
    {
        AdapterUtilization? result = GpuAggregation.AggregateBusiestEngine(luid, [], out string? reason);
        Check(
            result is null && reason is not null,
            "no engine instances is unavailable rather than zero",
            failures);
    }

    private static void CheckEngineTypeConflict(Luid luid, List<string> failures)
    {
        var readings = new[]
        {
            Reading(luid, 0, 0, "3D", 10, 20),
            Reading(luid, 0, 0, "Copy", 11, 20),
        };

        AdapterUtilization? result = GpuAggregation.AggregateBusiestEngine(luid, readings, out string? reason);
        Check(
            result is null && reason is not null,
            "conflicting engine types for one physical engine are rejected",
            failures);
    }

    private static void CheckMemoryAggregation(Luid luid, List<string> failures)
    {
        AdapterMemory? result = GpuAggregation.AggregateAdapterMemory(
            luid,
            Memory(luid, dedicated: 64, shared: 600),
            dedicatedCapacity: 128,
            out string? reason);
        Check(
            result is not null
            && result.Value.DedicatedUsed == 64
            && result.Value.SharedUsed == 600
            && result.Value.DedicatedPercent is not null
            && Math.Abs(result.Value.DedicatedPercent.Value - 50.0) < 0.0001,
            $"valid dedicated and shared memory remain separate (reason={reason})",
            failures);
    }

    private static void CheckMemoryZeroCapacity(Luid luid, List<string> failures)
    {
        AdapterMemory? result = GpuAggregation.AggregateAdapterMemory(
            luid,
            Memory(luid, dedicated: 0, shared: 600),
            dedicatedCapacity: 0,
            out string? reason);
        Check(
            result is not null
            && result.Value.DedicatedPercent is null
            && reason is null
            && result.Value.DedicatedPercentUnavailableReason is not null,
            "zero dedicated capacity leaves percentage unavailable and bytes intact",
            failures);
    }

    private static void CheckMemoryOverCapacity(Luid luid, List<string> failures)
    {
        AdapterMemory? result = GpuAggregation.AggregateAdapterMemory(
            luid,
            Memory(luid, dedicated: 256, shared: 600),
            dedicatedCapacity: 128,
            out string? reason);
        Check(
            result is not null
            && result.Value.DedicatedUsed == 256
            && result.Value.DedicatedPercent is null
            && reason is null,
            "dedicated usage above capacity keeps bytes and withholds percentage",
            failures);
    }

    private static void CheckMemoryMissing(Luid luid, List<string> failures)
    {
        var readings = new[]
        {
            new MemoryReading(
                GpuMemoryKind.DedicatedUsage,
                "luid_0x00000000_0x0000F961_phys_0",
                luid,
                0,
                PdhStatus.CStatusValidData,
                64),
        };

        AdapterMemory? result = GpuAggregation.AggregateAdapterMemory(
            luid,
            readings,
            dedicatedCapacity: 128,
            out string? reason);
        Check(
            result is null && reason is not null,
            "missing shared memory instance is unavailable",
            failures);
    }

    private static void CheckMemoryAmbiguous(Luid luid, List<string> failures)
    {
        var readings = new[]
        {
            new MemoryReading(
                GpuMemoryKind.DedicatedUsage,
                "luid_0x00000000_0x0000F961_phys_0",
                luid,
                0,
                PdhStatus.CStatusValidData,
                64),
            new MemoryReading(
                GpuMemoryKind.DedicatedUsage,
                "luid_0x00000000_0x0000F961_phys_0",
                luid,
                0,
                PdhStatus.CStatusValidData,
                64),
            new MemoryReading(
                GpuMemoryKind.SharedUsage,
                "luid_0x00000000_0x0000F961_phys_0",
                luid,
                0,
                PdhStatus.CStatusValidData,
                600),
        };

        AdapterMemory? result = GpuAggregation.AggregateAdapterMemory(
            luid,
            readings,
            dedicatedCapacity: 128,
            out string? reason);
        Check(
            result is null && reason is not null,
            "ambiguous memory instances are rejected",
            failures);
    }

    private static void CheckMemoryInvalidStatus(Luid luid, List<string> failures)
    {
        var readings = new[]
        {
            new MemoryReading(
                GpuMemoryKind.DedicatedUsage,
                "luid_0x00000000_0x0000F961_phys_0",
                luid,
                0,
                PdhStatus.CStatusInvalidData,
                64),
            new MemoryReading(
                GpuMemoryKind.SharedUsage,
                "luid_0x00000000_0x0000F961_phys_0",
                luid,
                0,
                PdhStatus.CStatusValidData,
                600),
        };

        AdapterMemory? result = GpuAggregation.AggregateAdapterMemory(
            luid,
            readings,
            dedicatedCapacity: 128,
            out string? reason);
        Check(
            result is null && reason is not null,
            "invalid memory instance status is unavailable",
            failures);
    }

    private static void CheckSharedIsNotDedicated(Luid luid, List<string> failures)
    {
        AdapterMemory? result = GpuAggregation.AggregateAdapterMemory(
            luid,
            Memory(luid, dedicated: 0, shared: 600),
            dedicatedCapacity: 128,
            out _);
        Check(
            result is not null
            && result.Value.DedicatedUsed == 0
            && result.Value.SharedUsed == 600
            && result.Value.DedicatedPercent == 0,
            "shared memory is not folded into dedicated memory",
            failures);
    }

    private static void CheckSoftwareFlag(List<string> failures)
    {
        var software = new AdapterInfo(
            1,
            "Software Adapter",
            0,
            0,
            2,
            0,
            0,
            0,
            new Luid(1, 0),
            0,
            0,
            true);
        var hardware = software with { Flags = 0, Description = "Hardware Adapter" };
        Check(
            software.IsSoftware && !hardware.IsSoftware,
            "software adapter flag is recognized",
            failures);
    }

    private static EngineReading Reading(
        Luid luid,
        uint physicalEngine,
        uint engineIndex,
        string engineType,
        uint processId,
        double utilization,
        uint status = PdhStatus.CStatusValidData,
        string? name = null)
    {
        string instanceName = name
            ?? $"pid_{processId}_luid_0x{luid.HighPart:X8}_0x{luid.LowPart:X8}_phys_{physicalEngine}_eng_{engineIndex}_engtype_{engineType}";
        var instance = new EngineInstance(
            processId,
            luid,
            physicalEngine,
            engineIndex,
            engineType,
            instanceName);
        return new EngineReading(instance, status, utilization);
    }

    private static IReadOnlyList<MemoryReading> Memory(Luid luid, ulong dedicated, ulong shared)
    {
        string name = $"luid_0x{luid.HighPart:X8}_0x{luid.LowPart:X8}_phys_0";
        return
        [
            new MemoryReading(GpuMemoryKind.DedicatedUsage, name, luid, 0, PdhStatus.CStatusValidData, dedicated),
            new MemoryReading(GpuMemoryKind.SharedUsage, name, luid, 0, PdhStatus.CStatusValidData, shared),
        ];
    }

    private static void Check(bool condition, string name, List<string> failures)
    {
        if (!condition)
        {
            failures.Add(name);
        }
    }
}
