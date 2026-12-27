namespace BaboJUPulse.Core.Quotas.ClaudeCode;

/// <summary>What shared code needs to know about Claude Code.</summary>
public static class ClaudeCodeDescription
{
    public static ProviderDescription Value { get; } = new(ClaudeCodeQuotaProvider.ClaudeCodeProviderId, "Claude Code")
    {
        AccountLabel = "Claude Code (unverified local context)",
    };
}
