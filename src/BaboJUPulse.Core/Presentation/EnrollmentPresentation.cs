using System.Collections.ObjectModel;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

/// <summary>One Details row: an icon, a short label, and a short value.</summary>
public sealed record EnrollmentFact(string IconKey, string Label, string Text);

/// <summary>
/// Immutable presentation for one provider in the Add account window and standalone
/// enrollment wrappers. It maps stable provider identifiers to concise surface copy, one
/// consent sentence, and the label/value facts of the collapsed Details disclosure. The account-cardinality pill describes policy capability, not the
/// number of enrolled Accounts.
/// </summary>
public sealed record ProviderEnrollmentPresentation(
    ProviderId ProviderId,
    string ProviderIconKey,
    string DisplayName,
    string RowSubline,
    bool HasNotice,
    string NoticeTitle,
    string NoticeSupport,
    string CardinalityPill,
    IReadOnlyList<EnrollmentFact> Facts,
    string Consent);

/// <summary>
/// Maps stable provider identifiers to the approved Add account presentation. Order,
/// availability, and reasons remain owned by the availability projector and coordinator.
/// </summary>
public static class EnrollmentPresentation
{
    private const string CodexProviderId = "codex";
    private const string ClaudeCodeProviderId = "claude-code";
    private const string OpenCodeGoProviderId = "opencode-go";
    private const string AntigravityProviderId = "antigravity";

    public static ProviderEnrollmentPresentation Describe(
        ProviderId providerId,
        string fallbackDisplayName,
        string fallbackDetail)
    {
        ArgumentNullException.ThrowIfNull(fallbackDisplayName);
        ArgumentNullException.ThrowIfNull(fallbackDetail);

        var providerValue = providerId.Value;
        return providerValue switch
        {
            CodexProviderId => CreateCodex(providerId),
            ClaudeCodeProviderId => CreateClaudeCode(providerId),
            OpenCodeGoProviderId => CreateOpenCodeGo(providerId),
            AntigravityProviderId => CreateAntigravity(providerId),
            _ => CreateFallback(providerId, fallbackDisplayName, fallbackDetail),
        };
    }

    private static ProviderEnrollmentPresentation CreateCodex(ProviderId providerId) =>
        Create(
            providerId,
            "EnrollmentIcon.Codex",
            "Codex",
            "Local app-server",
            hasNotice: false,
            noticeTitle: string.Empty,
            noticeSupport: string.Empty,
            facts:
            [
                new EnrollmentFact("EnrollmentIcon.Executable", "Runs", "codex.exe app-server, only while reading"),
                new EnrollmentFact("EnrollmentIcon.Endpoint", "Contacts", "OpenAI, through your Codex login"),
                new EnrollmentFact("EnrollmentIcon.Account", "Reads", "Signed-in account and rate limits"),
                new EnrollmentFact("EnrollmentIcon.CredentialManager", "Stores", "Alias, paths, and a keyed fingerprint"),
                new EnrollmentFact("EnrollmentIcon.NoLaunch", "Never stores", "Tokens, email, user or workspace IDs"),
            ],
            consent: "I consent to start this Codex app-server and read this account's quota.");

    private static ProviderEnrollmentPresentation CreateClaudeCode(ProviderId providerId) =>
        Create(
            providerId,
            "EnrollmentIcon.Claude",
            "Claude Code",
            "Subscription not verified",
            hasNotice: true,
            noticeTitle: "Subscription not verified",
            noticeSupport: "Local context only",
            facts:
            [
                new EnrollmentFact("EnrollmentIcon.Snapshot", "Reads", "Quota; checks statusLine while setup is open"),
                new EnrollmentFact("EnrollmentIcon.CredentialManager", "Stores", "Alias, folder path, and a capture marker"),
                new EnrollmentFact("EnrollmentIcon.NoLaunch", "Never touches", "Logins, transcripts; never writes settings"),
                new EnrollmentFact("EnrollmentIcon.Home", "Per account", "Its own folder and its own command"),
                new EnrollmentFact("EnrollmentIcon.CloseSessions", "Before switching", "Account/org/folder: stop sessions, remove, add"),
            ],
            consent: "I consent to create a local capture marker, check statusLine in settings.json while setup is open, and read quota from the status line command I add.");

    private static ProviderEnrollmentPresentation CreateOpenCodeGo(ProviderId providerId) =>
        Create(
            providerId,
            "EnrollmentIcon.OpenCode",
            "OpenCode Go",
            "Workspace not verified",
            hasNotice: true,
            noticeTitle: "Workspace not verified",
            noticeSupport: "Alias is not identity",
            facts:
            [
                new EnrollmentFact("EnrollmentIcon.CredentialManager", "Key stored in", "Windows Credential Manager"),
                new EnrollmentFact("EnrollmentIcon.Endpoint", "Key sent to", "https://opencode.ai/inference/go/v1/usage"),
                new EnrollmentFact("Icon.Key", "Key scope", "Prefer restricted Usage: Read"),
                new EnrollmentFact("EnrollmentIcon.Revoke", "Revoke in", "OpenCode Console"),
            ],
            consent: "I consent to store this key in Windows Credential Manager and send it to the OpenCode Go usage endpoint to read quota.");

    private static ProviderEnrollmentPresentation CreateAntigravity(ProviderId providerId) =>
        Create(
            providerId,
            "EnrollmentIcon.Antigravity",
            "Antigravity",
            "CLI sign-in not verified",
            hasNotice: true,
            noticeTitle: "CLI sign-in not verified",
            noticeSupport: "Current sign-in only",
            facts:
            [
                new EnrollmentFact("EnrollmentIcon.Executable", "Runs", "Once per Refresh you confirm"),
                new EnrollmentFact("EnrollmentIcon.CredentialManager", "Accepts", "Google-signed antigravity.exe or agy.exe"),
                new EnrollmentFact("EnrollmentIcon.NoLaunch", "Never reads", "Credentials or transcripts"),
                new EnrollmentFact("EnrollmentIcon.CloseSessions", "Each Refresh", "Close Antigravity sessions first"),
                new EnrollmentFact("EnrollmentIcon.SignIn", "New login or file", "Remove, then add again"),
            ],
            consent: "I consent to inspect this executable now and run its fixed quota command once after each Refresh I confirm.");

    private static ProviderEnrollmentPresentation CreateFallback(
        ProviderId providerId,
        string displayName,
        string detail)
    {
        var name = string.IsNullOrWhiteSpace(displayName) ? providerId.Value : displayName;
        var subline = string.IsNullOrWhiteSpace(detail) ? "One account in this release." : detail;
        return Create(
            providerId,
            "Icon.Settings",
            name,
            subline,
            hasNotice: false,
            noticeTitle: string.Empty,
            noticeSupport: string.Empty,
            facts: [],
            consent: string.Empty);
    }

    private static ProviderEnrollmentPresentation Create(
        ProviderId providerId,
        string providerIconKey,
        string displayName,
        string rowSubline,
        bool hasNotice,
        string noticeTitle,
        string noticeSupport,
        EnrollmentFact[] facts,
        string consent)
    {
        var cardinality = ProviderEnrollmentPolicy.AllowsMultipleAccounts(providerId.Value)
            ? "Multiple accounts"
            : "One account";
        return new ProviderEnrollmentPresentation(
            providerId,
            providerIconKey,
            displayName,
            rowSubline,
            hasNotice,
            noticeTitle,
            noticeSupport,
            cardinality,
            Array.AsReadOnly(facts),
            consent);
    }
}
