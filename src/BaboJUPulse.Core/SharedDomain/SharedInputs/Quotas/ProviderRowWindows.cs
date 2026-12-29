namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>The window keys of a **Provider** whose windows are fixed.</summary>
public sealed record ProviderRowWindows(string FiveHour, string SevenDay, string Monthly);
