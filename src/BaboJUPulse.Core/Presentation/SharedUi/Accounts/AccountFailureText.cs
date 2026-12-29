using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Presentation.SharedUi.Accounts;

/// <summary>
/// Chooses the provider's own sentence for a failure. Add account, account operations, and
/// the account row share these sentences. It also holds the sentence for an
/// **Account Collection** that needs recovery, which the **Tray Popup** and Add account share.
/// </summary>
public static class AccountFailureText
{
    internal const string ReadOnlyCollectionRecoveryMessage =
        "The saved account collection needs recovery. Quota monitoring is paused; no account was changed. Exit BaboJUPulse and follow the account recovery guide in the README.";

    /// <summary>The provider's sentence, or null when it has none for this failure.</summary>
    public static string? Describe(ProviderDescription provider, QuotaFailureKind? kind)
    {
        ArgumentNullException.ThrowIfNull(provider);
        return Find(provider, kind)?.Text;
    }

    /// <summary>
    /// The same sentence for a saved account, or null when nothing is wrong. A stopped
    /// account also says how to start it again.
    /// </summary>
    internal static string? DescribeState(QuotaAccountState state, ProviderDescription provider, bool isEnabled)
    {
        if (FindState(state, provider) is not { } failure)
        {
            return null;
        }

        return !state.IsSuspended || failure.NeedsAddAgain
            ? failure.Text
            : isEnabled
                ? $"{failure.Text} Then disable and enable monitoring."
                : $"{failure.Text} Then enable monitoring.";
    }

    internal static bool NeedsAddAgain(QuotaAccountState state, ProviderDescription provider) =>
        FindState(state, provider) is { NeedsAddAgain: true };

    private static ProviderFailureText? FindState(QuotaAccountState state, ProviderDescription provider)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(provider);
        return state.Status == QuotaRefreshStatus.Refreshing ? null : Find(provider, FailureOf(state));
    }

    private static ProviderFailureText? Find(ProviderDescription provider, QuotaFailureKind? kind) =>
        kind is { } known ? provider.FailureTexts.GetValueOrDefault(known) : null;

    private static QuotaFailureKind? FailureOf(QuotaAccountState state) => state.Status switch
    {
        // An account from an earlier release has no reader any more, whatever its folder is.
        QuotaRefreshStatus.ContextUnavailable =>
            state.Account.AuthorizationKind == QuotaAuthorizationKind.LocalCapture
                ? QuotaFailureKind.ContextRequired
                : QuotaFailureKind.ContextUnavailable,
        QuotaRefreshStatus.BindingUnavailable => QuotaFailureKind.BindingUnavailable,
        _ => state.Failure?.Kind,
    };
}
