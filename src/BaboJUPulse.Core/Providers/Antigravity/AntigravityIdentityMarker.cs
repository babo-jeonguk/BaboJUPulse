using System.Security.Cryptography;
using System.Text;

namespace BaboJUPulse.Core.Providers.Antigravity;

/// <summary>
/// Derives an enrollment-scoped keyed comparison from the documented account email.
/// The raw email is transient and is never persisted or logged. The marker is a local
/// equality check, not verified subscription identity, a secret, or an authentication
/// proof.
/// </summary>
internal static class AntigravityIdentityMarker
{
    internal const int SaltBytes = 32;
    internal const int MarkerLength = 32;
    internal const int MaximumEmailLength = 320;

    private const string Domain = "antigravity.local-identity";

    internal static byte[] CreateSalt() => RandomNumberGenerator.GetBytes(SaltBytes);

    internal static string Create(
        Guid generation,
        Guid contextMarker,
        ReadOnlySpan<byte> salt,
        string normalizedEmail)
    {
        ArgumentException.ThrowIfNullOrEmpty(normalizedEmail);
        if (salt.Length != SaltBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(salt), "The identity salt length is not supported.");
        }

        var stableParts = string.Concat(
            Domain,
            "\0",
            generation.ToString("D"),
            "\0",
            contextMarker.ToString("D"),
            "\0",
            normalizedEmail);
        var hash = HMACSHA256.HashData(salt, Encoding.UTF8.GetBytes(stableParts));
        return Convert.ToHexString(hash)[..MarkerLength];
    }

    internal static bool TryNormalizeEmail(string? value, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        if (trimmed.Length is 0 or > MaximumEmailLength)
        {
            return false;
        }

        foreach (var character in trimmed)
        {
            if (char.IsControl(character) || char.IsWhiteSpace(character))
            {
                return false;
            }
        }

        var at = trimmed.IndexOf('@');
        if (at <= 0 || at != trimmed.LastIndexOf('@') || at == trimmed.Length - 1)
        {
            return false;
        }

        normalized = trimmed.ToLowerInvariant();
        return true;
    }

    internal static bool IsValidMarker(string? value) =>
        value is { Length: MarkerLength } && value.All(Uri.IsHexDigit);

    internal static bool Matches(string expected, string observed)
    {
        if (!IsValidMarker(expected) || !IsValidMarker(observed))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Convert.FromHexString(expected),
            Convert.FromHexString(observed));
    }

    internal static string EncodeSalt(ReadOnlySpan<byte> salt) => Convert.ToBase64String(salt);

    internal static bool TryDecodeSalt(string? value, out byte[] salt)
    {
        salt = [];
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        try
        {
            salt = Convert.FromBase64String(value);
            return salt.Length == SaltBytes;
        }
        catch (FormatException)
        {
            salt = [];
            return false;
        }
    }
}
