using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.OpenCodeGo;

internal sealed class OpenCodeGoProtocolException : Exception
{
    internal OpenCodeGoProtocolException(QuotaFailureKind kind, string message)
        : base(message)
    {
        Kind = kind;
    }

    internal OpenCodeGoProtocolException(QuotaFailureKind kind, string message, Exception innerException)
        : base(message, innerException)
    {
        Kind = kind;
    }

    internal QuotaFailureKind Kind { get; }
}
