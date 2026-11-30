using System.Globalization;

namespace GpuMetricsProbe;

public static class SampleOutput
{
    public static void Print(
        GpuSample sample,
        IReadOnlyList<AdapterSample> results,
        IReadOnlyList<AdapterInfo> adapters,
        bool rawIds)
    {
        PrintHeader(sample);
        PrintUnmapped(sample, adapters);

        foreach (AdapterSample result in results)
        {
            AdapterInfo adapter = adapters[result.Index];
            PrintUtilization(adapter, result);
            PrintMemory(adapter, result);
            if (rawIds)
            {
                PrintRaw(adapter, sample);
            }
        }
    }

    private static void PrintHeader(GpuSample sample)
    {
        int engineValid = sample.EngineReadings.Count(reading => GpuAggregation.IsValidStatus(reading.Status));
        int engineInvalid = sample.EngineReadings.Count - engineValid;
        int memoryValid = sample.MemoryReadings.Count(reading => GpuAggregation.IsValidStatus(reading.Status));
        int memoryInvalid = sample.MemoryReadings.Count - memoryValid;

        Console.WriteLine(
            $"sample[{sample.Index}]: collectStatus=0x{sample.CollectStatus:X8} ({PdhStatus.Describe(sample.CollectStatus)})"
            + $" collectMs={sample.CollectMilliseconds.ToString("F3", CultureInfo.InvariantCulture)}"
            + $" formatMs={sample.FormatMilliseconds.ToString("F3", CultureInfo.InvariantCulture)}"
            + $" engineItems={sample.EngineReadings.Count}"
            + $" engineValid={engineValid}"
            + $" engineInvalid={engineInvalid}"
            + $" engineMalformed={sample.MalformedEngineInstances}"
            + $" memoryItems={sample.MemoryReadings.Count}"
            + $" memoryValid={memoryValid}"
            + $" memoryInvalid={memoryInvalid}"
            + $" memoryMalformed={sample.MalformedMemoryInstances}");
    }

    private static void PrintUnmapped(GpuSample sample, IReadOnlyList<AdapterInfo> adapters)
    {
        HashSet<Luid> knownLuids = adapters.Select(adapter => adapter.Luid).ToHashSet();
        int unmappedEngine = sample.EngineReadings.Count(reading => !knownLuids.Contains(reading.Instance.AdapterLuid));
        int unmappedMemory = sample.MemoryReadings.Count(reading => !knownLuids.Contains(reading.AdapterLuid));
        int engineLuids = sample.EngineReadings.Select(reading => reading.Instance.AdapterLuid).Distinct().Count();
        int memoryLuids = sample.MemoryReadings.Select(reading => reading.AdapterLuid).Distinct().Count();
        Console.WriteLine(
            $"sample[{sample.Index}].mapping: engineLuids={engineLuids}"
            + $" unmatchedEngine={unmappedEngine}"
            + $" memoryLuids={memoryLuids}"
            + $" unmatchedMemory={unmappedMemory}");
    }

    private static void PrintUtilization(AdapterInfo adapter, AdapterSample result)
    {
        string prefix = $"  adapter[{adapter.Index}] label=\"{adapter.Description}\"";
        if (result.Utilization is null)
        {
            Console.WriteLine($"{prefix} utilization=unavailable reason={result.UtilizationReason}");
            return;
        }

        AdapterUtilization utilization = result.Utilization.Value;
        Console.WriteLine(
            $"{prefix} utilization={utilization.Percent.ToString("F2", CultureInfo.InvariantCulture)}%"
            + $" engine=phys{utilization.PhysicalEngine}/eng{utilization.EngineIndex}/{DisplayType(utilization.EngineType)}"
            + $" groups={utilization.EngineGroupCount}"
            + $" contributors={utilization.ProcessCount}"
            + $" maxProcess={utilization.MaxProcessPercent.ToString("F2", CultureInfo.InvariantCulture)}%"
            + (utilization.Saturated ? " saturated=true" : string.Empty));
    }

    private static void PrintMemory(AdapterInfo adapter, AdapterSample result)
    {
        string prefix = $"  adapter[{adapter.Index}] label=\"{adapter.Description}\"";
        if (result.Memory is null)
        {
            Console.WriteLine($"{prefix} memory=unavailable reason={result.MemoryReason}");
            return;
        }

        AdapterMemory memory = result.Memory.Value;
        string percent = memory.DedicatedPercent is null
            ? $"unavailable({memory.DedicatedPercentUnavailableReason})"
            : $"{memory.DedicatedPercent.Value.ToString("F2", CultureInfo.InvariantCulture)}%";
        Console.WriteLine(
            $"{prefix} dedicatedUsedBytes={memory.DedicatedUsed}"
            + $" dedicatedCapacityBytes={adapter.DedicatedVideoMemory}"
            + $" dedicatedPercent={percent}"
            + $" sharedUsedBytes={memory.SharedUsed}"
            + $" physicalNode={memory.PhysicalNode}");
    }

    private static void PrintRaw(AdapterInfo adapter, GpuSample sample)
    {
        string pids = string.Join(
            ',',
            sample.EngineReadings
                .Where(reading => reading.Instance.AdapterLuid == adapter.Luid)
                .Select(reading => reading.Instance.ProcessId)
                .Distinct()
                .Order()
                .Select(pid => pid.ToString(CultureInfo.InvariantCulture)));
        Console.WriteLine($"  adapter[{adapter.Index}].raw: luid={adapter.Luid} pids={pids}");
    }

    private static string DisplayType(string engineType) =>
        engineType.Length == 0 ? "(empty)" : engineType;
}
