using System.Diagnostics;

namespace TemperatureMetricsProbe;

internal sealed record ProbeSample(
    int Index,
    string Phase,
    TimeSpan Elapsed,
    TimeSpan ThermalReadLatency,
    TimeSpan LevelZeroReadLatency,
    ThermalZoneReadResult Thermal,
    LevelZeroReadResult LevelZero);

internal static class ProbeRunner
{
    private const double SafetyLimitCelsius = 90.0;

    public static async Task<int> RunAsync(ProbeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        EnvironmentProbe.PrintHeader();
        EnvironmentProbe.PrintVendorPresence();

        var thermalInit = Stopwatch.StartNew();
        using PdhThermalZoneReader? thermalReader = PdhThermalZoneReader.TryOpen(out string? thermalOpenError);
        thermalInit.Stop();
        Output.Line(FormattableString.Invariant(
            $"thermalZone.initMs={thermalInit.Elapsed.TotalMilliseconds:F2}"));

        if (thermalReader is null)
        {
            Output.Line($"thermalZone.counter=unavailable reason={thermalOpenError}");
        }
        else
        {
            Output.Line(
                "thermalZone.counter=available counterSet=Thermal Zone Information source=ACPI thermal zone (not CPU package)");
        }

        var levelZeroInit = Stopwatch.StartNew();
        LevelZeroTemperatureProbe? levelZero = LevelZeroTemperatureProbe.TryCreate(out string? levelZeroError);
        levelZeroInit.Stop();
        Output.Line(FormattableString.Invariant(
            $"levelZero.initMs={levelZeroInit.Elapsed.TotalMilliseconds:F2}"));

        if (levelZero is null)
        {
            Output.Line($"levelZero.runtime=unavailable reason={levelZeroError}");
        }
        else
        {
            Output.Line(FormattableString.Invariant($"levelZero.runtime=available devices={levelZero.Devices.Count}"));
            EnvironmentProbe.PrintLevelZeroDevices(levelZero);
        }

        using var process = Process.GetCurrentProcess();
        await RunSamplingAsync(options, thermalReader, levelZero, process).ConfigureAwait(false);
        return 0;
    }

    private static async Task RunSamplingAsync(
        ProbeOptions options,
        PdhThermalZoneReader? thermalReader,
        LevelZeroTemperatureProbe? levelZero,
        Process process)
    {
        TimeSpan processCpuStart = process.TotalProcessorTime;
        long workingSetStart = process.WorkingSet64;
        var total = Stopwatch.StartNew();
        var latencies = new List<double>();
        int sampleIndex = 0;

        for (int index = 0; index < options.Samples; index++)
        {
            ProbeSample sample = TakeSample(sampleIndex++, "baseline", thermalReader, levelZero, total, latencies);
            if (IsUnsafe(sample))
            {
                Output.Line("safety.baseline=thermal-zone-at-or-above-limit");
            }

            if (index + 1 < options.Samples)
            {
                await Task.Delay(options.Interval, CancellationToken.None).ConfigureAwait(false);
            }
        }

        if (options.WorkloadDuration > TimeSpan.Zero)
        {
            using var workload = new CpuWorkload();
            workload.Start(options.WorkloadDuration);
            int workloadSamples = Math.Clamp(
                (int)Math.Ceiling(options.WorkloadDuration / options.Interval),
                1,
                options.Samples);
            bool safetyStop = false;

            for (int index = 0; index < workloadSamples; index++)
            {
                ProbeSample sample = TakeSample(sampleIndex++, "workload", thermalReader, levelZero, total, latencies);
                if (IsUnsafe(sample))
                {
                    safetyStop = true;
                    break;
                }

                if (index + 1 < workloadSamples)
                {
                    await Task.Delay(options.Interval, CancellationToken.None).ConfigureAwait(false);
                }
            }

            await workload.StopAsync().ConfigureAwait(false);
            Output.Line(FormattableString.Invariant(
                $"workload.stopped requestedSeconds={options.WorkloadDuration.TotalSeconds:F0} safetyStop={safetyStop}"));

            for (int index = 0; index < options.RecoverySamples; index++)
            {
                _ = TakeSample(sampleIndex++, "recovery", thermalReader, levelZero, total, latencies);
                if (index + 1 < options.RecoverySamples)
                {
                    await Task.Delay(options.Interval, CancellationToken.None).ConfigureAwait(false);
                }
            }
        }

        total.Stop();
        SamplePrinter.PrintSummary(total, latencies, process, processCpuStart, workingSetStart, sampleIndex);
    }

    private static ProbeSample TakeSample(
        int index,
        string phase,
        PdhThermalZoneReader? thermalReader,
        LevelZeroTemperatureProbe? levelZero,
        Stopwatch elapsed,
        List<double> latencies)
    {
        var thermalWatch = Stopwatch.StartNew();
        ThermalZoneReadResult thermal = thermalReader?.Read()
            ?? ThermalZoneReadResult.Failed("PDH thermal-zone reader is unavailable");
        thermalWatch.Stop();

        var levelZeroWatch = Stopwatch.StartNew();
        LevelZeroReadResult levelZeroResult = levelZero?.Read()
            ?? LevelZeroReadResult.Failed("Level Zero runtime is unavailable");
        levelZeroWatch.Stop();
        latencies.Add(thermalWatch.Elapsed.TotalMilliseconds);

        var sample = new ProbeSample(
            index,
            phase,
            elapsed.Elapsed,
            thermalWatch.Elapsed,
            levelZeroWatch.Elapsed,
            thermal,
            levelZeroResult);
        SamplePrinter.PrintSample(sample);
        return sample;
    }

    private static bool IsUnsafe(ProbeSample sample)
    {
        foreach (ThermalZoneReading zone in sample.Thermal.Zones)
        {
            if (zone.TemperatureKelvin.IsValid
                && ThermalConversions.KelvinToCelsius(zone.TemperatureKelvin.Value) >= SafetyLimitCelsius)
            {
                return true;
            }

            if (zone.HighPrecisionTenthsKelvin.IsValid
                && ThermalConversions.TenthsKelvinToCelsius(zone.HighPrecisionTenthsKelvin.Value) >= SafetyLimitCelsius)
            {
                return true;
            }
        }

        return false;
    }
}
