using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

internal enum AccountReconciliationOutcome
{
    NoConfiguration,
    Unchanged,
    Reconciled,
    Unreadable,
    Deferred,
}

/// <summary>
/// Keeps one running **Account** aligned with the recoverable record that is actually
/// persisted. A failed enrollment or rebind can leave a newer configuration and pending
/// protected-entry targets on disk while the runtime still holds no account or an older
/// binding. Lifecycle operations adopt that exact record before they write or delete
/// credentials, so pending cleanup references cannot be overwritten.
/// </summary>
internal static class AccountRuntimeReconciliation
{
    internal static Task<AccountReconciliationOutcome> ReconcileAsync(
        LocalAccountLoadResult load,
        QuotaAccountId accountId,
        AccountRuntimeSet runtimes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(load);
        ArgumentNullException.ThrowIfNull(runtimes);
        return ReconcileCoreAsync(load, accountId, runtimes, runtime: null, cancellationToken);
    }

    internal static Task<AccountReconciliationOutcome> ReconcileAsync(
        LocalAccountLoadResult load,
        QuotaAccountId accountId,
        AccountRuntime runtime,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(load);
        ArgumentNullException.ThrowIfNull(runtime);
        return ReconcileCoreAsync(load, accountId, runtimes: null, runtime, cancellationToken);
    }

    private static async Task<AccountReconciliationOutcome> ReconcileCoreAsync(
        LocalAccountLoadResult load,
        QuotaAccountId accountId,
        AccountRuntimeSet? runtimes,
        AccountRuntime? runtime,
        CancellationToken cancellationToken)
    {
        if (load.IsReadOnly)
        {
            return AccountReconciliationOutcome.Unreadable;
        }

        var persisted = load.Accounts.FirstOrDefault(
            account => account.AccountId == accountId.Value);
        if (persisted is null)
        {
            return AccountReconciliationOutcome.NoConfiguration;
        }

        if (runtime is null)
        {
            if (runtimes is null)
            {
                return AccountReconciliationOutcome.NoConfiguration;
            }

            if (!runtimes.TryGet(accountId, out runtime))
            {
                runtime = runtimes.GetOrCreate(persisted);
                runtime.SetLocalAccount(persisted);
                runtime.PublishDisabled();
                return AccountReconciliationOutcome.Reconciled;
            }
        }

        if (runtime.Configuration is { } current && HasSameProtectedReferences(current, persisted))
        {
            return AccountReconciliationOutcome.Unchanged;
        }

        if (!await runtime.PrepareForEnrollmentAsync(cancellationToken).ConfigureAwait(false))
        {
            return AccountReconciliationOutcome.Deferred;
        }

        runtime.SetLocalAccount(persisted);
        runtime.PublishDisabled();
        return AccountReconciliationOutcome.Reconciled;
    }

    private static bool HasSameProtectedReferences(
        AccountConfiguration current,
        AccountConfiguration persisted) =>
        current.AccountId == persisted.AccountId &&
        string.Equals(current.ProviderId, persisted.ProviderId, StringComparison.Ordinal) &&
        current.BindingKeyId == persisted.BindingKeyId &&
        string.Equals(current.BindingFingerprint, persisted.BindingFingerprint, StringComparison.Ordinal) &&
        current.ProviderSecretKeyId == persisted.ProviderSecretKeyId &&
        current.AuthorizationKind == persisted.AuthorizationKind &&
        PendingTargetsEqual(current.PendingCleanupTargets, persisted.PendingCleanupTargets);

    private static bool PendingTargetsEqual(
        IReadOnlyList<string>? left,
        IReadOnlyList<string>? right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left is null || right is null || left.Count != right.Count)
        {
            return false;
        }

        for (var index = 0; index < left.Count; index++)
        {
            if (!string.Equals(left[index], right[index], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }
}
