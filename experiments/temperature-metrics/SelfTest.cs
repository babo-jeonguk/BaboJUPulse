using System.Runtime.InteropServices;

namespace TemperatureMetricsProbe;

internal static class SelfTest
{
    private static int _failures;

    public static int Run()
    {
        _failures = 0;

        Check("pdh.counterValue.size", Marshal.SizeOf<PdhFmtCounterValue>() == 16);
        Check(
            "pdh.counterValue.statusOffset",
            Marshal.OffsetOf<PdhFmtCounterValue>(nameof(PdhFmtCounterValue.CStatus)).ToInt32() == 0);
        Check(
            "pdh.counterValue.doubleOffset",
            Marshal.OffsetOf<PdhFmtCounterValue>(nameof(PdhFmtCounterValue.DoubleValue)).ToInt32() == 8);
        Check("pdh.counterValueItem.size", Marshal.SizeOf<PdhFmtCounterValueItem>() == 24);
        Check(
            "pdh.counterValueItem.nameOffset",
            Marshal.OffsetOf<PdhFmtCounterValueItem>(nameof(PdhFmtCounterValueItem.Name)).ToInt32() == 0);
        Check(
            "pdh.counterValueItem.valueOffset",
            Marshal.OffsetOf<PdhFmtCounterValueItem>(nameof(PdhFmtCounterValueItem.Value)).ToInt32() == 8);

        Check("levelZero.tempProperties.size", Marshal.SizeOf<ZesTempProperties>() == 48);
        Check(
            "levelZero.tempProperties.structureTypeOffset",
            Marshal.OffsetOf<ZesTempProperties>(nameof(ZesTempProperties.StructureType)).ToInt32() == 0);
        Check(
            "levelZero.tempProperties.nextOffset",
            Marshal.OffsetOf<ZesTempProperties>(nameof(ZesTempProperties.Next)).ToInt32() == 8);
        Check(
            "levelZero.tempProperties.sensorTypeOffset",
            Marshal.OffsetOf<ZesTempProperties>(nameof(ZesTempProperties.SensorType)).ToInt32() == 16);
        Check(
            "levelZero.tempProperties.onSubdeviceOffset",
            Marshal.OffsetOf<ZesTempProperties>(nameof(ZesTempProperties.OnSubdevice)).ToInt32() == 20);
        Check(
            "levelZero.tempProperties.subdeviceIdOffset",
            Marshal.OffsetOf<ZesTempProperties>(nameof(ZesTempProperties.SubdeviceId)).ToInt32() == 24);
        Check(
            "levelZero.tempProperties.maxTemperatureOffset",
            Marshal.OffsetOf<ZesTempProperties>(nameof(ZesTempProperties.MaxTemperatureCelsius)).ToInt32() == 32);

        Check("levelZero.deviceProperties.size", Marshal.SizeOf<ZeDeviceProperties>() == 368);
        Check(
            "levelZero.deviceProperties.structureTypeOffset",
            Marshal.OffsetOf<ZeDeviceProperties>(nameof(ZeDeviceProperties.StructureType)).ToInt32() == 0);
        Check(
            "levelZero.deviceProperties.nextOffset",
            Marshal.OffsetOf<ZeDeviceProperties>(nameof(ZeDeviceProperties.Next)).ToInt32() == 8);
        Check(
            "levelZero.deviceProperties.deviceTypeOffset",
            Marshal.OffsetOf<ZeDeviceProperties>(nameof(ZeDeviceProperties.DeviceType)).ToInt32() == 16);
        Check(
            "levelZero.deviceProperties.vendorIdOffset",
            Marshal.OffsetOf<ZeDeviceProperties>(nameof(ZeDeviceProperties.VendorId)).ToInt32() == 20);
        Check(
            "levelZero.deviceProperties.deviceIdOffset",
            Marshal.OffsetOf<ZeDeviceProperties>(nameof(ZeDeviceProperties.DeviceId)).ToInt32() == 24);
        Check(
            "levelZero.deviceProperties.nameOffset",
            Marshal.OffsetOf<ZeDeviceProperties>(nameof(ZeDeviceProperties.Name)).ToInt32() == 112);

        Check(
            "convert.zeroCelsius",
            Math.Abs(ThermalConversions.KelvinToCelsius(273.15)) < 0.000001);
        Check(
            "convert.tenthsZeroCelsius",
            Math.Abs(ThermalConversions.TenthsKelvinToCelsius(2731.5)) < 0.000001);

        Console.WriteLine(FormattableString.Invariant($"selfTest.failures={_failures}"));
        return _failures == 0 ? 0 : 1;
    }

    private static void Check(string name, bool condition)
    {
        Console.WriteLine(FormattableString.Invariant($"{name}={(condition ? "PASS" : "FAIL")}"));
        if (!condition)
        {
            _failures++;
        }
    }
}
