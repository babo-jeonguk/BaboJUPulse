using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.Antigravity;
using BaboJUPulse.Core.Quotas.ClaudeCode;
using BaboJUPulse.Core.Quotas.Codex;
using BaboJUPulse.Core.Quotas.OpenCodeGo;

namespace BaboJUPulse.Accounts;

/// <summary>
/// Application composition root for the four known provider compositions and the local
/// account collection.
/// </summary>
internal static class AccountManagerFactory
{
    internal static AccountManager CreateDefault(
        TimeProvider timeProvider,
        Action<QuotaAccountId, QuotaAccountState?, bool> publish,
        Action<string> showMessage)
    {
        var filePath = LocalAccountStore.DefaultFilePath;
        var ownership = AccountCollectionOwner.Acquire(filePath);
        var store = new LocalAccountStore(filePath);
        try
        {
            return new AccountManager(
                store,
                timeProvider,
                [
                    new AntigravityProviderComposition(timeProvider),
                    new ClaudeCodeProviderComposition(timeProvider),
                    new CodexProviderComposition(timeProvider),
                    new OpenCodeGoProviderComposition(timeProvider),
                ],
                publish,
                showMessage,
                ownership);
        }
        catch
        {
            store.Dispose();
            ownership.Dispose();
            throw;
        }
    }
}
