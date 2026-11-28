namespace BaboJUPulse.TaskbarNativeHostPoc;

internal sealed class SyntheticMetricSource
{
    private int _tick;

    public (int CpuPercent, int RamPercent) Next()
    {
        _tick++;
        var cpu = 18 + (int)Math.Round(14 * Math.Sin(_tick / 3.0));
        var ram = 63 + (int)Math.Round(9 * Math.Sin((_tick / 5.0) + 1.1));
        return (Math.Clamp(cpu, 1, 99), Math.Clamp(ram, 1, 99));
    }
}
