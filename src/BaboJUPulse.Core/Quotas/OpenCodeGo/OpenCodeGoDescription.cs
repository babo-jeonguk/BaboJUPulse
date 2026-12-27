namespace BaboJUPulse.Core.Quotas.OpenCodeGo;

/// <summary>What shared code needs to know about OpenCode Go.</summary>
public static class OpenCodeGoDescription
{
    public static ProviderDescription Value { get; } = new(OpenCodeGoProvider.ProviderId, "OpenCode Go");
}
