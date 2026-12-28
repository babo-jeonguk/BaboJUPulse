using System.Globalization;

namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

/// <summary>
/// A parsed PDH GPU Engine instance. The observed shape is
/// <c>pid_&lt;n&gt;_luid_&lt;hi&gt;_&lt;lo&gt;_phys_&lt;n&gt;_eng_&lt;n&gt;_engtype_&lt;type&gt;</c>;
/// the engine type is metadata, not an identity.
/// </summary>
public readonly record struct GpuEngineInstance(
    string InstanceName,
    uint ProcessId,
    GpuLuid Luid,
    uint PhysicalNode,
    uint EngineIndex,
    string EngineType);

/// <summary>
/// A parsed PDH GPU Adapter Memory instance. The observed shape is
/// <c>luid_&lt;hi&gt;_&lt;lo&gt;_phys_&lt;n&gt;</c>.
/// </summary>
public readonly record struct GpuMemoryInstance(
    string InstanceName,
    GpuLuid Luid,
    uint PhysicalNode);

public static class GpuEngineInstanceParser
{
    private const int MinimumPartCount = 11;

    public static bool TryParse(string instanceName, out GpuEngineInstance instance)
    {
        instance = default;
        if (string.IsNullOrEmpty(instanceName))
        {
            return false;
        }

        var parts = instanceName.Split('_');
        if (parts.Length < MinimumPartCount ||
            parts[0] != "pid" ||
            parts[2] != "luid" ||
            parts[5] != "phys" ||
            parts[7] != "eng" ||
            parts[9] != "engtype")
        {
            return false;
        }

        if (!uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var processId) ||
            !TryParseHex(parts[3], out var highPart) ||
            !TryParseHex(parts[4], out var lowPart) ||
            !uint.TryParse(parts[6], NumberStyles.None, CultureInfo.InvariantCulture, out var physicalNode) ||
            !uint.TryParse(parts[8], NumberStyles.None, CultureInfo.InvariantCulture, out var engineIndex))
        {
            return false;
        }

        instance = new GpuEngineInstance(
            instanceName,
            processId,
            new GpuLuid(lowPart, unchecked((int)highPart)),
            physicalNode,
            engineIndex,
            string.Join('_', parts.Skip(10)));
        return true;
    }

    private static bool TryParseHex(string value, out uint result)
    {
        result = 0;
        return value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
            uint.TryParse(
                value.AsSpan(2),
                NumberStyles.AllowHexSpecifier,
                CultureInfo.InvariantCulture,
                out result);
    }
}

public static class GpuMemoryInstanceParser
{
    public static bool TryParse(string instanceName, out GpuMemoryInstance instance)
    {
        instance = default;
        if (string.IsNullOrEmpty(instanceName))
        {
            return false;
        }

        var parts = instanceName.Split('_');
        if (parts.Length != 5 || parts[0] != "luid" || parts[3] != "phys")
        {
            return false;
        }

        if (!TryParseHex(parts[1], out var highPart) ||
            !TryParseHex(parts[2], out var lowPart) ||
            !uint.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out var physicalNode))
        {
            return false;
        }

        instance = new GpuMemoryInstance(
            instanceName,
            new GpuLuid(lowPart, unchecked((int)highPart)),
            physicalNode);
        return true;
    }

    private static bool TryParseHex(string value, out uint result)
    {
        result = 0;
        return value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
            uint.TryParse(
                value.AsSpan(2),
                NumberStyles.AllowHexSpecifier,
                CultureInfo.InvariantCulture,
                out result);
    }
}
