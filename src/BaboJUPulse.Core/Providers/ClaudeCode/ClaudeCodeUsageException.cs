using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.ClaudeCode;

/// <summary>The message is fixed, because Claude Code's own text can carry account details.</summary>
internal sealed class ClaudeCodeUsageException : Exception
{
    internal ClaudeCodeUsageException(QuotaFailureKind kind, string message)
        : base(message)
    {
        Kind = kind;
    }

    internal ClaudeCodeUsageException(QuotaFailureKind kind, string message, Exception innerException)
        : base(message, innerException)
    {
        Kind = kind;
    }

    internal QuotaFailureKind Kind { get; }
}
