using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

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
        using var operation = _runtimes.TryBeginOperation();
        if (operation is null)
        {
            return AccountOperationResult.StorageFailure;
        }

        return await _reservations
            .RunAdmittedAsync(
                _composition.ProviderId.Value,
                _bindingWorkflow.LoadAsync,
                (load, onDurableCommit, token) => EnrollAdmittedAsync(
                    request,
                    providerSecret,
                    load,
                    onDurableCommit,
                    token),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<AccountOperationResult> EnrollAdmittedAsync(
        AccountEnrollmentRequest request,
        ReadOnlyMemory<byte>? providerSecret,
        LocalAccountLoadResult load,
        AccountDurableCommit onDurableCommit,
        CancellationToken cancellationToken)
    {
        if (EnrollmentAdmission.ValidateContext(
            _composition,
            request,
            load.Accounts,
            rebindAccountId: null) is { } contextFailure)
        {
            return AccountOperationResult.ProviderFailure(contextFailure);
        }

        return await EnrollReservedAsync(
            request,
            providerSecret,
            EnrollmentAdmission.CreateDurableValidator(
                _composition,
                request,
                rebindAccountId: null),
            onDurableCommit,
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<AccountOperationResult> EnrollReservedAsync(
        AccountEnrollmentRequest request,
        ReadOnlyMemory<byte>? providerSecret,
        AccountStoreDurableValidator? durableValidator,
        AccountDurableCommit onDurableCommit,
        CancellationToken cancellationToken)
    {
        var accountId = QuotaAccountId.New();
        var enrollmentResult = await EnrollProviderAsync(
            request,
            providerSecret,
            cancellationToken).ConfigureAwait(false);
        if (enrollmentResult.Enrollment is not { } enrollment)
        {
            return AccountOperationResult.FailedEnrollment(enrollmentResult);
        }

        AccountOperationResult result;
        try
        {
            result = durableValidator is null
                ? providerSecret is { } unvalidatedSecret
                    ? await _bindingWorkflow
                        .BindNewAsync(
                            request,
                            enrollment,
                            accountId,
                            unvalidatedSecret,
                            onDurableCommit,
                            cancellationToken)
                        .ConfigureAwait(false)
                    : await _bindingWorkflow
                        .BindNewAsync(
                            request,
                            enrollment,
                            accountId,
                            onDurableCommit,
                            cancellationToken)
                        .ConfigureAwait(false)
                : providerSecret is { } validatedSecret
                    ? await _bindingWorkflow
                        .BindNewAsync(
                            request,
                            enrollment,
                            accountId,
                            validatedSecret,
                            durableValidator,
                            onDurableCommit,
                            cancellationToken)
                        .ConfigureAwait(false)
                    : await _bindingWorkflow
                        .BindNewAsync(
                            request,
                            enrollment,
                            accountId,
                            durableValidator,
                            onDurableCommit,
                            cancellationToken)
                        .ConfigureAwait(false);
        }
        catch (AccountCleanupException)
        {
            await AdoptRecoverableAccountAsync(accountId, cancellationToken).ConfigureAwait(false);
            throw;
        }

        if (!result.IsSuccess)
        {
            await AdoptRecoverableAccountAsync(accountId, cancellationToken).ConfigureAwait(false);
        }

        return result;
    }

    /// <summary>
    /// A failed enrollment can leave its own committed record with cleanup references.
    /// Adopt only that exact local Account into a disabled runtime so the user can retry
    /// removal; it never authorizes a read or adopts a sibling record.
    /// </summary>
    private async Task AdoptRecoverableAccountAsync(
        QuotaAccountId accountId,
        CancellationToken cancellationToken)
    {
        var load = await _bindingWorkflow.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (load.IsReadOnly)
        {
            return;
        }

        var recoverable = load.Accounts.FirstOrDefault(
            account => account.AccountId == accountId.Value);
        if (recoverable is null ||
            !string.Equals(
                recoverable.ProviderId,
                _composition.ProviderId.Value,
                StringComparison.Ordinal))
        {
            return;
        }

        var runtime = _runtimes.GetOrCreate(recoverable);
        runtime.SetLocalAccount(recoverable);
        runtime.PublishDisabled();
    }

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
                return QuotaEnrollmentResult.MissingProviderSecret;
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
            return AccountOperationResult.UnsupportedProvider();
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
        using var operation = _runtimes.TryBeginOperation();
        if (operation is null)
        {
            return AccountOperationResult.StorageFailure;
        }

        var gate = _runtimes.GetLifecycleGate(accountId);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await RebindUnderGateAsync(accountId, request, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<AccountOperationResult> RebindUnderGateAsync(
        QuotaAccountId accountId,
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken)
    {
        var lookup = await FindRebindTargetAsync(accountId, cancellationToken).ConfigureAwait(false);
        if (lookup.Failure is not null)
        {
            return lookup.Failure;
        }

        if (lookup.Load is not { } load || lookup.Configuration is not { } configuration)
        {
            return AccountOperationResult.UnsupportedProvider();
        }

        if (EnrollmentAdmission.ValidateContext(
            _composition,
            request,
            load.Accounts,
            accountId) is { } contextFailure)
        {
            return AccountOperationResult.ProviderFailure(contextFailure);
        }

        var runtime = _runtimes.GetOrCreate(configuration);
        var prepared = await PrepareRebindRuntimeAsync(
            load,
            accountId,
            runtime,
            cancellationToken).ConfigureAwait(false);
        if (prepared.Failure is not null)
        {
            return prepared.Failure;
        }

        if (prepared.Configuration is not { } current)
        {
            return AccountOperationResult.UnsupportedProvider();
        }

        return await CompleteRebindAsync(
            accountId,
            runtime,
            current,
            request,
            EnrollmentAdmission.CreateDurableValidator(_composition, request, accountId),
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<RebindStep> FindRebindTargetAsync(
        QuotaAccountId accountId,
        CancellationToken cancellationToken)
    {
        var load = await _bindingWorkflow.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (load.IsReadOnly)
        {
            return new RebindStep(AccountOperationResult.StorageFailure, null, null);
        }

        var configuration = load.Accounts.FirstOrDefault(
            account => account.AccountId == accountId.Value);
        if (configuration is null ||
            !IsCurrentProvider(configuration) ||
            configuration.AuthorizationKind is
                QuotaAuthorizationKind.UserSuppliedKey or QuotaAuthorizationKind.LocalCapture)
        {
            return new RebindStep(AccountOperationResult.UnsupportedProvider(), null, null);
        }

        return new RebindStep(null, load, configuration);
    }

    private async Task<RebindStep> PrepareRebindRuntimeAsync(
        LocalAccountLoadResult load,
        QuotaAccountId accountId,
        AccountRuntime runtime,
        CancellationToken cancellationToken)
    {
        var outcome = await AccountRuntimeReconciliation
            .ReconcileAsync(load, accountId, runtime, cancellationToken)
            .ConfigureAwait(false);
        if (outcome is AccountReconciliationOutcome.Unreadable)
        {
            return new RebindStep(AccountOperationResult.StorageFailure, null, null);
        }

        if (outcome is AccountReconciliationOutcome.Deferred)
        {
            return new RebindStep(AccountOperationResult.DeferredActivation, null, null);
        }

        if (runtime.Configuration is not { } current || !IsCurrentProvider(current))
        {
            return new RebindStep(AccountOperationResult.UnsupportedProvider(), null, null);
        }

        if (!await runtime.PrepareForEnrollmentAsync(cancellationToken).ConfigureAwait(false))
        {
            return new RebindStep(AccountOperationResult.DeferredActivation, null, null);
        }

        return new RebindStep(null, null, current);
    }

    private async Task<AccountOperationResult> CompleteRebindAsync(
        QuotaAccountId accountId,
        AccountRuntime runtime,
        AccountConfiguration current,
        AccountEnrollmentRequest request,
        AccountStoreDurableValidator? durableValidator,
        CancellationToken cancellationToken)
    {
        var enrollmentResult = await EnrollProviderAsync(
            request,
            providerSecret: null,
            cancellationToken).ConfigureAwait(false);
        if (enrollmentResult.Enrollment is not { } enrollment)
        {
            runtime.PublishDisabled();
            return AccountOperationResult.FailedEnrollment(enrollmentResult);
        }

        var rollbackValidator = EnrollmentAdmission.CreateDurableValidatorForConfiguration(
            _composition,
            current);
        var result = durableValidator is null
            ? await _bindingWorkflow
                .RebindAsync(current, request, enrollment, cancellationToken)
                .ConfigureAwait(false)
            : await _bindingWorkflow
                .RebindAsync(
                    current,
                    request,
                    enrollment,
                    durableValidator,
                    rollbackValidator,
                    cancellationToken)
                .ConfigureAwait(false);
        if (result.IsSuccess)
        {
            await SyncRuntimeAfterSuccessAsync(accountId).ConfigureAwait(false);
        }
        else
        {
            await AdoptRecoverableAccountAsync(accountId, cancellationToken).ConfigureAwait(false);
        }

        return result;
    }

    private sealed record RebindStep(
        AccountOperationResult? Failure,
        LocalAccountLoadResult? Load,
        AccountConfiguration? Configuration);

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
