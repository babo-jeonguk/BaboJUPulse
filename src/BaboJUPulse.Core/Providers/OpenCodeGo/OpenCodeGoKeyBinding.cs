using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.OpenCodeGo;

/// <summary>The digest must never be stored, logged, shown, or used as an account identifier.</summary>
internal static class OpenCodeGoKeyBinding
{
    private const string Domain = "BaboJUPulse/OpenCodeGo/usage-key/v1";

    internal static QuotaBindingMaterial CreateMaterial(ReadOnlySpan<byte> providerSecret)
    {
        var domain = Encoding.UTF8.GetBytes(Domain);
        var data = new byte[domain.Length + sizeof(int) + providerSecret.Length];
        try
        {
            domain.CopyTo(data, 0);
            BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(domain.Length), providerSecret.Length);
            providerSecret.CopyTo(data.AsSpan(domain.Length + sizeof(int)));

            var digest = SHA256.HashData(data);
            try
            {
                return QuotaBindingMaterial.FromStableParts(
                    "opencode-go.usage-key.v1",
                    Convert.ToBase64String(digest));
            }
            finally
            {
                CryptographicOperations.ZeroMemory(digest);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(domain);
            CryptographicOperations.ZeroMemory(data);
        }
    }
}
