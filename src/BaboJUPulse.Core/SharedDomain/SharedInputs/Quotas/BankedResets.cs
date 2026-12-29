namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>A count of zero is valid. A missing count is unavailable.</summary>
public sealed record BankedResets
{
    public BankedResets(int availableCount, DateTimeOffset? earliestExpiry)
    {
        if (availableCount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(availableCount), "A banked-reset count cannot be negative.");
        }

        AvailableCount = availableCount;
        EarliestExpiry = earliestExpiry?.ToUniversalTime();
    }

    public int AvailableCount { get; }

    public DateTimeOffset? EarliestExpiry { get; }
}
