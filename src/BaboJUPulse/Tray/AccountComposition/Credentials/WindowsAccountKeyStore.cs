using BaboJUPulse.Core.SharedDomain.Accounts;

namespace BaboJUPulse.Tray.AccountComposition.Credentials;

internal sealed class WindowsAccountKeyStore : IAccountKeyStore
{
    public void Write(string target, ReadOnlySpan<byte> key) => WindowsCredentialStore.Write(target, key);

    public byte[]? Read(string target) => WindowsCredentialStore.Read(target);

    public bool Delete(string target) => WindowsCredentialStore.Delete(target);
}
