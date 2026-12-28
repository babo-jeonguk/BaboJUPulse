namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// The provider's authoritative count of banked resets. An absent value is
/// unavailable; a count of zero is valid. Detail rows and reset ownership are not
/// part of this contract and are never used to consume a reset.
/// </summary>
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
