using BaboJUPulse.Core.SharedDomain.Accounts;

namespace BaboJUPulse.Tray.AccountComposition.Credentials;

/// <summary>
/// Adapts the namespaced Windows Credential Manager boundary to the account key-store
/// contract.
/// </summary>
internal sealed class WindowsAccountKeyStore : IAccountKeyStore
{
    public void Write(string target, ReadOnlySpan<byte> key) => WindowsCredentialStore.Write(target, key);

    public byte[]? Read(string target) => WindowsCredentialStore.Read(target);

    public bool Delete(string target) => WindowsCredentialStore.Delete(target);
}
