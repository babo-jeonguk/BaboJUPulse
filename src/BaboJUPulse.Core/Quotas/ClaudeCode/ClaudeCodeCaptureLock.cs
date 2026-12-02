using BaboJUPulse.Core.Quotas.PassiveCapture;

namespace BaboJUPulse.Core.Quotas.ClaudeCode;

/// <summary>
/// Claude Code-specific entry point to the shared passive capture coordination lock.
/// </summary>
internal static class ClaudeCodeCaptureLock
{
    internal static PassiveCaptureLock? TryAcquire(
        PassiveCapturePaths paths,
        TimeSpan timeout) =>
        PassiveCaptureLock.TryAcquire(paths, timeout);
}
