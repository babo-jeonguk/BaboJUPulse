using System.Security.Cryptography;
using System.Text;

namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// Verifies that an observed provider identity still matches the binding recorded for
/// a local account. The key is owned by the credential store; this interface keeps the
/// key and the stored fingerprint behind the adapter's verification boundary.
/// </summary>
public interface IQuotaBindingVerifier
{
    bool Matches(QuotaBindingMaterial material);
}

/// <summary>
/// Creates and checks keyed binding fingerprints. The stored value is an HMAC over the
/// canonical binding material; raw provider identifiers never reach configuration.
/// </summary>
public static class QuotaBindingFingerprint
{
    public const int MinimumKeyBytes = 16;
    public const int MaximumKeyBytes = 64;

    public static string Create(ReadOnlySpan<byte> key, QuotaBindingMaterial material)
    {
        ArgumentNullException.ThrowIfNull(material);
        ValidateKey(key);
        return Convert.ToBase64String(Compute(key, material));
    }

    public static bool Matches(ReadOnlySpan<byte> key, QuotaBindingMaterial material, string expectedFingerprint)
    {
        ArgumentNullException.ThrowIfNull(material);
        if (string.IsNullOrWhiteSpace(expectedFingerprint))
        {
            return false;
        }

        ValidateKey(key);
        byte[] expected;
        try
        {
            expected = Convert.FromBase64String(expectedFingerprint);
        }
        catch (FormatException)
        {
            return false;
        }

        if (expected.Length != 32)
        {
            return false;
        }

        var actual = Compute(key, material);
        try
        {
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(actual);
            CryptographicOperations.ZeroMemory(expected);
        }
    }

    private static byte[] Compute(ReadOnlySpan<byte> key, QuotaBindingMaterial material)
    {
        var data = Encoding.UTF8.GetBytes(material.CanonicalValue);
        try
        {
            return HMACSHA256.HashData(key, data);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(data);
        }
    }

    private static void ValidateKey(ReadOnlySpan<byte> key)
    {
        if (key.Length < MinimumKeyBytes || key.Length > MaximumKeyBytes)
        {
            throw new ArgumentException("The binding key length is outside the supported range.", nameof(key));
        }
    }
}
