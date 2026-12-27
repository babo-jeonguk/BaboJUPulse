namespace BaboJUPulse.Core.Quotas.Codex;

/// <summary>What shared code needs to know about Codex.</summary>
public static class CodexDescription
{
    public static ProviderDescription Value { get; } = new(CodexQuotaProvider.CodexProviderId, "Codex");
}
