using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.Antigravity;
using BaboJUPulse.Core.Quotas.ClaudeCode;
using BaboJUPulse.Core.Quotas.Codex;
using BaboJUPulse.Core.Quotas.OpenCodeGo;

namespace BaboJUPulse.Accounts;

/// <summary>
/// Application composition root for the two known provider compositions and the one
/// local account runtime.
/// </summary>
internal static class AccountManagerFactory
{
    internal static AccountManager CreateDefault(
        TimeProvider timeProvider,
        Action<QuotaAccountState?, bool> publish,
        Action<string> showMessage) =>
        new(
            new LocalAccountStore(),
            timeProvider,
            [
                new AntigravityProviderComposition(timeProvider),
                new ClaudeCodeProviderComposition(timeProvider),
                new CodexProviderComposition(timeProvider),
                new OpenCodeGoProviderComposition(timeProvider),
            ],
            publish,
            showMessage);
}
