using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.ClaudeCode;

/// <summary>
/// A failed usage read translated to a provider-independent category. The message is
/// fixed: Claude Code's own text can carry account details and never leaves the reader.
/// </summary>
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
