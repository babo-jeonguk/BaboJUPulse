using System.Diagnostics;
using System.Globalization;

namespace GpuMetricsProbe;

public sealed class SampleAccumulator
{
    private readonly List<double> _collectLatencies = [];
    private readonly List<double> _formatLatencies = [];
    private readonly List<double> _totalLatencies = [];
    private readonly Dictionary<int, List<double>> _utilizationValues = [];
    private readonly Dictionary<int, List<ulong>> _dedicatedValues = [];
    private readonly Dictionary<int, List<ulong>> _sharedValues = [];
    private readonly Dictionary<int, int> _utilizationUnavailable = [];
    private readonly Dictionary<int, int> _memoryUnavailable = [];

    public static void PrintCpuDelta(Process process, ref TimeSpan lastCpu, int sampleIndex)
    {
        process.Refresh();
        TimeSpan currentCpu = process.TotalProcessorTime;
        Console.WriteLine(
            $"sample[{sampleIndex}].intervalCpuMs={(currentCpu - lastCpu).TotalMilliseconds.ToString("F1", CultureInfo.InvariantCulture)}");
        lastCpu = currentCpu;
    }

    public void Add(GpuSample sample, IReadOnlyList<AdapterSample> results)
    {
        _collectLatencies.Add(sample.CollectMilliseconds);
        _formatLatencies.Add(sample.FormatMilliseconds);
        _totalLatencies.Add(sample.CollectMilliseconds + sample.FormatMilliseconds);

        foreach (AdapterSample result in results)
        {
            if (result.Utilization is null)
            {
                Increment(_utilizationUnavailable, result.Index);
            }
            else
            {
                AddValue(_utilizationValues, result.Index, result.Utilization.Value.Percent);
            }

            if (result.Memory is null)
            {
                Increment(_memoryUnavailable, result.Index);
            }
            else
            {
                AddValue(_dedicatedValues, result.Index, result.Memory.Value.DedicatedUsed);
                AddValue(_sharedValues, result.Index, result.Memory.Value.SharedUsed);
            }
        }
    }

    public void Print(
        ProbeOptions options,
        Process process,
        TimeSpan elapsed,
        TimeSpan startCpu,
        TimeSpan startUser,
        TimeSpan startKernel,
        long startWorkingSet,
        long startPrivate)
    {
        Console.WriteLine(
            $"summary.sampling: samples={options.Samples}"
            + $" intervalMs={options.Interval.TotalMilliseconds.ToString("F0", CultureInfo.InvariantCulture)}"
            + $" logicalCpus={Environment.ProcessorCount}"
            + $" durationMs={elapsed.TotalMilliseconds.ToString("F0", CultureInfo.InvariantCulture)}");

        TimeSpan cpu = process.TotalProcessorTime - startCpu;
        TimeSpan user = process.UserProcessorTime - startUser;
        TimeSpan kernel = process.PrivilegedProcessorTime - startKernel;
        Console.WriteLine(
            $"summary.process: userMs={user.TotalMilliseconds.ToString("F1", CultureInfo.InvariantCulture)}"
            + $" kernelMs={kernel.TotalMilliseconds.ToString("F1", CultureInfo.InvariantCulture)}"
            + $" totalCpuMs={cpu.TotalMilliseconds.ToString("F1", CultureInfo.InvariantCulture)}"
            + $" workingSetDeltaBytes={process.WorkingSet64 - startWorkingSet}"
            + $" privateBytesDelta={process.PrivateMemorySize64 - startPrivate}"
            + $" workingSetBytes={process.WorkingSet64}"
            + $" privateBytes={process.PrivateMemorySize64}");

        Console.WriteLine(
            $"summary.latencyMs: collect={FormatStats(_collectLatencies)}"
            + $" format={FormatStats(_formatLatencies)}"
            + $" total={FormatStats(_totalLatencies)}");

        foreach (int index in _utilizationValues.Keys.Union(_dedicatedValues.Keys).Order())
        {
            _utilizationUnavailable.TryGetValue(index, out int utilizationUnavailable);
            _memoryUnavailable.TryGetValue(index, out int memoryUnavailable);
            int utilizationAvailable = _utilizationValues.TryGetValue(index, out List<double>? utilization)
                ? utilization.Count
                : 0;
            int dedicatedAvailable = _dedicatedValues.TryGetValue(index, out List<ulong>? dedicated)
                ? dedicated.Count
                : 0;
            int sharedAvailable = _sharedValues.TryGetValue(index, out List<ulong>? shared) ? shared.Count : 0;
            Console.WriteLine(
                $"summary.adapter[{index}]: utilizationAvailable={utilizationAvailable}"
                + $" utilizationUnavailable={utilizationUnavailable}"
                + $" utilization={FormatStats(utilization ?? [])}"
                + $" dedicatedAvailable={dedicatedAvailable}"
                + $" dedicatedBytes={FormatBytesStats(dedicated ?? [])}"
                + $" sharedAvailable={sharedAvailable}"
                + $" sharedBytes={FormatBytesStats(shared ?? [])}"
                + $" memoryUnavailable={memoryUnavailable}");
        }
    }

    private static string FormatStats(List<double> values)
    {
        if (values.Count == 0)
        {
            return "n/a";
        }

        double min = values.Min();
        double max = values.Max();
        double average = values.Average();
        return $"min={min.ToString("F2", CultureInfo.InvariantCulture)}"
            + $" avg={average.ToString("F2", CultureInfo.InvariantCulture)}"
            + $" max={max.ToString("F2", CultureInfo.InvariantCulture)}";
    }

    private static string FormatBytesStats(List<ulong> values)
    {
        if (values.Count == 0)
        {
            return "n/a";
        }

        ulong min = values.Min();
        ulong max = values.Max();
        double average = values.Average(value => (double)value);
        return $"min={min} avg={average.ToString("F0", CultureInfo.InvariantCulture)} max={max}";
    }

    private static void AddValue<TKey>(Dictionary<TKey, List<double>> values, TKey key, double value)
        where TKey : notnull
    {
        if (!values.TryGetValue(key, out List<double>? list))
        {
            list = [];
            values[key] = list;
        }

        list.Add(value);
    }

    private static void AddValue<TKey>(Dictionary<TKey, List<ulong>> values, TKey key, ulong value)
        where TKey : notnull
    {
        if (!values.TryGetValue(key, out List<ulong>? list))
        {
            list = [];
            values[key] = list;
        }

        list.Add(value);
    }

    private static void Increment<TKey>(Dictionary<TKey, int> values, TKey key)
        where TKey : notnull
    {
        values.TryGetValue(key, out int current);
        values[key] = current + 1;
    }
}
