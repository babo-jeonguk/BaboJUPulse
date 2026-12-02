using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Accounts;

/// <summary>
/// Provider-independent enrollment and rebind workflow over the account collection.
/// Provider-specific settings and the enrollment read stay in the injected composition;
/// shared code owns the local reservation, account binding transaction, and activation.
/// </summary>
public sealed class AccountEnrollmentWorkflow
{
    private readonly AccountRuntimeSet _runtimes;
    private readonly AccountBindingWorkflow _bindingWorkflow;
    private readonly IQuotaProviderComposition _composition;
    private readonly IProviderOperationLimiter _operationLimiter;
    private readonly AccountEnrollmentReservations _reservations;

    private bool IsCurrentProvider(AccountConfiguration configuration) =>
        string.Equals(configuration.ProviderId, _composition.ProviderId.Value, StringComparison.Ordinal);

    private static AccountOperationResult FailedEnrollment(QuotaEnrollmentResult result) =>
        AccountOperationResult.ProviderFailure(
            result.Failure ?? new QuotaReadFailure(QuotaFailureKind.Malformed));

    private static AccountOperationResult Unsupported() =>
        AccountOperationResult.ProviderFailure(new QuotaReadFailure(QuotaFailureKind.Unsupported));

    public AccountEnrollmentWorkflow(
        AccountRuntimeSet runtimes,
        AccountBindingWorkflow bindingWorkflow,
        IQuotaProviderComposition composition,
        IProviderOperationLimiter operationLimiter,
        AccountEnrollmentReservations reservations)
    {
        ArgumentNullException.ThrowIfNull(runtimes);
        ArgumentNullException.ThrowIfNull(bindingWorkflow);
        ArgumentNullException.ThrowIfNull(composition);
        ArgumentNullException.ThrowIfNull(operationLimiter);
        ArgumentNullException.ThrowIfNull(reservations);

        _runtimes = runtimes;
        _bindingWorkflow = bindingWorkflow;
        _composition = composition;
        _operationLimiter = operationLimiter;
        _reservations = reservations;
    }

    public Task<AccountOperationResult> EnrollAsync(
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken) =>
        EnrollCoreAsync(request, providerSecret: null, cancellationToken);

    public Task<AccountOperationResult> EnrollAsync(
        AccountEnrollmentRequest request,
        ReadOnlyMemory<byte> providerSecret,
        CancellationToken cancellationToken) =>
        EnrollCoreAsync(request, providerSecret, cancellationToken);

    private async Task<AccountOperationResult> EnrollCoreAsync(
        AccountEnrollmentRequest request,
        ReadOnlyMemory<byte>? providerSecret,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!_reservations.TryReserve(_composition.ProviderId.Value))
        {
            return Unsupported();
        }

        try
        {
            return await EnrollReservedAsync(request, providerSecret, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            _reservations.Release(_composition.ProviderId.Value);
        }
    }

    private async Task<AccountOperationResult> EnrollReservedAsync(
        AccountEnrollmentRequest request,
        ReadOnlyMemory<byte>? providerSecret,
        CancellationToken cancellationToken)
    {
        var load = await _bindingWorkflow.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (load.IsReadOnly)
        {
            return AccountOperationResult.StorageFailure;
        }

        if (!CanReserveSlot(load))
        {
            return Unsupported();
        }

        var enrollmentResult = await EnrollProviderAsync(
            request,
            providerSecret,
            cancellationToken).ConfigureAwait(false);
        if (enrollmentResult.Enrollment is not { } enrollment)
        {
            return FailedEnrollment(enrollmentResult);
        }

        AccountOperationResult result;
        try
        {
            result = providerSecret is { } value
                ? await _bindingWorkflow
                    .BindNewAsync(request, enrollment, value, cancellationToken)
                    .ConfigureAwait(false)
                : await _bindingWorkflow
                    .BindNewAsync(request, enrollment, cancellationToken)
                    .ConfigureAwait(false);
        }
        catch (AccountCleanupException)
        {
            await AdoptRecoverableAccountAsync(cancellationToken).ConfigureAwait(false);
            throw;
        }

        if (!result.IsSuccess)
        {
            await AdoptRecoverableAccountAsync(cancellationToken).ConfigureAwait(false);
        }

        return result;
    }

    /// <summary>
    /// A failed enrollment can leave its own committed record with cleanup references.
    /// Adopt that exact provider record into a disabled runtime so the user can retry
    /// removal; it never authorizes a read or adopts another provider's record.
    /// </summary>
    private async Task AdoptRecoverableAccountAsync(CancellationToken cancellationToken)
    {
        var load = await _bindingWorkflow.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (load.IsReadOnly)
        {
            return;
        }

        var recoverable = load.Accounts.FirstOrDefault(account => string.Equals(
            account.ProviderId,
            _composition.ProviderId.Value,
            StringComparison.Ordinal));
        if (recoverable is null)
        {
            return;
        }

        var runtime = _runtimes.GetOrCreate(recoverable);
        runtime.SetLocalAccount(recoverable);
        runtime.PublishDisabled();
    }

    private bool CanReserveSlot(LocalAccountLoadResult load) =>
        load.Accounts.Count < LocalAccountStore.MaximumEnrollmentSlots &&
        !load.Accounts.Any(account => string.Equals(
            account.ProviderId,
            _composition.ProviderId.Value,
            StringComparison.Ordinal));

    private async Task<QuotaEnrollmentResult> EnrollProviderAsync(
        AccountEnrollmentRequest request,
        ReadOnlyMemory<byte>? providerSecret,
        CancellationToken cancellationToken)
    {
        using var lease = await _operationLimiter.AcquireAsync(cancellationToken).ConfigureAwait(false);
        if (_composition is IUserSuppliedKeyEnrollment keyEnrollment)
        {
            if (providerSecret is not { IsEmpty: false } secret)
            {
                return QuotaEnrollmentResult.Failed(new QuotaReadFailure(QuotaFailureKind.BindingUnavailable));
            }

            return await keyEnrollment
                .EnrollAsync(request, secret, cancellationToken)
                .ConfigureAwait(false);
        }

        return await _composition
            .EnrollAsync(request, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Single-record compatibility seam used by the existing lifecycle tests. Production
    /// callers always name an explicit <see cref="QuotaAccountId"/>.
    /// </summary>
    internal async Task<AccountOperationResult> RebindAsync(
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken)
    {
        var load = await _bindingWorkflow.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (load.IsReadOnly)
        {
            return AccountOperationResult.StorageFailure;
        }

        if (load.Accounts.Count != 1)
        {
            return Unsupported();
        }

        return await RebindAsync(
            new QuotaAccountId(load.Accounts[0].AccountId),
            request,
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<AccountOperationResult> RebindAsync(
        QuotaAccountId accountId,
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var target = await FindRebindTargetAsync(accountId, cancellationToken).ConfigureAwait(false);
        if (target is null)
        {
            return Unsupported();
        }

        var runtime = _runtimes.GetOrCreate(target.Configuration);
        var gate = _runtimes.GetLifecycleGate(accountId);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await RebindUnderGateAsync(
                target.Load,
                accountId,
                runtime,
                request,
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<RebindTarget?> FindRebindTargetAsync(
        QuotaAccountId accountId,
        CancellationToken cancellationToken)
    {
        var load = await _bindingWorkflow.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (load.IsReadOnly)
        {
            return null;
        }

        var configuration = load.Accounts.FirstOrDefault(
            account => account.AccountId == accountId.Value);
        if (configuration is null ||
            !IsCurrentProvider(configuration) ||
            configuration.AuthorizationKind is
                QuotaAuthorizationKind.UserSuppliedKey or QuotaAuthorizationKind.LocalCapture)
        {
            return null;
        }

        return new RebindTarget(load, configuration);
    }

    private sealed record RebindTarget(
        LocalAccountLoadResult Load,
        AccountConfiguration Configuration);

    private async Task<AccountOperationResult> RebindUnderGateAsync(
        LocalAccountLoadResult load,
        QuotaAccountId accountId,
        AccountRuntime runtime,
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken)
    {
        var outcome = await AccountRuntimeReconciliation
            .ReconcileAsync(load, accountId, runtime, cancellationToken)
            .ConfigureAwait(false);
        if (outcome is AccountReconciliationOutcome.Unreadable)
        {
            return AccountOperationResult.StorageFailure;
        }

        if (outcome is AccountReconciliationOutcome.Deferred)
        {
            return AccountOperationResult.DeferredActivation;
        }

        if (runtime.Configuration is not { } current || !IsCurrentProvider(current))
        {
            return Unsupported();
        }

        if (!await runtime.PrepareForEnrollmentAsync(cancellationToken).ConfigureAwait(false))
        {
            return AccountOperationResult.DeferredActivation;
        }

        var enrollmentResult = await EnrollProviderAsync(
            request,
            providerSecret: null,
            cancellationToken).ConfigureAwait(false);
        if (enrollmentResult.Enrollment is not { } enrollment)
        {
            runtime.PublishDisabled();
            return FailedEnrollment(enrollmentResult);
        }

        var result = await _bindingWorkflow
            .RebindAsync(current, request, enrollment, cancellationToken)
            .ConfigureAwait(false);
        if (result.IsSuccess)
        {
            await SyncRuntimeAfterSuccessAsync(accountId).ConfigureAwait(false);
        }
        else
        {
            await AdoptRecoverableAccountAsync(cancellationToken).ConfigureAwait(false);
        }

        return result;
    }

    private async Task SyncRuntimeAfterSuccessAsync(QuotaAccountId accountId)
    {
        if (!_runtimes.TryGet(accountId, out var runtime))
        {
            return;
        }

        var load = await _bindingWorkflow
            .LoadAsync(CancellationToken.None)
            .ConfigureAwait(false);
        var persisted = load.Accounts.FirstOrDefault(
            account => account.AccountId == accountId.Value);
        if (persisted is not null && runtime.HasAccount)
        {
            runtime.UpdateConfiguration(persisted);
        }
    }
}
