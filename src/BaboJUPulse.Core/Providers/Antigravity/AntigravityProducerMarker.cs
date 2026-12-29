using System.Security.Cryptography;
using System.Text;

namespace BaboJUPulse.Core.Providers.Antigravity;

internal static class AntigravityProducerMarker
{
    internal const int Length = 32;
    internal const int MaximumConversationIdLength = 256;

    private const string Domain = "antigravity.local-producer";

    internal static string Create(
        Guid generation,
        Guid contextMarker,
        string conversationId)
    {
        ArgumentException.ThrowIfNullOrEmpty(conversationId);

        var stableParts = string.Concat(
            Domain,
            "\0",
            generation.ToString("D"),
            "\0",
            contextMarker.ToString("D"),
            "\0",
            conversationId);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(stableParts));
        return Convert.ToHexString(hash)[..Length];
    }
}
