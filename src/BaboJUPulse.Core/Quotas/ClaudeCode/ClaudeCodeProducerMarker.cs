using System.Security.Cryptography;
using System.Text;

namespace BaboJUPulse.Core.Quotas.ClaudeCode;

/// <summary>
/// Derives an opaque, enrollment-scoped marker from the documented status-line session
/// identifier. The marker distinguishes local writers for ordering purposes only. It is
/// not a secret, an authentication proof, or verified account identity, and the raw
/// session identifier is never persisted.
/// </summary>
internal static class ClaudeCodeProducerMarker
{
    internal const int Length = 32;
    internal const int MaximumSessionIdLength = 256;

    private const string Domain = "claude-code.local-producer";

    internal static string Create(
        Guid generation,
        Guid contextMarker,
        string sessionId)
    {
        ArgumentException.ThrowIfNullOrEmpty(sessionId);

        var stableParts = string.Concat(
            Domain,
            "\0",
            generation.ToString("D"),
            "\0",
            contextMarker.ToString("D"),
            "\0",
            sessionId);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(stableParts));
        return Convert.ToHexString(hash)[..Length];
    }
}
