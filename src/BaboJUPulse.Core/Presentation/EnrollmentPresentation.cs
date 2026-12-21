using System.Collections.ObjectModel;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

public sealed record EnrollmentFact(string IconKey, string Text);

public sealed record EnrollmentDetailBlock(string Heading, string Body);

public readonly record struct ProviderEnrollmentChoice(
    ProviderId ProviderId,
    string DisplayName,
    string Detail);

/// <summary>
/// Immutable presentation for one provider in the Add account chooser and enrollment
/// dialogs. It maps stable provider identifiers to concise surface copy and preserves the
/// original guidance and consent wording for the Details disclosure. The account-cardinality
/// pill describes the policy capability, not the number of enrolled Accounts.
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
    string DetailsTitle,
    string DetailsIntro,
    IReadOnlyList<EnrollmentDetailBlock> DetailsBlocks,
    IReadOnlyList<EnrollmentDetailBlock> ChooserDetailsBlocks,
    string ChooserDetailsIntro,
    string ShortConsent,
    string FullConsent);

/// <summary>
/// Maps stable provider identifiers to the approved Add account presentation. Order and
/// filtering remain owned by the Account collection coordinator; this catalog only projects
/// the eligible choices it receives.
/// </summary>
public static class EnrollmentPresentation
{
    private const string CodexProviderId = "codex";
    private const string ClaudeCodeProviderId = "claude-code";
    private const string OpenCodeGoProviderId = "opencode-go";
    private const string AntigravityProviderId = "antigravity";

    private const string ChooserVerificationNotice =
        "BaboJUPulse cannot verify which remote subscription an account actually uses; accounts are separated only by local context.";

    private static readonly ReadOnlyCollection<EnrollmentDetailBlock> ChooserAvailabilityBlocks =
        Array.AsReadOnly<EnrollmentDetailBlock>(
        [
            new EnrollmentDetailBlock(
                "Accounts",
                "Claude Code, Codex, and OpenCode Go can have multiple accounts with distinct local contexts. Antigravity allows one account in this release because the CLI documents one shared local sign-in and settings file."),
            new EnrollmentDetailBlock(
                "Availability",
                "Unavailable providers stay listed with the reason they cannot be selected, such as Already added or the local limit of 32 configured or recoverable accounts. A read-only account collection disables every provider until recovery."),
        ]);

    public static IReadOnlyList<EnrollmentDetailBlock> AvailabilityBlocks =>
        ChooserAvailabilityBlocks;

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

    public static IReadOnlyList<ProviderEnrollmentPresentation> Project(
        IReadOnlyList<ProviderEnrollmentChoice> choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        var presentations = new ProviderEnrollmentPresentation[choices.Count];
        for (var index = 0; index < choices.Count; index++)
        {
            var choice = choices[index];
            presentations[index] = Describe(choice.ProviderId, choice.DisplayName, choice.Detail);
        }

        return Array.AsReadOnly(presentations);
    }

    public static int FindInitialSelectionIndex(
        IReadOnlyList<ProviderEnrollmentPresentation> options,
        ProviderId? rememberedProvider)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Count == 0)
        {
            return -1;
        }

        if (rememberedProvider is { } remembered)
        {
            for (var index = 0; index < options.Count; index++)
            {
                if (options[index].ProviderId == remembered)
                {
                    return index;
                }
            }
        }

        return 0;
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
            detailsTitle: "Security & storage",
            detailsIntro: string.Empty,
            details:
            [
                new EnrollmentDetailBlock(
                    string.Empty,
                    "BaboJUPulse starts the selected Codex executable as a short-lived local app-server and reads only the signed-in account and rate-limit snapshots. Starting it can contact OpenAI through your existing Codex login. No token, email, user ID, workspace ID, or raw provider response is stored. Only an alias, the selected paths, and a keyed fingerprint are kept locally. Protection is at the Windows user boundary: same-user malware, administrators, and profile backups or sync tools are outside it."),
                new EnrollmentDetailBlock(
                    "Executable",
                    "Select a Windows-native codex.exe. Add account can offer one local PATH candidate named codex.exe for confirmation, or list multiple detected paths for explicit choice; missing, ambiguous, or failed discovery stays manual with Browse. WSL and shell entry points are not supported."),
                new EnrollmentDetailBlock(
                    "Codex home",
                    "Leave blank only for the first Codex account using the normal Windows configuration. Additional accounts require a distinct existing home. Codex home is independent of executable discovery and is never filled automatically. Do not create or copy homes automatically."),
            ],
            facts:
            [
                new EnrollmentFact("EnrollmentIcon.Executable", "Windows-native Codex executable"),
                new EnrollmentFact("EnrollmentIcon.Server", "Short-lived local app-server"),
                new EnrollmentFact("EnrollmentIcon.Account", "Signed-in account and rate limits"),
                new EnrollmentFact("EnrollmentIcon.Home", "Distinct homes for additional accounts"),
            ],
            shortConsent: "I consent to start the selected Codex app server and read quota for this account.",
            fullConsent: "I consent to start the selected Codex app server and read quota for this account.");

    private static ProviderEnrollmentPresentation CreateClaudeCode(ProviderId providerId) =>
        Create(
            providerId,
            "EnrollmentIcon.Claude",
            "Claude Code",
            "Subscription not verified",
            hasNotice: true,
            noticeTitle: "Subscription not verified",
            noticeSupport: "Local context only",
            detailsTitle: "Unverified context & consent",
            detailsIntro: "BaboJUPulse cannot verify which subscription or account produced these values for this local context.",
            details:
            [
                new EnrollmentDetailBlock(
                    string.Empty,
                    "This is an explicitly unverified local capture context, not a verified subscription identity. BaboJUPulse reads a bounded local snapshot that you produce with a helper you install manually in your own Claude Code status line. It does not start Claude Code, make model requests, read credentials or transcripts, or edit Claude settings. The alias is only a label."),
                new EnrollmentDetailBlock(
                    string.Empty,
                    "A Claude Code configuration directory is a local context, not a verified subscription. Distinct directories are not proof of distinct subscriptions. A project or managed statusLine setting, a copied command, a broadcast wrapper, shared credentials, or a same-directory login change can defeat the intended routing. BaboJUPulse cannot verify which directory produced a snapshot."),
                new EnrollmentDetailBlock(
                    "Directory",
                    "Select an existing directory that you launch Claude Code with through CLAUDE_CONFIG_DIR. Use a distinct existing directory for each account. Add account may offer the default .claude directory or an explicit CLAUDE_CONFIG_DIR from local metadata only, without reading its contents; missing, ambiguous, or failed discovery stays manual with Browse. BaboJUPulse does not read its settings, credentials, or contents."),
                new EnrollmentDetailBlock(
                    "Account alias",
                    "Use a label you recognize, for example the subscription you intend to forward. It is not verified identity."),
                new EnrollmentDetailBlock(
                    "Older accounts",
                    "An older Claude Code account enrolled before configuration directories were supported has no declared context. It remains usable alone. Remove and re-enroll it before adding a second Claude Code account; no default directory is inferred."),
            ],
            facts:
            [
                new EnrollmentFact("EnrollmentIcon.Home", "Distinct existing configuration directory"),
                new EnrollmentFact("EnrollmentIcon.Helper", "Manually installed forwarding helper"),
                new EnrollmentFact("EnrollmentIcon.Snapshot", "Bounded local snapshot"),
                new EnrollmentFact("EnrollmentIcon.NoLaunch", "No Claude Code launch"),
            ],
            shortConsent: "I consent to create a local capture marker and read snapshots from the helper I install.",
            fullConsent: "I consent to create a local capture marker and read a bounded local snapshot produced by the forwarding helper I install manually. I understand that this context is unverified and that I must remove and re-enroll before switching accounts or contexts.");

    private static ProviderEnrollmentPresentation CreateOpenCodeGo(ProviderId providerId) =>
        Create(
            providerId,
            "EnrollmentIcon.OpenCode",
            "OpenCode Go",
            "Workspace not verified",
            hasNotice: true,
            noticeTitle: "Workspace not verified",
            noticeSupport: "Alias is not identity",
            detailsTitle: "Storage, endpoint & consent",
            detailsIntro: "BaboJUPulse cannot verify which workspace or subscription this key belongs to.",
            details:
            [
                new EnrollmentDetailBlock(
                    string.Empty,
                    "BaboJUPulse stores the key only in Windows Credential Manager for the current Windows user and machine, under the BaboJUPulse namespace. It sends the key only as a Bearer credential to the documented usage endpoint https://opencode.ai/inference/go/v1/usage. The alias is a label; BaboJUPulse cannot verify a workspace or subscription identity from this endpoint. Protection is at the Windows user boundary: same-user malware, administrators, and copied profiles are outside it."),
                new EnrollmentDetailBlock(
                    "Account alias",
                    "Use a label you recognize, for example the workspace name. It is not verified provider identity."),
                new EnrollmentDetailBlock(
                    "Key scope",
                    "Use the narrowest key the Console permits. Prefer a restricted key with Usage: Read where your role allows it. Do not grant model request permission just to monitor quota."),
                new EnrollmentDetailBlock(
                    "Revoking access",
                    "To revoke access later, delete or revoke this key in OpenCode Console (Account › Personal API keys, or Settings › Service accounts), then replace or remove the local account. BaboJUPulse never revokes the provider-side key."),
            ],
            facts:
            [
                new EnrollmentFact("Icon.Key", "Separate key per account"),
                new EnrollmentFact("EnrollmentIcon.CredentialManager", "Windows Credential Manager"),
                new EnrollmentFact("EnrollmentIcon.Endpoint", "Documented usage endpoint only"),
                new EnrollmentFact("EnrollmentIcon.Revoke", "Revoke in OpenCode Console"),
            ],
            shortConsent: "I consent to store this key in Windows Credential Manager and send it to the OpenCode Go usage endpoint.",
            fullConsent: "I consent to store this key in Windows Credential Manager for the current Windows user and machine and to send it to the documented OpenCode Go usage endpoint for quota monitoring.");

    private static ProviderEnrollmentPresentation CreateAntigravity(ProviderId providerId) =>
        Create(
            providerId,
            "EnrollmentIcon.Antigravity",
            "Antigravity",
            "CLI sign-in not verified",
            hasNotice: true,
            noticeTitle: "CLI sign-in not verified",
            noticeSupport: "Current sign-in only",
            detailsTitle: "Executable, sign-in & consent",
            detailsIntro: "BaboJUPulse cannot verify which subscription or account produced these values for this CLI sign-in.",
            details:
            [
                new EnrollmentDetailBlock(
                    string.Empty,
                    "This is an explicitly unverified current CLI sign-in, not a verified subscription identity. BaboJUPulse reads quota only when you use Refresh and confirm the context. It does not poll, make model requests, read credentials or transcripts, install, update, or sign in. The alias is only a label."),
                new EnrollmentDetailBlock(
                    "Executable",
                    "Select a signed Windows x64 Antigravity executable named antigravity.exe or agy.exe. Add account can offer local PATH candidates; one unique path is prefilled for your confirmation, multiple paths require an explicit choice, and missing or failed discovery stays manual with Browse. Enrollment inspects the selected file without running it and requires a trusted Google signature. Command scripts, shims, untrusted or unreadable metadata, and other filenames are rejected. If the file changes, remove and re-enroll to approve the replacement."),
            ],
            facts:
            [
                new EnrollmentFact("EnrollmentIcon.Executable", "Signed Windows x64 executable"),
                new EnrollmentFact("EnrollmentIcon.SignIn", "Current CLI sign-in"),
                new EnrollmentFact("EnrollmentIcon.CloseSessions", "Close sessions before Refresh"),
                new EnrollmentFact("Icon.Refresh", "Confirm each manual Refresh"),
            ],
            shortConsent: "I consent to inspect this executable and one fixed-argument run only after each Refresh confirmation.",
            fullConsent: "I consent to inspect this executable and, only after an explicit Refresh and confirmation, run it once with fixed arguments. I understand that the current CLI sign-in is unverified, that I must close existing Antigravity sessions before each refresh, and that I must remove and re-enroll after changing the CLI login or replacing the executable.");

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
            detailsTitle: "Details",
            detailsIntro: string.Empty,
            details: [],
            facts: [],
            shortConsent: string.Empty,
            fullConsent: string.Empty);
    }

    private static ProviderEnrollmentPresentation Create(
        ProviderId providerId,
        string providerIconKey,
        string displayName,
        string rowSubline,
        bool hasNotice,
        string noticeTitle,
        string noticeSupport,
        string detailsTitle,
        string detailsIntro,
        EnrollmentDetailBlock[] details,
        EnrollmentFact[] facts,
        string shortConsent,
        string fullConsent)
    {
        var cardinality = ProviderEnrollmentPolicy.AllowsMultipleAccounts(providerId.Value)
            ? "Multiple accounts"
            : "One account";
        var chooserDetails = new EnrollmentDetailBlock[details.Length + ChooserAvailabilityBlocks.Count];
        details.CopyTo(chooserDetails, 0);
        ChooserAvailabilityBlocks.CopyTo(chooserDetails, details.Length);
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
            detailsTitle,
            detailsIntro,
            Array.AsReadOnly(details),
            Array.AsReadOnly(chooserDetails),
            hasNotice ? ChooserVerificationNotice : string.Empty,
            shortConsent,
            fullConsent);
    }
}
