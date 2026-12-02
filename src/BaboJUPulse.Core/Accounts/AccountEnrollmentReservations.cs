using System.Collections.Concurrent;

namespace BaboJUPulse.Core.Accounts;

/// <summary>
/// In-process **Enrollment Reservation** shared by every provider composition. It
/// rejects a concurrent second add for the same Provider before any provider work starts.
/// The persisted collection rechecks the same rule under its write lease, so the
/// reservation is not the durability boundary.
/// </summary>
public sealed class AccountEnrollmentReservations
{
    private readonly ConcurrentDictionary<string, byte> _reserved = new(StringComparer.Ordinal);

    internal bool TryReserve(string providerId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        return _reserved.TryAdd(providerId, 0);
    }

    internal void Release(string providerId) => _reserved.TryRemove(providerId, out _);
}
