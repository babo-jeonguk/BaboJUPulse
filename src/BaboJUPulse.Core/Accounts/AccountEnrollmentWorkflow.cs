using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Accounts;

/// <summary>
/// Provider-independent enrollment and rebind workflow. Provider-specific settings and
/// the enrollment read stay in the injected provider composition; shared code owns the
/// local account binding transaction and activation.
/// </summary>
public sealed class AccountEnrollmentWorkflow
{
    private readonly AccountRuntime _runtime;
    private readonly AccountBindingWorkflow _bindingWorkflow;
    private readonly IQuotaProviderComposition _composition;
    private readonly SemaphoreSlim _operationGate;

    private bool IsCurrentProvider(AccountConfiguration configuration) =>
        string.Equals(configuration.ProviderId, _composition.ProviderId.Value, StringComparison.Ordinal);

    private static AccountOperationResult FailedEnrollment(QuotaEnrollmentResult result) =>
        AccountOperationResult.ProviderFailure(
            result.Failure ?? new QuotaReadFailure(QuotaFailureKind.Malformed));

    public AccountEnrollmentWorkflow(
        AccountRuntime runtime,
        AccountBindingWorkflow bindingWorkflow,
        IQuotaProviderComposition composition,
        SemaphoreSlim operationGate)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentNullException.ThrowIfNull(bindingWorkflow);
        ArgumentNullException.ThrowIfNull(composition);
        ArgumentNullException.ThrowIfNull(operationGate);

        _runtime = runtime;
        _bindingWorkflow = bindingWorkflow;
        _composition = composition;
        _operationGate = operationGate;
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
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (await ReconcileBeforeOperationAsync(true, cancellationToken)
                .ConfigureAwait(false) is { } failure)
            {
                return failure;
            }

            if (_runtime.HasAccount)
            {
                return AccountOperationResult.ProviderFailure(new QuotaReadFailure(QuotaFailureKind.Unsupported));
            }

            if (!await _runtime.PrepareForEnrollmentAsync(cancellationToken).ConfigureAwait(false))
            {
                return AccountOperationResult.DeferredActivation;
            }

            QuotaEnrollmentResult enrollmentResult;
            if (_composition is IUserSuppliedKeyEnrollment keyEnrollment)
            {
                if (providerSecret is not { IsEmpty: false } secret)
                {
                    return AccountOperationResult.ProviderFailure(
                        new QuotaReadFailure(QuotaFailureKind.BindingUnavailable));
                }

                enrollmentResult = await keyEnrollment
                    .EnrollAsync(request, secret, cancellationToken)
                    .ConfigureAwait(false);
            }
            else
            {
                enrollmentResult = await _composition
                    .EnrollAsync(request, cancellationToken)
                    .ConfigureAwait(false);
            }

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
                await ReconcileAfterOperationAsync().ConfigureAwait(false);
                throw;
            }

            if (result.IsSuccess)
            {
                await SyncRuntimeAfterSuccessAsync().ConfigureAwait(false);
            }
            else
            {
                await ReconcileAfterOperationAsync().ConfigureAwait(false);
            }

            return result;
        }
        finally
        {
            _operationGate.Release();
        }
    }

    public async Task<AccountOperationResult> RebindAsync(
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (await ReconcileBeforeOperationAsync(false, cancellationToken)
                .ConfigureAwait(false) is { } failure)
            {
                return failure;
            }

            if (_runtime.Configuration is not { } configuration || !IsCurrentProvider(configuration))
            {
                return AccountOperationResult.ProviderFailure(new QuotaReadFailure(QuotaFailureKind.Unsupported));
            }

            if (configuration.AuthorizationKind is
                QuotaAuthorizationKind.UserSuppliedKey or QuotaAuthorizationKind.LocalCapture)
            {
                return AccountOperationResult.ProviderFailure(
                    new QuotaReadFailure(QuotaFailureKind.Unsupported));
            }

            if (!await _runtime.PrepareForEnrollmentAsync(cancellationToken).ConfigureAwait(false))
            {
                return AccountOperationResult.DeferredActivation;
            }

            var enrollmentResult = await _composition
                .EnrollAsync(request, cancellationToken)
                .ConfigureAwait(false);
            if (enrollmentResult.Enrollment is not { } enrollment)
            {
                _runtime.PublishDisabled();
                return FailedEnrollment(enrollmentResult);
            }

            AccountOperationResult result;
            try
            {
                result = await _bindingWorkflow
                    .RebindAsync(configuration, request, enrollment, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (AccountCleanupException)
            {
                await ReconcileAfterOperationAsync().ConfigureAwait(false);
                throw;
            }

            if (result.IsSuccess)
            {
                await SyncRuntimeAfterSuccessAsync().ConfigureAwait(false);
            }
            else
            {
                await ReconcileAfterOperationAsync().ConfigureAwait(false);
            }

            return result;
        }
        finally
        {
            _operationGate.Release();
        }
    }

    private async Task<AccountOperationResult?> ReconcileBeforeOperationAsync(
        bool allowUnreadable,
        CancellationToken cancellationToken)
    {
        var load = await _bindingWorkflow.LoadAsync(cancellationToken).ConfigureAwait(false);
        var outcome = await AccountRuntimeReconciliation
            .ReconcileAsync(load, _runtime, cancellationToken)
            .ConfigureAwait(false);
        return outcome switch
        {
            AccountReconciliationOutcome.Unreadable when !allowUnreadable =>
                AccountOperationResult.StorageFailure,
            AccountReconciliationOutcome.Deferred => AccountOperationResult.DeferredActivation,
            _ => null,
        };
    }

    private async Task ReconcileAfterOperationAsync()
    {
        var load = await _bindingWorkflow
            .LoadAsync(CancellationToken.None)
            .ConfigureAwait(false);
        _ = await AccountRuntimeReconciliation
            .ReconcileAsync(load, _runtime, CancellationToken.None)
            .ConfigureAwait(false);
    }

    private async Task SyncRuntimeAfterSuccessAsync()
    {
        var load = await _bindingWorkflow
            .LoadAsync(CancellationToken.None)
            .ConfigureAwait(false);
        if (load.Configuration is { } persisted && _runtime.HasAccount)
        {
            _runtime.UpdateConfiguration(persisted);
        }
    }
}
