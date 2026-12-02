using BaboJUPulse.Core.Quotas.PassiveCapture;

namespace BaboJUPulse.Core.Quotas.ClaudeCode;

/// <summary>
/// Claude Code-specific use of the shared passive capture layout. The fixed directory
/// and coordination names keep one provider's helper from selecting another's state.
/// </summary>
internal static class ClaudeCodeCapturePaths
{
    internal static int MaximumFileBytes => PassiveCapturePaths.MaximumFileBytes;

    internal static string MarkerFileName => PassiveCapturePaths.MarkerFileName;

    internal static string SnapshotFileName => PassiveCapturePaths.SnapshotFileName;

    internal static PassiveCapturePaths Create(string rootDirectory, Guid generation) =>
        PassiveCapturePaths.Create(rootDirectory, generation, PassiveCaptureLayout.ClaudeCode);

    internal static string CreateDefaultRoot() =>
        PassiveCapturePaths.CreateDefaultRoot(PassiveCaptureLayout.ClaudeCode);
}
