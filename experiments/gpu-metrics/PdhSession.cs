using System.Diagnostics;

namespace GpuMetricsProbe;

public sealed class PdhSession : IDisposable
{
    private const string EnginePath = @"\GPU Engine(*)\Utilization Percentage";
    private const string DedicatedPath = @"\GPU Adapter Memory(*)\Dedicated Usage";
    private const string SharedPath = @"\GPU Adapter Memory(*)\Shared Usage";

    private readonly PdhQuery _query;
    private readonly IntPtr _engineCounter;
    private readonly IntPtr _dedicatedCounter;
    private readonly IntPtr _sharedCounter;
    private readonly uint _engineAddStatus;
    private readonly uint _dedicatedAddStatus;
    private readonly uint _sharedAddStatus;

    private PdhSession(
        PdhQuery query,
        IntPtr engineCounter,
        IntPtr dedicatedCounter,
        IntPtr sharedCounter,
        uint engineAddStatus,
        uint dedicatedAddStatus,
        uint sharedAddStatus)
    {
        _query = query;
        _engineCounter = engineCounter;
        _dedicatedCounter = dedicatedCounter;
        _sharedCounter = sharedCounter;
        _engineAddStatus = engineAddStatus;
        _dedicatedAddStatus = dedicatedAddStatus;
        _sharedAddStatus = sharedAddStatus;
    }

    public static PdhSession Create()
    {
        uint openStatus = PdhQuery.TryOpen(out PdhQuery? query);
        if (openStatus != PdhStatus.Success || query is null)
        {
            throw new InvalidOperationException(
                $"PdhOpenQuery failed with 0x{openStatus:X8} ({PdhStatus.Describe(openStatus)}).");
        }

        try
        {
            uint engineStatus = query.AddEnglishCounter(EnginePath, out IntPtr engineCounter);
            if (engineStatus != PdhStatus.Success || engineCounter == IntPtr.Zero)
            {
                throw new InvalidOperationException(
                    $"PdhAddEnglishCounterW failed for '{EnginePath}' with 0x{engineStatus:X8} ({PdhStatus.Describe(engineStatus)}).");
            }

            uint dedicatedStatus = query.AddEnglishCounter(DedicatedPath, out IntPtr dedicatedCounter);
            uint sharedStatus = query.AddEnglishCounter(SharedPath, out IntPtr sharedCounter);

            return new PdhSession(
                query,
                engineCounter,
                dedicatedStatus == PdhStatus.Success ? dedicatedCounter : IntPtr.Zero,
                sharedStatus == PdhStatus.Success ? sharedCounter : IntPtr.Zero,
                engineStatus,
                dedicatedStatus,
                sharedStatus);
        }
        catch (InvalidOperationException)
        {
            query.Dispose();
            throw;
        }
    }

    public void PrintSchema()
    {
        Console.WriteLine(
            $"schema.engine: path=\"{EnginePath}\" add=0x{_engineAddStatus:X8} ({PdhStatus.Describe(_engineAddStatus)})");
        Console.WriteLine(
            $"schema.memory.dedicated: path=\"{DedicatedPath}\" add=0x{_dedicatedAddStatus:X8} ({PdhStatus.Describe(_dedicatedAddStatus)})");
        Console.WriteLine(
            $"schema.memory.shared: path=\"{SharedPath}\" add=0x{_sharedAddStatus:X8} ({PdhStatus.Describe(_sharedAddStatus)})");

        uint firstCollect = _query.Collect();
        Console.WriteLine($"schema.firstCollect: status=0x{firstCollect:X8} ({PdhStatus.Describe(firstCollect)})");

        if (_engineCounter != IntPtr.Zero)
        {
            PdhArrayResult engine = PdhQuery.GetFormattedArray(_engineCounter, PdhFormats.Utilization);
            SchemaOutput.PrintArraySchema("engine", engine, includeTypes: true);
        }

        if (_dedicatedCounter != IntPtr.Zero)
        {
            PdhArrayResult dedicated = PdhQuery.GetFormattedArray(_dedicatedCounter, PdhFormats.Bytes);
            SchemaOutput.PrintArraySchema("memory.dedicated", dedicated, includeTypes: false);
        }

        if (_sharedCounter != IntPtr.Zero)
        {
            PdhArrayResult shared = PdhQuery.GetFormattedArray(_sharedCounter, PdhFormats.Bytes);
            SchemaOutput.PrintArraySchema("memory.shared", shared, includeTypes: false);
        }

        SchemaOutput.PrintLocalizationAndFailureChecks();
    }

    public async Task RunSamplesAsync(IReadOnlyList<AdapterInfo> adapters, ProbeOptions options)
    {
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        TimeSpan startCpu = process.TotalProcessorTime;
        TimeSpan startUser = process.UserProcessorTime;
        TimeSpan startKernel = process.PrivilegedProcessorTime;
        long startWorkingSet = process.WorkingSet64;
        long startPrivate = process.PrivateMemorySize64;

        var stopwatch = Stopwatch.StartNew();
        var accumulator = new SampleAccumulator();
        TimeSpan lastCpu = startCpu;

        WorkloadRunner? workload = null;
        bool workloadStarted = false;
        bool workloadFinished = false;
        DateTimeOffset workloadStartedAt = default;

        try
        {
            for (int index = 0; index < options.Samples; index++)
            {
                if (options.WorkloadSeconds > 0 && !workloadStarted && !workloadFinished
                    && index >= options.WorkloadWarmupSamples)
                {
                    workload = WorkloadRunner.TryStart(out string? workloadError);
                    if (workload is null)
                    {
                        Console.WriteLine($"event: workload=unavailable reason={workloadError}");
                        workloadFinished = true;
                    }
                    else
                    {
                        workloadStarted = true;
                        workloadStartedAt = DateTimeOffset.UtcNow;
                        Console.WriteLine($"event: workload=started sample={index}");
                    }
                }

                if (workloadStarted && !workloadFinished && workload is not null
                    && DateTimeOffset.UtcNow - workloadStartedAt >= TimeSpan.FromSeconds(options.WorkloadSeconds))
                {
                    await workload.StopAsync().ConfigureAwait(false);
                    workloadStarted = false;
                    workloadFinished = true;
                    Console.WriteLine(
                        $"event: workload=stopped sample={index} cleanup={workload.CleanupWarning ?? "ok"}");
                }

                GpuSample sample = TakeSample(index);
                List<AdapterSample> results = SampleEvaluator.Evaluate(sample, adapters);
                SampleOutput.Print(sample, results, adapters, options.RawIds);
                accumulator.Add(sample, results);

                SampleAccumulator.PrintCpuDelta(process, ref lastCpu, index);

                if (index < options.Samples - 1)
                {
                    await Task.Delay(options.Interval).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            if (workloadStarted && workload is not null)
            {
                await workload.StopAsync().ConfigureAwait(false);
                Console.WriteLine($"event: workload=stopped cleanup={workload.CleanupWarning ?? "ok"}");
            }

            if (workload is not null)
            {
                await workload.DisposeAsync().ConfigureAwait(false);
            }
        }

        stopwatch.Stop();
        process.Refresh();
        accumulator.Print(
            options,
            process,
            stopwatch.Elapsed,
            startCpu,
            startUser,
            startKernel,
            startWorkingSet,
            startPrivate);
    }

    public void Dispose() => _query.Dispose();

    private GpuSample TakeSample(int index)
    {
        var collectWatch = Stopwatch.StartNew();
        uint collectStatus = _query.Collect();
        collectWatch.Stop();

        var engineReadings = new List<EngineReading>();
        var memoryReadings = new List<MemoryReading>();
        int malformedEngineInstances = 0;
        int malformedMemoryInstances = 0;

        var formatWatch = Stopwatch.StartNew();
        if (collectStatus == PdhStatus.Success)
        {
            if (_engineCounter != IntPtr.Zero)
            {
                PdhArrayResult engine = PdhQuery.GetFormattedArray(_engineCounter, PdhFormats.Utilization);
                AddEngineReadings(engine, engineReadings, ref malformedEngineInstances);
            }

            if (_dedicatedCounter != IntPtr.Zero)
            {
                PdhArrayResult dedicated = PdhQuery.GetFormattedArray(_dedicatedCounter, PdhFormats.Bytes);
                AddMemoryReadings(GpuMemoryKind.DedicatedUsage, dedicated, memoryReadings, ref malformedMemoryInstances);
            }

            if (_sharedCounter != IntPtr.Zero)
            {
                PdhArrayResult shared = PdhQuery.GetFormattedArray(_sharedCounter, PdhFormats.Bytes);
                AddMemoryReadings(GpuMemoryKind.SharedUsage, shared, memoryReadings, ref malformedMemoryInstances);
            }
        }

        formatWatch.Stop();

        return new GpuSample(
            index,
            collectWatch.Elapsed.TotalMilliseconds,
            formatWatch.Elapsed.TotalMilliseconds,
            collectStatus,
            engineReadings,
            memoryReadings,
            malformedEngineInstances,
            malformedMemoryInstances);
    }

    private static void AddEngineReadings(
        PdhArrayResult array,
        List<EngineReading> readings,
        ref int malformed)
    {
        if (!array.IsSuccess)
        {
            return;
        }

        foreach (PdhFormattedItem item in array.Items)
        {
            if (!EngineInstanceParser.TryParse(item.Name, out EngineInstance instance))
            {
                malformed++;
                continue;
            }

            readings.Add(new EngineReading(instance, item.Status, item.DoubleValue));
        }
    }

    private static void AddMemoryReadings(
        GpuMemoryKind kind,
        PdhArrayResult array,
        List<MemoryReading> readings,
        ref int malformed)
    {
        if (!array.IsSuccess)
        {
            return;
        }

        foreach (PdhFormattedItem item in array.Items)
        {
            if (!AdapterMemoryInstanceParser.TryParse(item.Name, out Luid luid, out uint physicalNode))
            {
                malformed++;
                continue;
            }

            if (item.LargeValue < 0)
            {
                readings.Add(new MemoryReading(
                    kind,
                    item.Name,
                    luid,
                    physicalNode,
                    PdhStatus.CStatusInvalidData,
                    0));
                continue;
            }

            readings.Add(new MemoryReading(
                kind,
                item.Name,
                luid,
                physicalNode,
                item.Status,
                (ulong)item.LargeValue));
        }
    }
}
