namespace BaboJUPulse.Core.Providers.Shared.PassiveCapture;

/// <summary>
/// Never build this from a payload or command argument: a helper could then select another path or
/// another provider's lock.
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
