namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// The keys of the **Quota Windows** that fill the 5-hour, 7-day, and monthly meters of an
/// account row, for a **Provider** whose windows are fixed.
/// </summary>
public sealed record ProviderRowWindows(string FiveHour, string SevenDay, string Monthly);
