using System.Globalization;

namespace TemperatureMetricsProbe;

internal sealed record ProbeOptions(
    int Samples,
    TimeSpan Interval,
    TimeSpan WorkloadDuration,
    int RecoverySamples,
    bool SelfTest,
    bool ShowHelp)
{
    public const string Usage = """
        TemperatureMetricsProbe - read-only Issue #30 diagnostic

        Options:
          --samples <n>             Thermal-zone samples before optional workload (default 6).
          --interval-ms <n>         Sampling interval in milliseconds (default 3000).
          --workload-seconds <n>    Bounded CPU workload duration; 0 disables it (default 0).
          --recovery-samples <n>    Samples after the workload (default 2).
          --self-test               Check structure layouts and pure conversions, then exit.
          --help                    Show this text.

        The probe never elevates, installs a driver, loads LibreHardwareMonitor or PawnIO,
        or changes thermal, fan, clock, voltage, or power settings.
        """;

    public static bool TryParse(string[] args, out ProbeOptions? options, out string? error)
    {
        ArgumentNullException.ThrowIfNull(args);

        int samples = 6;
        int intervalMs = 3000;
        int workloadSeconds = 0;
        int recoverySamples = 2;
        bool selfTest = false;
        bool showHelp = false;

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--samples":
                    if (!TryReadInt(args, ref index, out samples, out error))
                    {
                        options = null;
                        return false;
                    }

                    break;
                case "--interval-ms":
                    if (!TryReadInt(args, ref index, out intervalMs, out error))
                    {
                        options = null;
                        return false;
                    }

                    break;
                case "--workload-seconds":
                    if (!TryReadInt(args, ref index, out workloadSeconds, out error))
                    {
                        options = null;
                        return false;
                    }

                    break;
                case "--recovery-samples":
                    if (!TryReadInt(args, ref index, out recoverySamples, out error))
                    {
                        options = null;
                        return false;
                    }

                    break;
                case "--self-test":
                    selfTest = true;
                    break;
                case "--help":
                    showHelp = true;
                    break;
                default:
                    options = null;
                    error = $"unknown argument: {args[index]}";
                    return false;
            }
        }

        if (!ValidateRange(samples, 1, 60, "--samples", out error)
            || !ValidateRange(intervalMs, 100, 60_000, "--interval-ms", out error)
            || !ValidateRange(workloadSeconds, 0, 60, "--workload-seconds", out error)
            || !ValidateRange(recoverySamples, 0, 20, "--recovery-samples", out error))
        {
            options = null;
            return false;
        }

        options = new ProbeOptions(
            samples,
            TimeSpan.FromMilliseconds(intervalMs),
            TimeSpan.FromSeconds(workloadSeconds),
            recoverySamples,
            selfTest,
            showHelp);
        error = null;
        return true;
    }

    private static bool TryReadInt(string[] args, ref int index, out int value, out string? error)
    {
        if (index + 1 >= args.Length)
        {
            value = 0;
            error = $"missing value for {args[index]}";
            return false;
        }

        string text = args[++index];
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
        {
            error = $"invalid integer for {args[index - 1]}: {text}";
            return false;
        }

        error = null;
        return true;
    }

    private static bool ValidateRange(int value, int minimum, int maximum, string name, out string? error)
    {
        if (value < minimum || value > maximum)
        {
            error = $"{name} must be between {minimum} and {maximum}";
            return false;
        }

        error = null;
        return true;
    }
}
