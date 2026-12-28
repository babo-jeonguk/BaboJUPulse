namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

/// <summary>
/// Reads a fixed-size UTF-16 field up to its first null terminator. Native callers
/// create a span over a verified field boundary, so the conversion never reads past
/// the field and never includes data after the terminator.
/// </summary>
public static class BoundedText
{
    public static string ReadNullTerminated(ReadOnlySpan<char> buffer)
    {
        var terminator = buffer.IndexOf('\0');
        return terminator < 0 ? buffer.ToString() : buffer[..terminator].ToString();
    }
}
