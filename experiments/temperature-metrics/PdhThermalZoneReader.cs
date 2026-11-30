using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace TemperatureMetricsProbe;

internal static class PdhStatus
{
    public const uint Success = 0x00000000;
    public const uint MoreData = 0x800007D2;
    public const uint NoData = 0x800007D5;
    public const uint InvalidArgument = 0xC0000BBD;
    public const uint CStatusNoInstance = 0x800007D1;
    public const uint CStatusInvalidData = 0xC0000BBA;
    public const uint CStatusNoObject = 0xC0000BB8;
    public const uint CStatusNoCounter = 0xC0000BB9;
    public const uint CStatusValidData = 0x00000000;
    public const uint CStatusNewData = 0x00000001;

    public static string Describe(uint status) => status switch
    {
        Success => "PDH_CSTATUS_VALID_DATA",
        MoreData => "PDH_MORE_DATA",
        NoData => "PDH_NO_DATA",
        InvalidArgument => "PDH_INVALID_ARGUMENT",
        CStatusNoInstance => "PDH_CSTATUS_NO_INSTANCE",
        CStatusInvalidData => "PDH_CSTATUS_INVALID_DATA",
        CStatusNoObject => "PDH_CSTATUS_NO_OBJECT",
        CStatusNoCounter => "PDH_CSTATUS_NO_COUNTER",
        CStatusNewData => "PDH_CSTATUS_NEW_DATA",
        _ => $"PDH_STATUS_0x{status:X8}",
    };
}

internal static class PdhFormats
{
    public const uint DoubleNoScale = 0x00000200 | 0x00001000;
}

internal readonly record struct CounterValue(uint Status, double Value)
{
    public bool IsValid => Status is PdhStatus.CStatusValidData or PdhStatus.CStatusNewData;
}

internal sealed record ThermalZoneReading(
    string InstanceName,
    CounterValue TemperatureKelvin,
    CounterValue HighPrecisionTenthsKelvin,
    CounterValue PassiveLimitPercent,
    CounterValue ThrottleReasons);

internal sealed record ThermalZoneReadResult(
    bool IsAvailable,
    string? Error,
    IReadOnlyList<ThermalZoneReading> Zones)
{
    public static ThermalZoneReadResult Failed(string error) =>
        new(false, error, Array.Empty<ThermalZoneReading>());

    public static ThermalZoneReadResult Success(IReadOnlyList<ThermalZoneReading> zones) =>
        new(true, null, zones);
}

internal static class ThermalConversions
{
    public const double CelsiusAtZeroKelvin = -273.15;

    public static double KelvinToCelsius(double kelvin) => kelvin + CelsiusAtZeroKelvin;

    public static double TenthsKelvinToCelsius(double tenthsKelvin) =>
        (tenthsKelvin / 10.0) + CelsiusAtZeroKelvin;
}

internal sealed class PdhThermalZoneReader : IDisposable
{
    private const string TemperaturePath = @"\Thermal Zone Information(*)\Temperature";
    private const string HighPrecisionPath = @"\Thermal Zone Information(*)\High Precision Temperature";
    private const string PassivePath = @"\Thermal Zone Information(*)\% Passive Limit";
    private const string ThrottlePath = @"\Thermal Zone Information(*)\Throttle Reasons";

    private readonly PdhQueryHandle _query;
    private readonly IntPtr _temperatureCounter;
    private readonly IntPtr _highPrecisionCounter;
    private readonly IntPtr _passiveCounter;
    private readonly IntPtr _throttleCounter;
    private bool _disposed;

    private PdhThermalZoneReader(
        PdhQueryHandle query,
        IntPtr temperatureCounter,
        IntPtr highPrecisionCounter,
        IntPtr passiveCounter,
        IntPtr throttleCounter)
    {
        _query = query;
        _temperatureCounter = temperatureCounter;
        _highPrecisionCounter = highPrecisionCounter;
        _passiveCounter = passiveCounter;
        _throttleCounter = throttleCounter;
    }

    public static PdhThermalZoneReader? TryOpen(out string? error)
    {
        uint status = PdhNative.PdhOpenQueryW(null, IntPtr.Zero, out IntPtr query);
        if (status != PdhStatus.Success || query == IntPtr.Zero)
        {
            error = $"PdhOpenQueryW failed: {PdhStatus.Describe(status)}";
            return null;
        }

        var handle = new PdhQueryHandle(query);
        if (!TryAddCounter(handle, TemperaturePath, out IntPtr temperature, out error))
        {
            handle.Dispose();
            return null;
        }

        _ = TryAddCounter(handle, HighPrecisionPath, out IntPtr highPrecision, out _);
        _ = TryAddCounter(handle, PassivePath, out IntPtr passive, out _);
        _ = TryAddCounter(handle, ThrottlePath, out IntPtr throttle, out _);

        return new PdhThermalZoneReader(handle, temperature, highPrecision, passive, throttle);
    }

    public ThermalZoneReadResult Read()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        uint status = PdhNative.PdhCollectQueryData(_query.DangerousGetHandle());
        if (status != PdhStatus.Success)
        {
            return ThermalZoneReadResult.Failed($"PdhCollectQueryData failed: {PdhStatus.Describe(status)}");
        }

        PdhArrayReadResult temperatures = ReadArray(_temperatureCounter);
        if (!temperatures.IsSuccess)
        {
            return ThermalZoneReadResult.Failed(temperatures.Error ?? "temperature counter unavailable");
        }

        if (temperatures.Items.Count == 0)
        {
            return ThermalZoneReadResult.Failed("no thermal zone instances");
        }

        PdhArrayReadResult highPrecision = ReadArray(_highPrecisionCounter);
        PdhArrayReadResult passive = ReadArray(_passiveCounter);
        PdhArrayReadResult throttle = ReadArray(_throttleCounter);

        var zones = new List<ThermalZoneReading>(temperatures.Items.Count);
        foreach (PdhArrayItem item in temperatures.Items)
        {
            zones.Add(new ThermalZoneReading(
                item.Name,
                item.Value,
                Find(highPrecision, item.Name),
                Find(passive, item.Name),
                Find(throttle, item.Name)));
        }

        return ThermalZoneReadResult.Success(zones);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _query.Dispose();
    }

    private static bool TryAddCounter(
        PdhQueryHandle query,
        string path,
        out IntPtr counter,
        out string? error)
    {
        uint status = PdhNative.PdhAddEnglishCounterW(
            query.DangerousGetHandle(),
            path,
            IntPtr.Zero,
            out counter);
        if (status != PdhStatus.Success || counter == IntPtr.Zero)
        {
            error = $"PdhAddEnglishCounterW failed for '{path}': {PdhStatus.Describe(status)}";
            return false;
        }

        error = null;
        return true;
    }

    private static CounterValue Find(PdhArrayReadResult result, string instanceName)
    {
        if (!result.IsSuccess)
        {
            return new CounterValue(PdhStatus.CStatusNoInstance, 0);
        }

        foreach (PdhArrayItem item in result.Items)
        {
            if (string.Equals(item.Name, instanceName, StringComparison.OrdinalIgnoreCase))
            {
                return item.Value;
            }
        }

        return new CounterValue(PdhStatus.CStatusNoInstance, 0);
    }

    private static PdhArrayReadResult ReadArray(IntPtr counter)
    {
        if (counter == IntPtr.Zero)
        {
            return PdhArrayReadResult.Failed("counter was not added");
        }

        for (int attempt = 0; attempt < 3; attempt++)
        {
            uint size = 0;
            uint count = 0;
            uint status = PdhNative.PdhGetFormattedCounterArrayW(
                counter,
                PdhFormats.DoubleNoScale,
                ref size,
                out count,
                IntPtr.Zero);

            if (status == PdhStatus.Success && size == 0)
            {
                return PdhArrayReadResult.Success(Array.Empty<PdhArrayItem>());
            }

            if (status != PdhStatus.MoreData && status != PdhStatus.Success)
            {
                return PdhArrayReadResult.Failed(
                    $"PdhGetFormattedCounterArrayW sizing failed: {PdhStatus.Describe(status)}");
            }

            if (size == 0 || size > int.MaxValue || count > int.MaxValue)
            {
                return PdhArrayReadResult.Failed("counter array size is not representable");
            }

            IntPtr buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                status = PdhNative.PdhGetFormattedCounterArrayW(
                    counter,
                    PdhFormats.DoubleNoScale,
                    ref size,
                    out count,
                    buffer);

                if (status == PdhStatus.MoreData)
                {
                    continue;
                }

                if (status != PdhStatus.Success)
                {
                    return PdhArrayReadResult.Failed(
                        $"PdhGetFormattedCounterArrayW failed: {PdhStatus.Describe(status)}");
                }

                return PdhArrayReadResult.Success(ParseItems(buffer, count));
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        return PdhArrayReadResult.Failed("counter array changed during three read attempts");
    }

    private static List<PdhArrayItem> ParseItems(IntPtr buffer, uint count)
    {
        int itemSize = Marshal.SizeOf<PdhFmtCounterValueItem>();
        var items = new List<PdhArrayItem>((int)count);
        for (int index = 0; index < (int)count; index++)
        {
            IntPtr itemPointer = IntPtr.Add(buffer, index * itemSize);
            PdhFmtCounterValueItem item = Marshal.PtrToStructure<PdhFmtCounterValueItem>(itemPointer);
            string name = Marshal.PtrToStringUni(item.Name) ?? string.Empty;
            items.Add(new PdhArrayItem(name, new CounterValue(item.Value.CStatus, item.Value.DoubleValue)));
        }

        return items;
    }
}

internal sealed record PdhArrayItem(string Name, CounterValue Value);

internal sealed record PdhArrayReadResult(bool IsSuccess, string? Error, IReadOnlyList<PdhArrayItem> Items)
{
    public static PdhArrayReadResult Failed(string error) =>
        new(false, error, Array.Empty<PdhArrayItem>());

    public static PdhArrayReadResult Success(IReadOnlyList<PdhArrayItem> items) =>
        new(true, null, items);
}

[StructLayout(LayoutKind.Sequential)]
internal struct PdhFmtCounterValue
{
    public uint CStatus;
    public double DoubleValue;
}

[StructLayout(LayoutKind.Sequential)]
internal struct PdhFmtCounterValueItem
{
    public IntPtr Name;
    public PdhFmtCounterValue Value;
}

internal sealed class PdhQueryHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    public PdhQueryHandle(IntPtr handle)
        : base(true)
    {
        SetHandle(handle);
    }

    protected override bool ReleaseHandle() => PdhNative.PdhCloseQuery(handle) == PdhStatus.Success;
}

internal static class PdhNative
{
    [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    public static extern uint PdhOpenQueryW(string? dataSource, IntPtr userData, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    public static extern uint PdhAddEnglishCounterW(
        IntPtr query,
        string fullCounterPath,
        IntPtr userData,
        out IntPtr counter);

    [DllImport("pdh.dll", ExactSpelling = true)]
    public static extern uint PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    public static extern uint PdhGetFormattedCounterArrayW(
        IntPtr counter,
        uint format,
        ref uint bufferSize,
        out uint itemCount,
        IntPtr buffer);

    [DllImport("pdh.dll", ExactSpelling = true)]
    public static extern uint PdhCloseQuery(IntPtr query);
}
