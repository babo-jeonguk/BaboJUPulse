namespace BaboJUPulse.Core.Accounts;

/// <summary>
/// In-process **Enrollment Reservation** shared by every provider composition. It
/// rejects a concurrent second add for a single-account Provider and bounds pending
/// attempts together with the persisted collection. The persisted collection rechecks
/// the same provider and capacity policy under its write lease, so the reservation is
/// not the durability boundary.
/// </summary>
public sealed class AccountEnrollmentReservations
{
    private readonly object _gate = new();
    private readonly Dictionary<string, int> _reserved = new(StringComparer.Ordinal);
    private int _totalReserved;

    internal bool TryReserve(string providerId, int existingAccountCount)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        ArgumentOutOfRangeException.ThrowIfNegative(existingAccountCount);

        lock (_gate)
        {
            if (existingAccountCount + _totalReserved >= ProviderEnrollmentPolicy.MaximumAccounts)
            {
                return false;
            }

            if (!ProviderEnrollmentPolicy.AllowsMultipleAccounts(providerId) &&
                _reserved.ContainsKey(providerId))
            {
                return false;
            }

            _reserved[providerId] = _reserved.TryGetValue(providerId, out var count)
                ? count + 1
                : 1;
            _totalReserved++;
            return true;
        }
    }

    internal void Release(string providerId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        lock (_gate)
        {
            if (!_reserved.TryGetValue(providerId, out var count))
            {
                return;
            }

            if (count <= 1)
            {
                _ = _reserved.Remove(providerId);
            }
            else
            {
                _reserved[providerId] = count - 1;
            }

            _totalReserved--;
        }
    }
}
