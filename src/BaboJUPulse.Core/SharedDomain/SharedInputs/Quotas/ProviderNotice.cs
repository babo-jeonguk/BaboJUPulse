namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>What BaboJUPulse cannot verify about a **Provider**, shown before enrollment.</summary>
public sealed record ProviderNotice(string Title, string Support);
