using System.Globalization;

namespace GpuMetricsProbe;

public sealed record ProbeOptions(
    int Samples,
    TimeSpan Interval,
    int WorkloadSeconds,
    int WorkloadWarmupSamples,
    bool RawIds,
    bool SelfTest,
    bool ShowHelp)
{
    public static ProbeOptions Parse(string[] args)
    {
        int samples = 5;
        int intervalMilliseconds = 2000;
        int workloadSeconds = 0;
        int workloadWarmupSamples = 2;
        bool rawIds = false;
        bool selfTest = false;
        bool showHelp = false;

        for (int index = 0; index < args.Length; index++)
        {
            string argument = args[index];
            switch (argument)
            {
                case "--samples":
                    samples = ReadInt(args, ref index, argument);
                    break;
                case "--interval-ms":
                    intervalMilliseconds = ReadInt(args, ref index, argument);
                    break;
                case "--workload-seconds":
                    workloadSeconds = ReadInt(args, ref index, argument);
                    break;
                case "--workload-warmup-samples":
                    workloadWarmupSamples = ReadInt(args, ref index, argument);
                    break;
                case "--raw-ids":
                    rawIds = true;
                    break;
                case "--self-test":
                    selfTest = true;
                    break;
                case "--help" or "-h" or "/?":
                    showHelp = true;
                    break;
                default:
                    throw new ArgumentException($"Unknown option: {argument}", nameof(args));
            }
        }

        if (samples <= 0)
        {
            throw new ArgumentException("--samples must be greater than zero.", nameof(args));
        }

        if (intervalMilliseconds <= 0)
        {
            throw new ArgumentException("--interval-ms must be greater than zero.", nameof(args));
        }

        if (workloadSeconds < 0)
        {
            throw new ArgumentException("--workload-seconds cannot be negative.", nameof(args));
        }

        if (workloadWarmupSamples < 0)
        {
            throw new ArgumentException("--workload-warmup-samples cannot be negative.", nameof(args));
        }

        return new ProbeOptions(
            samples,
            TimeSpan.FromMilliseconds(intervalMilliseconds),
            workloadSeconds,
            workloadWarmupSamples,
            rawIds,
            selfTest,
            showHelp);
    }

    public static void PrintHelp()
    {
        Console.WriteLine("GpuMetricsProbe - read-only GPU utilization and memory source probe");
        Console.WriteLine();
        Console.WriteLine("Options:");
        Console.WriteLine("  --samples <n>                 Number of samples. Default: 5");
        Console.WriteLine("  --interval-ms <n>             Sampling interval in milliseconds. Default: 2000");
        Console.WriteLine("  --workload-seconds <n>        Run a bounded headless Edge WebGL workload for n seconds.");
        Console.WriteLine("  --workload-warmup-samples <n> Samples before starting the workload. Default: 2");
        Console.WriteLine("  --raw-ids                     Print raw LUIDs and process IDs. Local debugging only.");
        Console.WriteLine("  --self-test                   Run the controlled aggregation examples and exit.");
        Console.WriteLine("  --help                        Show this help.");
    }

    private static int ReadInt(string[] args, ref int index, string option)
    {
        if (index + 1 >= args.Length)
        {
            throw new ArgumentException($"Missing value for {option}.", nameof(args));
        }

        index++;
        if (!int.TryParse(args[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
        {
            throw new ArgumentException($"Invalid integer for {option}: {args[index]}", nameof(args));
        }

        return value;
    }
}
