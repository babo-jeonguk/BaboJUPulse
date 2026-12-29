using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.Codex;

/// <summary>
/// What shared code needs to know about Codex.
/// Several **Accounts** are possible because each **Account** uses an existing Codex home.
/// </summary>
public static class CodexDescription
{
    public static ProviderDescription Value { get; } = new(CodexQuotaProvider.CodexProviderId, "Codex")
    {
        AllowsMultipleAccounts = true,
        CanConfirmSameAccount = true,
        Enrollment = new ProviderEnrollmentText(
            "EnrollmentIcon.Codex",
            "Local app-server",
            [
                new EnrollmentFact("EnrollmentIcon.Executable", "Runs", "codex.exe app-server, only while reading"),
                new EnrollmentFact("EnrollmentIcon.Endpoint", "Contacts", "OpenAI, through your Codex login"),
                new EnrollmentFact("EnrollmentIcon.Account", "Reads", "Signed-in account and rate limits"),
                new EnrollmentFact("EnrollmentIcon.CredentialManager", "Stores", "Alias, paths, and a keyed fingerprint"),
                new EnrollmentFact("EnrollmentIcon.NoLaunch", "Never stores", "Tokens, email, user or workspace IDs"),
            ],
            "I consent to start this Codex app-server and read this account's quota."),
    };
}
