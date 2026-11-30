using System.Runtime.InteropServices;

namespace TemperatureMetricsProbe;

internal sealed record LevelZeroDeviceInfo(
    uint VendorId,
    uint DeviceId,
    string Name,
    int TemperatureSensorCount,
    string? SensorEnumerationError);

internal sealed record LevelZeroTemperatureReading(
    int SensorIndex,
    uint SensorType,
    bool OnSubdevice,
    uint SubdeviceId,
    double TemperatureCelsius);

internal sealed record LevelZeroReadResult(
    bool IsAvailable,
    string? Error,
    IReadOnlyList<LevelZeroTemperatureReading> Readings)
{
    public static LevelZeroReadResult Failed(string error) =>
        new(false, error, Array.Empty<LevelZeroTemperatureReading>());

    public static LevelZeroReadResult Success(IReadOnlyList<LevelZeroTemperatureReading> readings) =>
        new(true, null, readings);
}

internal sealed class LevelZeroTemperatureProbe
{
    private const uint ZeStructureTypeDeviceProperties = 0x3;
    private const uint ZesStructureTypeTempProperties = 0x14;
    private const int ZeResultSuccess = 0;

    private readonly ZesTemperatureGetStateDelegate _getTemperatureState;
    private readonly IReadOnlyList<LevelZeroSensor> _sensors;

    private LevelZeroTemperatureProbe(
        ZesTemperatureGetStateDelegate getTemperatureState,
        IReadOnlyList<LevelZeroDeviceInfo> devices,
        IReadOnlyList<LevelZeroSensor> sensors)
    {
        _getTemperatureState = getTemperatureState;
        Devices = devices;
        _sensors = sensors;
    }

    public IReadOnlyList<LevelZeroDeviceInfo> Devices { get; }

    public static LevelZeroTemperatureProbe? TryCreate(out string? error)
    {
        if (RuntimeInformation.ProcessArchitecture != Architecture.X64)
        {
            error = "Level Zero probe requires a 64-bit process";
            return null;
        }

        string loaderPath = Path.Combine(Environment.SystemDirectory, "ze_loader.dll");
        if (!File.Exists(loaderPath))
        {
            error = "ze_loader.dll is not installed";
            return null;
        }

        if (!TryLoadApi(loaderPath, out LevelZeroApi? api, out error) || api is null)
        {
            return null;
        }

        // The installed 1.7.4 loader predates zesInit and requires the legacy
        // ZES_ENABLE_SYSMAN process setting before zeInit. This is process-local.
        Environment.SetEnvironmentVariable("ZES_ENABLE_SYSMAN", "1");
        int result = api.Init(0);
        if (result != ZeResultSuccess)
        {
            error = $"zeInit(0) failed: {DescribeResult(result)}";
            return null;
        }

        if (!TryEnumerateDevices(api, out List<LevelZeroDeviceInfo>? devices, out List<LevelZeroSensor>? sensors, out error)
            || devices is null
            || sensors is null)
        {
            return null;
        }

        return new LevelZeroTemperatureProbe(api.GetState, devices, sensors);
    }

    public LevelZeroReadResult Read()
    {
        if (_sensors.Count == 0)
        {
            return LevelZeroReadResult.Success(Array.Empty<LevelZeroTemperatureReading>());
        }

        var readings = new List<LevelZeroTemperatureReading>(_sensors.Count);
        for (int index = 0; index < _sensors.Count; index++)
        {
            LevelZeroSensor sensor = _sensors[index];
            int result = _getTemperatureState(sensor.Handle, out double temperature);
            if (result == ZeResultSuccess && double.IsFinite(temperature))
            {
                readings.Add(new LevelZeroTemperatureReading(
                    index,
                    sensor.SensorType,
                    sensor.OnSubdevice,
                    sensor.SubdeviceId,
                    temperature));
            }
        }

        return LevelZeroReadResult.Success(readings);
    }

    public static string DescribeSensorType(uint sensorType) => sensorType switch
    {
        0 => "GLOBAL(max across all device sensors)",
        1 => "GPU(max across all GPU sensors)",
        2 => "MEMORY(max across all local-memory sensors)",
        3 => "GLOBAL_MIN",
        4 => "GPU_MIN",
        5 => "MEMORY_MIN",
        6 => "GPU_BOARD(max across GPU board sensors)",
        7 => "GPU_BOARD_MIN",
        8 => "VOLTAGE_REGULATOR(max across VR sensors)",
        9 => "COMPOSITE(normalized shutdown temperature)",
        10 => "GPU_BOARD_SINGLE",
        11 => "VOLTAGE_REGULATOR_SINGLE",
        _ => $"UNKNOWN({sensorType})",
    };

    private static bool TryLoadApi(string loaderPath, out LevelZeroApi? api, out string? error)
    {
        api = null;
        IntPtr library = IntPtr.Zero;
        try
        {
            library = NativeLibrary.Load(loaderPath);
            if (!TryGetExport(library, "zeInit", out IntPtr zeInitPointer)
                || !TryGetExport(library, "zeDriverGet", out IntPtr zeDriverGetPointer)
                || !TryGetExport(library, "zeDeviceGet", out IntPtr zeDeviceGetPointer)
                || !TryGetExport(library, "zeDeviceGetProperties", out IntPtr zeDeviceGetPropertiesPointer)
                || !TryGetExport(library, "zesDeviceEnumTemperatureSensors", out IntPtr enumSensorsPointer)
                || !TryGetExport(library, "zesTemperatureGetProperties", out IntPtr getPropertiesPointer)
                || !TryGetExport(library, "zesTemperatureGetState", out IntPtr getStatePointer))
            {
                error = "installed ze_loader.dll does not export the required Level Zero temperature entry points";
                return false;
            }

            api = new LevelZeroApi(
                library,
                Marshal.GetDelegateForFunctionPointer<ZeInitDelegate>(zeInitPointer),
                Marshal.GetDelegateForFunctionPointer<ZeDriverGetDelegate>(zeDriverGetPointer),
                Marshal.GetDelegateForFunctionPointer<ZeDeviceGetDelegate>(zeDeviceGetPointer),
                Marshal.GetDelegateForFunctionPointer<ZeDeviceGetPropertiesDelegate>(zeDeviceGetPropertiesPointer),
                Marshal.GetDelegateForFunctionPointer<ZesDeviceEnumTemperatureSensorsDelegate>(enumSensorsPointer),
                Marshal.GetDelegateForFunctionPointer<ZesTemperatureGetPropertiesDelegate>(getPropertiesPointer),
                Marshal.GetDelegateForFunctionPointer<ZesTemperatureGetStateDelegate>(getStatePointer));
            error = null;
            return true;
        }
        catch (DllNotFoundException exception)
        {
            error = exception.Message;
            return false;
        }
        catch (EntryPointNotFoundException exception)
        {
            error = exception.Message;
            return false;
        }
        catch (BadImageFormatException exception)
        {
            error = exception.Message;
            return false;
        }
        catch (ArgumentException exception)
        {
            error = exception.Message;
            return false;
        }
        finally
        {
            if (api is null && library != IntPtr.Zero)
            {
                NativeLibrary.Free(library);
            }
        }
    }

    private static bool TryEnumerateDevices(
        LevelZeroApi api,
        out List<LevelZeroDeviceInfo>? devices,
        out List<LevelZeroSensor>? sensors,
        out string? error)
    {
        devices = null;
        sensors = null;

        IntPtr[] drivers = EnumerateHandles(
            (ref uint count, IntPtr buffer) => api.DriverGet(ref count, buffer),
            "zeDriverGet",
            out error);
        if (error is not null)
        {
            return false;
        }

        var deviceList = new List<LevelZeroDeviceInfo>();
        var sensorList = new List<LevelZeroSensor>();
        foreach (IntPtr driver in drivers)
        {
            IntPtr[] deviceHandles = EnumerateHandles(
                (ref uint count, IntPtr buffer) => api.DeviceGet(driver, ref count, buffer),
                "zeDeviceGet",
                out error);
            if (error is not null)
            {
                return false;
            }

            foreach (IntPtr device in deviceHandles)
            {
                var properties = new ZeDeviceProperties { StructureType = ZeStructureTypeDeviceProperties };
                int propertyResult = api.DeviceGetProperties(device, ref properties);
                string name = propertyResult == ZeResultSuccess
                    ? ReadDeviceName(ref properties)
                    : $"<properties unavailable: {DescribeResult(propertyResult)}>";

                IntPtr[] sensorHandles = EnumerateHandles(
                    (ref uint count, IntPtr buffer) => api.EnumSensors(device, ref count, buffer),
                    "zesDeviceEnumTemperatureSensors",
                    out string? sensorError);

                deviceList.Add(new LevelZeroDeviceInfo(
                    properties.VendorId,
                    properties.DeviceId,
                    name,
                    sensorHandles.Length,
                    sensorError));

                foreach (IntPtr sensor in sensorHandles)
                {
                    var sensorProperties = new ZesTempProperties
                    {
                        StructureType = ZesStructureTypeTempProperties,
                    };
                    int sensorResult = api.GetProperties(sensor, ref sensorProperties);
                    if (sensorResult == ZeResultSuccess)
                    {
                        sensorList.Add(new LevelZeroSensor(
                            sensor,
                            sensorProperties.SensorType,
                            sensorProperties.OnSubdevice != 0,
                            sensorProperties.SubdeviceId));
                    }
                }
            }
        }

        devices = deviceList;
        sensors = sensorList;
        error = null;
        return true;
    }

    private static IntPtr[] EnumerateHandles(
        HandleEnumeration enumeration,
        string operation,
        out string? error)
    {
        uint count = 0;
        int result = enumeration(ref count, IntPtr.Zero);
        if (result != ZeResultSuccess || count == 0)
        {
            error = result == ZeResultSuccess ? null : $"{operation} count failed: {DescribeResult(result)}";
            return Array.Empty<IntPtr>();
        }

        if (count > int.MaxValue)
        {
            error = $"{operation} returned an unrepresentable count";
            return Array.Empty<IntPtr>();
        }

        IntPtr buffer = Marshal.AllocHGlobal((int)count * IntPtr.Size);
        try
        {
            result = enumeration(ref count, buffer);
            if (result != ZeResultSuccess)
            {
                error = $"{operation} failed: {DescribeResult(result)}";
                return Array.Empty<IntPtr>();
            }

            var handles = new IntPtr[(int)count];
            for (int index = 0; index < (int)count; index++)
            {
                handles[index] = Marshal.ReadIntPtr(buffer, index * IntPtr.Size);
            }

            error = null;
            return handles;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static bool TryGetExport(IntPtr library, string name, out IntPtr address) =>
        NativeLibrary.TryGetExport(library, name, out address);

    private static unsafe string ReadDeviceName(ref ZeDeviceProperties properties)
    {
        fixed (byte* name = properties.Name)
        {
            return Marshal.PtrToStringAnsi((IntPtr)name) ?? string.Empty;
        }
    }

    private static string DescribeResult(int result) => result switch
    {
        0 => "ZE_RESULT_SUCCESS",
        0x70000001 => "ZE_RESULT_ERROR_DEVICE_LOST",
        0x70010000 => "ZE_RESULT_ERROR_INSUFFICIENT_PERMISSIONS",
        0x70010001 => "ZE_RESULT_ERROR_NOT_AVAILABLE",
        0x70020000 => "ZE_RESULT_ERROR_DEPENDENCY_UNAVAILABLE",
        0x78000001 => "ZE_RESULT_ERROR_UNINITIALIZED",
        0x78000003 => "ZE_RESULT_ERROR_UNSUPPORTED_FEATURE",
        0x78000004 => "ZE_RESULT_ERROR_INVALID_ARGUMENT",
        0x78000005 => "ZE_RESULT_ERROR_INVALID_NULL_HANDLE",
        0x78000007 => "ZE_RESULT_ERROR_INVALID_NULL_POINTER",
        _ => $"ZE_RESULT_0x{result:X8}",
    };

    private delegate int ZeInitDelegate(uint flags);

    private delegate int ZeDriverGetDelegate(ref uint count, IntPtr drivers);

    private delegate int ZeDeviceGetDelegate(IntPtr driver, ref uint count, IntPtr devices);

    private delegate int ZeDeviceGetPropertiesDelegate(IntPtr device, ref ZeDeviceProperties properties);

    private delegate int ZesDeviceEnumTemperatureSensorsDelegate(IntPtr device, ref uint count, IntPtr sensors);

    private delegate int ZesTemperatureGetPropertiesDelegate(
        IntPtr temperature,
        ref ZesTempProperties properties);

    private delegate int ZesTemperatureGetStateDelegate(IntPtr temperature, out double value);

    private delegate int HandleEnumeration(ref uint count, IntPtr buffer);

    private sealed record LevelZeroApi(
        IntPtr Library,
        ZeInitDelegate Init,
        ZeDriverGetDelegate DriverGet,
        ZeDeviceGetDelegate DeviceGet,
        ZeDeviceGetPropertiesDelegate DeviceGetProperties,
        ZesDeviceEnumTemperatureSensorsDelegate EnumSensors,
        ZesTemperatureGetPropertiesDelegate GetProperties,
        ZesTemperatureGetStateDelegate GetState);

    private sealed record LevelZeroSensor(
        IntPtr Handle,
        uint SensorType,
        bool OnSubdevice,
        uint SubdeviceId);
}

[StructLayout(LayoutKind.Sequential)]
internal struct ZesTempProperties
{
    public uint StructureType;
    public IntPtr Next;
    public uint SensorType;
    public byte OnSubdevice;
    public uint SubdeviceId;
    public double MaxTemperatureCelsius;
    public byte IsCriticalTempSupported;
    public byte IsThreshold1Supported;
    public byte IsThreshold2Supported;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ZeDeviceProperties
{
    public uint StructureType;
    public IntPtr Next;
    public uint DeviceType;
    public uint VendorId;
    public uint DeviceId;
    public uint Flags;
    public uint SubdeviceId;
    public uint CoreClockRate;
    public ulong MaxMemoryAllocationSize;
    public uint MaxHardwareContexts;
    public uint MaxCommandQueuePriority;
    public uint ThreadsPerEu;
    public uint PhysicalEuSimdWidth;
    public uint EUsPerSubslice;
    public uint SubslicesPerSlice;
    public uint Slices;
    public ulong TimerResolution;
    public uint TimestampValidBits;
    public uint KernelTimestampValidBits;
    public fixed byte Uuid[16];
    public fixed byte Name[256];
}
