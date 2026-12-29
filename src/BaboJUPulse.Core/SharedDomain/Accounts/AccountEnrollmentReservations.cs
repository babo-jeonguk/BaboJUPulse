using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>
/// In-process **Enrollment Reservation** shared by every provider composition. It reads
/// the current collection and reserves a slot inside one admission boundary, so a caller
/// cannot resume with a stale count after another enrollment committed. It rejects a
/// concurrent second add for a single-account Provider and bounds pending attempts
/// together with the persisted collection. The persisted collection rechecks the same
/// provider and capacity policy under its write lease, so the reservation is not the
/// durability boundary.
/// </summary>
public sealed class AccountEnrollmentReservations
{
    private readonly ProviderCatalog _providers;
    private readonly object _gate = new();
    private readonly Dictionary<string, int> _reserved = new(StringComparer.Ordinal);
    private readonly Queue<AdmissionWaiter> _admissionQueue = new();
    private bool _admissionHeld;
    private int _totalReserved;

    public AccountEnrollmentReservations(ProviderCatalog providers)
    {
        ArgumentNullException.ThrowIfNull(providers);
        _providers = providers;
    }

    /// <summary>
    /// Reads the collection and reserves one slot inside one admission boundary, then
    /// runs the provider-independent enrollment work. A committed reservation transitions
    /// from pending to configured before activation so the record and its reservation are
    /// not counted twice.
    /// </summary>
    internal async Task<AccountOperationResult> RunAdmittedAsync(
        string providerId,
        Func<CancellationToken, Task<LocalAccountLoadResult>> loadAsync,
        Func<LocalAccountLoadResult, AccountDurableCommit, CancellationToken, Task<AccountOperationResult>> workAsync,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(workAsync);
        using var admission = await TryReserveAsync(
            providerId,
            loadAsync,
            cancellationToken).ConfigureAwait(false);
        return admission.Failure ?? await workAsync(
            admission.Load,
            admission.DurableCommit,
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<EnrollmentAdmissionResult> TryReserveAsync(
        string providerId,
        Func<CancellationToken, Task<LocalAccountLoadResult>> loadAsync,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        ArgumentNullException.ThrowIfNull(loadAsync);

        using var admission = await EnterAdmissionAsync(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        var load = await loadAsync(cancellationToken).ConfigureAwait(false);
        if (load.IsReadOnly)
        {
            return EnrollmentAdmissionResult.ReadOnly(load);
        }

        lock (_gate)
        {
            // A commit waiting behind this admission snapshot is still counted as
            // pending. That can reject conservatively, but it cannot exceed the bound.
            if (load.Accounts.Count + _totalReserved >= LocalAccountStore.MaximumEnrollmentSlots)
            {
                return EnrollmentAdmissionResult.LimitReached(load);
            }

            if (!_providers.AllowsMultipleAccounts(providerId))
            {
                var providerAlreadyConfigured = load.Accounts.Any(account =>
                    string.Equals(account.ProviderId, providerId, StringComparison.Ordinal));
                if (providerAlreadyConfigured || _reserved.ContainsKey(providerId))
                {
                    return EnrollmentAdmissionResult.LimitReached(load);
                }
            }

            _reserved[providerId] = _reserved.TryGetValue(providerId, out var count)
                ? count + 1
                : 1;
            _totalReserved++;
            return EnrollmentAdmissionResult.Admitted(load, new EnrollmentReservation(this, providerId));
        }
    }

    private async Task<AdmissionLease> EnterAdmissionAsync(CancellationToken cancellationToken)
    {
        var waiter = new AdmissionWaiter();
        lock (_gate)
        {
            if (!_admissionHeld)
            {
                _admissionHeld = true;
                return new AdmissionLease(this);
            }

            _admissionQueue.Enqueue(waiter);
        }

        try
        {
            await waiter.Ready.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            return new AdmissionLease(this);
        }
        catch
        {
            var release = false;
            lock (_gate)
            {
                if (waiter.Ready.Task.IsCompleted)
                {
                    release = true;
                }
                else
                {
                    waiter.Cancelled = true;
                }
            }

            if (release)
            {
                ReleaseAdmission();
            }

            throw;
        }
    }

    private void ReleaseAdmission()
    {
        lock (_gate)
        {
            while (_admissionQueue.Count > 0)
            {
                var waiter = _admissionQueue.Dequeue();
                if (waiter.Cancelled)
                {
                    continue;
                }

                waiter.Ready.TrySetResult();
                return;
            }

            _admissionHeld = false;
        }
    }

    internal bool TryReserve(string providerId, int existingAccountCount)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        ArgumentOutOfRangeException.ThrowIfNegative(existingAccountCount);

        lock (_gate)
        {
            if (existingAccountCount + _totalReserved >= LocalAccountStore.MaximumEnrollmentSlots)
            {
                return false;
            }

            if (!_providers.AllowsMultipleAccounts(providerId) &&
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
            ReleaseLocked(providerId, pendingSlot: true);
        }
    }

    private void ReleaseLocked(string providerId, bool pendingSlot)
    {
        if (_reserved.TryGetValue(providerId, out var count))
        {
            if (count <= 1)
            {
                _ = _reserved.Remove(providerId);
            }
            else
            {
                _reserved[providerId] = count - 1;
            }
        }

        if (pendingSlot && _totalReserved > 0)
        {
            _totalReserved--;
        }
    }

    private sealed class AdmissionWaiter
    {
        internal TaskCompletionSource Ready { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal bool Cancelled { get; set; }
    }

    private sealed class AdmissionLease : IDisposable
    {
        private AccountEnrollmentReservations? _owner;

        internal AdmissionLease(AccountEnrollmentReservations owner)
        {
            _owner = owner;
        }

        public void Dispose()
        {
            Interlocked.Exchange(ref _owner, null)?.ReleaseAdmission();
        }
    }

    internal sealed class EnrollmentReservation : IDisposable
    {
        private readonly AccountEnrollmentReservations _owner;
        private readonly string _providerId;
        private bool _pendingSlot = true;
        private bool _released;

        internal EnrollmentReservation(
            AccountEnrollmentReservations owner,
            string providerId)
        {
            _owner = owner;
            _providerId = providerId;
        }

        /// <summary>
        /// The provider record is now durable, so its pending slot becomes a configured
        /// record. The Provider-local reservation stays held until the operation finishes.
        /// </summary>
        internal async Task MarkCommittedAsync()
        {
            using var admission = await _owner
                .EnterAdmissionAsync(CancellationToken.None)
                .ConfigureAwait(false);
            lock (_owner._gate)
            {
                if (!_pendingSlot)
                {
                    return;
                }

                _pendingSlot = false;
                if (_owner._totalReserved > 0)
                {
                    _owner._totalReserved--;
                }
            }
        }

        public void Dispose()
        {
            lock (_owner._gate)
            {
                if (_released)
                {
                    return;
                }

                _released = true;
                _owner.ReleaseLocked(_providerId, _pendingSlot);
                _pendingSlot = false;
            }
        }
    }
}

internal sealed class EnrollmentAdmissionResult : IDisposable
{
    private readonly AccountEnrollmentReservations.EnrollmentReservation? _reservation;

    private EnrollmentAdmissionResult(
        LocalAccountLoadResult load,
        AccountOperationResult? failure,
        AccountEnrollmentReservations.EnrollmentReservation? reservation)
    {
        Load = load;
        Failure = failure;
        _reservation = reservation;
        DurableCommit = new AccountDurableCommit(
            reservation is null ? null : reservation.MarkCommittedAsync);
    }

    internal LocalAccountLoadResult Load { get; }

    internal AccountOperationResult? Failure { get; }

    internal AccountDurableCommit DurableCommit { get; }

    internal static EnrollmentAdmissionResult Admitted(
        LocalAccountLoadResult load,
        AccountEnrollmentReservations.EnrollmentReservation reservation) =>
        new(load, null, reservation);

    internal static EnrollmentAdmissionResult LimitReached(LocalAccountLoadResult load) =>
        new(load, EnrollmentAdmission.EnrollmentLimitFailure(), null);

    internal static EnrollmentAdmissionResult ReadOnly(LocalAccountLoadResult load) =>
        new(load, AccountOperationResult.StorageFailure, null);

    public void Dispose() => _reservation?.Dispose();
}
