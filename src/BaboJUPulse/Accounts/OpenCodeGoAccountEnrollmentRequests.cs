using BaboJUPulse.Core.Accounts;

namespace BaboJUPulse.Accounts;

/// <summary>
/// OpenCode Go-specific enrollment input from the masked local dialog. The key is not
/// part of this request; only the user-confirmed alias and consent are shared.
/// </summary>
internal static class OpenCodeGoAccountEnrollmentRequests
{
    internal static AccountEnrollmentRequest Create(string alias, bool consentGranted) =>
        new(
            alias,
            consentGranted,
            new Dictionary<string, string>(StringComparer.Ordinal));
}
