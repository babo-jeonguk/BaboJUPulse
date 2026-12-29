using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.Codex;

/// <summary>The message must be a fixed category, never provider text.</summary>
internal sealed class CodexProtocolException : Exception
{
    internal CodexProtocolException(QuotaFailureKind kind, string message)
        : base(message)
    {
        Kind = kind;
    }

    internal CodexProtocolException(QuotaFailureKind kind, string message, Exception innerException)
        : base(message, innerException)
    {
        Kind = kind;
    }

    internal QuotaFailureKind Kind { get; }
}
