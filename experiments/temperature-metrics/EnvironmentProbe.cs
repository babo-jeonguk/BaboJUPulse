using System.Runtime.InteropServices;
using System.Security.Principal;

namespace TemperatureMetricsProbe;

internal static class EnvironmentProbe
{
    public static void PrintHeader()
    {
        Output.Line("temperature-metrics probe (read-only)");
        Output.Line(FormattableString.Invariant(
            $"environment os={RuntimeInformation.OSDescription} build={Environment.OSVersion.Version.Build} processArch={RuntimeInformation.ProcessArchitecture} admin={IsAdministrator()}"));
        Output.Line(FormattableString.Invariant(
            $"cpu.identifier={Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "unknown"} logicalProcessors={Environment.ProcessorCount}"));
    }

    public static void PrintVendorPresence()
    {
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        string systemDirectory = Environment.SystemDirectory;

        bool nvml = FileExistsIn(
            "nvml.dll",
            systemDirectory,
            Path.Combine(programFiles, "NVIDIA Corporation", "NVSMI"));
        bool adlx = FileExistsIn(
            "amdadlx64.dll",
            systemDirectory,
            Path.Combine(programFiles, "AMD", "ADLX"),
            Path.Combine(programFilesX86, "AMD", "ADLX"));
        bool levelZero = FileExistsIn("ze_loader.dll", systemDirectory);

        Output.Line(FormattableString.Invariant(
            $"vendor.nvml={(nvml ? "present" : "absent")} vendor.adlx={(adlx ? "present" : "absent")} vendor.levelZeroLoader={(levelZero ? "present" : "absent")}"));
    }

    public static void PrintLevelZeroDevices(LevelZeroTemperatureProbe levelZero)
    {
        for (int index = 0; index < levelZero.Devices.Count; index++)
        {
            LevelZeroDeviceInfo device = levelZero.Devices[index];
            Output.Line(FormattableString.Invariant(
                $"levelZero.device[{index}] vendor=0x{device.VendorId:X4} device=0x{device.DeviceId:X4} name={device.Name} temperatureSensors={device.TemperatureSensorCount} sensorError={device.SensorEnumerationError ?? "none"}"));
        }
    }

    private static bool FileExistsIn(string fileName, params string[] directories)
    {
        foreach (string directory in directories)
        {
            if (directory.Length > 0 && File.Exists(Path.Combine(directory, fileName)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsAdministrator()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }
}
