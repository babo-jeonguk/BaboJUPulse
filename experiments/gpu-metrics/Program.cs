using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace GpuMetricsProbe;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        ProbeOptions options;
        try
        {
            options = ProbeOptions.Parse(args);
        }
        catch (ArgumentException exception)
        {
            WriteError(exception.Message);
            ProbeOptions.PrintHelp();
            return 2;
        }

        if (options.ShowHelp)
        {
            ProbeOptions.PrintHelp();
            return 0;
        }

        if (options.SelfTest)
        {
            return SelfTest.Run();
        }

        if (!OperatingSystem.IsWindows())
        {
            WriteError("GpuMetricsProbe requires Windows.");
            return 1;
        }

        WriteLine("gpu-metrics-probe");
        PrintEnvironment();

        try
        {
            IReadOnlyList<AdapterInfo> adapters = DxgiApi.EnumerateAdapters();
            PrintAdapters(adapters, options.RawIds);
            using var session = PdhSession.Create();
            session.PrintSchema();
            await session.RunSamplesAsync(adapters, options).ConfigureAwait(false);
            return 0;
        }
        catch (COMException exception)
        {
            WriteError($"DXGI failure: 0x{exception.HResult:X8} {exception.Message}");
            return 1;
        }
        catch (InvalidOperationException exception)
        {
            WriteError($"Probe failure: {exception.Message}");
            return 1;
        }
        catch (UnauthorizedAccessException exception)
        {
            WriteError($"Access failure: {exception.Message}");
            return 1;
        }
        catch (DllNotFoundException exception)
        {
            WriteError($"Required Windows library is unavailable: {exception.Message}");
            return 1;
        }
        catch (EntryPointNotFoundException exception)
        {
            WriteError($"Required Windows API is unavailable: {exception.Message}");
            return 1;
        }
        catch (PlatformNotSupportedException exception)
        {
            WriteError($"Unsupported platform: {exception.Message}");
            return 1;
        }
    }

    private static void WriteLine(string message) => Console.WriteLine(message);

    private static void WriteError(string message) => Console.Error.WriteLine(message);

    private static void PrintEnvironment()
    {
        Console.WriteLine(
            $"environment: os={RuntimeInformation.OSDescription}"
            + $" version={Environment.OSVersion.Version}"
            + $" arch={RuntimeInformation.OSArchitecture}"
            + $" processArch={RuntimeInformation.ProcessArchitecture}"
            + $" locale={CultureInfo.CurrentCulture.Name}"
            + $" uiLocale={CultureInfo.CurrentUICulture.Name}"
            + $" logicalCpus={Environment.ProcessorCount}"
            + $" apartment={Thread.CurrentThread.GetApartmentState()}"
            + $" framework={RuntimeInformation.FrameworkDescription}");
    }

    private static void PrintAdapters(IReadOnlyList<AdapterInfo> adapters, bool rawIds)
    {
        Console.WriteLine($"adapters: count={adapters.Count}");
        foreach (AdapterInfo adapter in adapters)
        {
            string luid = rawIds ? adapter.Luid.ToString() : "session-local";
            string processMemory = adapter.ProcessMemoryAvailable
                ? $"processLocalUsageBytes={adapter.ProcessLocalUsage}"
                    + $" processNonLocalUsageBytes={adapter.ProcessNonLocalUsage}"
                : "processMemoryInfo=unavailable";
            Console.WriteLine(
                $"adapter[{adapter.Index}]: label=\"{adapter.Description}\""
                + $" vendor=0x{adapter.VendorId:X4}"
                + $" device=0x{adapter.DeviceId:X4}"
                + $" flags={DescribeFlags(adapter.Flags)}"
                + $" software={adapter.IsSoftware}"
                + $" luid={luid}"
                + $" dedicatedVideoBytes={adapter.DedicatedVideoMemory}"
                + $" dedicatedSystemBytes={adapter.DedicatedSystemMemory}"
                + $" sharedSystemBytes={adapter.SharedSystemMemory}"
                + $" {processMemory}");
        }
    }

    private static string DescribeFlags(uint flags)
    {
        if (flags == 0)
        {
            return "None";
        }

        return (flags & 2) != 0 ? "Software" : $"0x{flags:X}";
    }
}
