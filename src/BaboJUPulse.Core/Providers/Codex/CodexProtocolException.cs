using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.Codex;

/// <summary>
/// Internal protocol failure translated to a provider-independent quota failure
/// category. The message is a fixed diagnostic category, never a raw provider payload.
/// </summary>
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
