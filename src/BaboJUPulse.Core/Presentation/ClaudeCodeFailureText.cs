using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// Says what is wrong with a Claude Code account and what the user can do about it.
/// Add account, account operations, and the account row share these sentences.
/// </summary>
public static class ClaudeCodeFailureText
{
    internal static readonly ProviderId ClaudeCode = new("claude-code");

    internal const string AddAgain = "Remove this account and add it again to read its limits.";

    public static string? Describe(ProviderId providerId, QuotaFailureKind? kind) =>
        providerId == ClaudeCode
            ? kind switch
            {
                QuotaFailureKind.AuthRequired => "Sign in to Claude Code with this folder.",
                QuotaFailureKind.NoSubscriptionQuota =>
                    "Claude Code reports no plan limits. Sign in with this folder, using a Claude subscription.",
                QuotaFailureKind.Unsupported => "Claude Code was not found. Install claude.exe for Windows.",
                QuotaFailureKind.Transient or QuotaFailureKind.Malformed =>
                    "Couldn't read limits from Claude Code.",
                QuotaFailureKind.DuplicateContext => "Another account already uses this folder.",
                QuotaFailureKind.ContextUnavailable => "This folder is not available.",
                QuotaFailureKind.ContextRequired or
                    QuotaFailureKind.AccountMismatch or
                    QuotaFailureKind.BindingUnavailable => AddAgain,
                _ => null,
            }
            : null;

    /// <summary>
    /// The same sentence for a saved account, or null when nothing is wrong. A stopped
    /// account also says how to start it again.
    /// </summary>
    internal static string? DescribeState(QuotaAccountState state, bool isEnabled)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Status == QuotaRefreshStatus.Refreshing ||
            Describe(state.Account.ProviderId, FailureOf(state)) is not { } text)
        {
            return null;
        }

        return !state.IsSuspended || text == AddAgain
            ? text
            : isEnabled
                ? $"{text} Then disable and enable monitoring."
                : $"{text} Then enable monitoring.";
    }

    internal static bool NeedsAddAgain(QuotaAccountState state) =>
        DescribeState(state, isEnabled: true) == AddAgain;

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
