namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

/// <summary>
/// Reads up to the first null terminator. The caller's span must end at the field boundary.
/// </summary>
public static class BoundedText
{
    public static string ReadNullTerminated(ReadOnlySpan<char> buffer)
    {
        var terminator = buffer.IndexOf('\0');
        return terminator < 0 ? buffer.ToString() : buffer[..terminator].ToString();
    }
}
