using System.Diagnostics;

namespace TemperatureMetricsProbe;

internal static class SamplePrinter
{
    public static void PrintSample(ProbeSample sample)
    {
        Output.Line(FormattableString.Invariant(
            $"sample[{sample.Index}] phase={sample.Phase} elapsedS={sample.Elapsed.TotalSeconds:F1} thermalReadMs={sample.ThermalReadLatency.TotalMilliseconds:F2} levelZeroReadMs={sample.LevelZeroReadLatency.TotalMilliseconds:F2} thermal={(sample.Thermal.IsAvailable ? "ok" : "unavailable")} zones={sample.Thermal.Zones.Count} levelZeroTempReadings={sample.LevelZero.Readings.Count}"));

        if (!sample.Thermal.IsAvailable)
        {
            Output.Line($"  thermal.error={sample.Thermal.Error}");
        }

        foreach (ThermalZoneReading zone in sample.Thermal.Zones)
        {
            Output.Line(FormattableString.Invariant(
                $"  zone name={zone.InstanceName} temperature={FormatTemperature(zone.TemperatureKelvin)} highPrecision={FormatHighPrecision(zone.HighPrecisionTenthsKelvin)} passive={FormatPassive(zone.PassiveLimitPercent)} throttle={FormatThrottle(zone.ThrottleReasons)}"));
        }

        foreach (LevelZeroTemperatureReading reading in sample.LevelZero.Readings)
        {
            Output.Line(FormattableString.Invariant(
                $"  levelZero.sensor[{reading.SensorIndex}] type={LevelZeroTemperatureProbe.DescribeSensorType(reading.SensorType)} subdevice={reading.OnSubdevice} subdeviceId={reading.SubdeviceId} temperatureC={reading.TemperatureCelsius:F1}"));
        }
    }

    public static void PrintSummary(
        Stopwatch total,
        List<double> latencies,
        Process process,
        TimeSpan processCpuStart,
        long workingSetStart,
        int samples)
    {
        process.Refresh();
        double[] sorted = latencies.OrderBy(value => value).ToArray();
        string latency = sorted.Length == 0
            ? "unavailable"
            : FormattableString.Invariant(
                $"min={sorted[0]:F2} median={sorted[sorted.Length / 2]:F2} max={sorted[^1]:F2}");

        Output.Line(FormattableString.Invariant(
            $"summary samples={samples} elapsedS={total.Elapsed.TotalSeconds:F1} readLatencyMs={latency} processCpuMs={(process.TotalProcessorTime - processCpuStart).TotalMilliseconds:F0} workingSetDeltaBytes={process.WorkingSet64 - workingSetStart}"));
    }

    private static string FormatTemperature(CounterValue value) => value.IsValid
        ? FormattableString.Invariant(
            $"{value.Value:F0}K/{ThermalConversions.KelvinToCelsius(value.Value):F2}C")
        : $"unavailable({PdhStatus.Describe(value.Status)})";

    private static string FormatHighPrecision(CounterValue value) => value.IsValid
        ? FormattableString.Invariant(
            $"{value.Value:F0}tenthsK/{ThermalConversions.TenthsKelvinToCelsius(value.Value):F2}C")
        : $"unavailable({PdhStatus.Describe(value.Status)})";

    private static string FormatPassive(CounterValue value) => value.IsValid
        ? FormattableString.Invariant($"{value.Value:F1}%")
        : $"unavailable({PdhStatus.Describe(value.Status)})";

    private static string FormatThrottle(CounterValue value) => value.IsValid
        ? FormattableString.Invariant($"{value.Value:F0}")
        : $"unavailable({PdhStatus.Describe(value.Status)})";
}
