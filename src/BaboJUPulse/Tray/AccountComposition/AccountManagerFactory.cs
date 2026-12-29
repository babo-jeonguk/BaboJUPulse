using BaboJUPulse.Core.Providers.Antigravity;
using BaboJUPulse.Core.Providers.ClaudeCode;
using BaboJUPulse.Core.Providers.Codex;
using BaboJUPulse.Core.Providers.OpenCodeGo;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;
using BaboJUPulse.Tray.AccountComposition.Antigravity;
using BaboJUPulse.Tray.AccountComposition.Credentials;

namespace BaboJUPulse.Tray.AccountComposition;

/// <summary>
/// Application composition root for the four known provider compositions and the local
/// account collection.
/// </summary>
internal static class AccountManagerFactory
{
    internal static AccountCollectionOwner AcquireOwnership() =>
        AccountCollectionOwner.Acquire(LocalAccountStore.DefaultFilePath);

    internal static AccountManager CreateDefault(
        TimeProvider timeProvider,
        ProviderCatalog providers,
        AccountCollectionOwner ownership,
        Action<QuotaAccountId, QuotaAccountState?, bool> publish,
        Action<string> showMessage)
    {
        ArgumentNullException.ThrowIfNull(ownership);

        LocalAccountStore? store = null;
        try
        {
            store = new LocalAccountStore(LocalAccountStore.DefaultFilePath, providers);
            var manager = new AccountManager(
                store,
                new WindowsAccountKeyStore(),
                timeProvider,
                providers,
                CreateCompositions(timeProvider),
                publish,
                showMessage,
                ownership);
            store = null;
            return manager;
        }
        finally
        {
            store?.Dispose();
        }
    }

    private static IQuotaProviderComposition[] CreateCompositions(TimeProvider timeProvider) =>
        [
            new AntigravityProviderComposition(
                timeProvider,
                manualProbe: new WindowsAntigravityCliExecutableProbe(),
                manualRunner: new WindowsAntigravityCliRunner()),
            new ClaudeCodeProviderComposition(timeProvider),
            new CodexProviderComposition(timeProvider),
            new OpenCodeGoProviderComposition(timeProvider),
        ];
}
