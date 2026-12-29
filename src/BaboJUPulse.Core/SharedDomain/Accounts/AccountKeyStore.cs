using System.Globalization;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>
/// Namespaced target naming for per-account binding keys. The local account and key
/// identifiers are opaque UUIDs; no provider identity is part of the target.
/// </summary>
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

    /// <summary>
    /// Validates an entry target against the exact owning account scope and one of the
    /// two supported target shapes. A corrupt configuration must not be able to name a
    /// different account or an unrelated credential for deletion.
    /// </summary>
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

/// <summary>
/// Narrow boundary for the protected per-account binding key. A production
/// implementation uses Windows Credential Manager; tests use an in-memory store.
/// </summary>
public interface IAccountKeyStore
{
    void Write(string target, ReadOnlySpan<byte> key);

    byte[]? Read(string target);

    /// <summary>
    /// Deletes one namespaced entry. Returns true when the entry is deleted or was
    /// already absent; false reports a deletion that could not be completed.
    /// </summary>
    bool Delete(string target);
}
