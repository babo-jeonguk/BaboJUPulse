namespace BaboJUPulse.Core.Providers.Shared.PassiveCapture;

/// <summary>
/// Provider-local directory and coordination names for one passive capture source. The
/// layout is fixed at enrollment time and never derived from a payload or command
/// argument, so a helper cannot select an arbitrary path or another provider's lock.
/// </summary>
internal sealed class PassiveCaptureLayout
{
    internal PassiveCaptureLayout(string directoryName, string mutexNamePrefix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directoryName);
        ArgumentException.ThrowIfNullOrWhiteSpace(mutexNamePrefix);

        DirectoryName = directoryName;
        MutexNamePrefix = mutexNamePrefix;
    }

    internal static PassiveCaptureLayout ClaudeCode { get; } =
        new("claude-code", "BaboJUPulse.ClaudeCode.Capture.");

    internal static PassiveCaptureLayout Antigravity { get; } =
        new("antigravity", "BaboJUPulse.Antigravity.Capture.");

    internal string DirectoryName { get; }

    internal string MutexNamePrefix { get; }
}
