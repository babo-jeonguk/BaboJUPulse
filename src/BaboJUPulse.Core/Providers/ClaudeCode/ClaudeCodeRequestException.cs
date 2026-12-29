namespace BaboJUPulse.Core.Providers.ClaudeCode;

/// <summary>
/// A usage request that got an error or no answer. The message can be Claude Code's own
/// text, so it never leaves <see cref="ClaudeCodeUsageClient"/>.
/// </summary>
internal sealed class ClaudeCodeRequestException : Exception
{
    internal ClaudeCodeRequestException(string message)
        : base(message)
    {
    }

    internal ClaudeCodeRequestException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
