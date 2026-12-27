namespace BaboJUPulse.Core.Quotas.Antigravity;

/// <summary>What shared code needs to know about Antigravity.</summary>
public static class AntigravityDescription
{
    public static ProviderDescription Value { get; } = new(AntigravityQuotaProvider.AntigravityProviderId, "Antigravity")
    {
        AccountLabel = "Antigravity (unverified local context)",
    };
}
