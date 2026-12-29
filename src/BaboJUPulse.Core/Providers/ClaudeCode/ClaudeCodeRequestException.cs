namespace BaboJUPulse.Core.Providers.ClaudeCode;

/// <summary>
/// The message can be Claude Code's own text, so it must not leave <see cref="ClaudeCodeUsageClient"/>.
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
