using System.Globalization;

namespace BaboJUPulse.Core.Accounts;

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
