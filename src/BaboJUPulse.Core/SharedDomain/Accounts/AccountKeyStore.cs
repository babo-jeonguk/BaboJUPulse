using System.Globalization;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>A target must not contain a user or account identity of the provider.</summary>
public static class AccountKeyTarget
{
    public const string Namespace = "BaboJUPulse/";

    public static string Create(string providerId, Guid accountId, Guid keyId) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{Namespace}{providerId}/{accountId:D}/{keyId:D}");

    public static string CreateProviderSecret(string providerId, Guid accountId, Guid secretId) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{Namespace}{providerId}/{accountId:D}/provider-secret/{secretId:D}");

    public static bool IsInNamespace(string target)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target);
        return target.StartsWith(Namespace, StringComparison.Ordinal);
    }

    public static bool IsValidAccountTarget(
        string target,
        string providerId,
        Guid accountId)
    {
        if (string.IsNullOrWhiteSpace(target) ||
            string.IsNullOrWhiteSpace(providerId))
        {
            return false;
        }

        var prefix = string.Create(
            CultureInfo.InvariantCulture,
            $"{Namespace}{providerId}/{accountId:D}/");
        if (!target.StartsWith(prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var remainder = target[prefix.Length..];
        const string ProviderSecretSegment = "provider-secret/";
        if (remainder.StartsWith(ProviderSecretSegment, StringComparison.Ordinal))
        {
            return Guid.TryParseExact(remainder[ProviderSecretSegment.Length..], "D", out _);
        }

        return Guid.TryParseExact(remainder, "D", out _);
    }
}

public interface IAccountKeyStore
{
    void Write(string target, ReadOnlySpan<byte> key);

    byte[]? Read(string target);

    /// <summary>Returns true also when the entry was already absent.</summary>
    bool Delete(string target);
}
