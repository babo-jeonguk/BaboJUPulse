using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Accounts;

/// <summary>
/// Implements explicit enrollment and rebind. The provider read happens before any new
/// binding is written; the shared binding workflow owns persistence and rollback, and
/// activation only happens after the new state is stored.
/// </summary>
internal sealed class AccountEnrollmentWorkflow
{
    private readonly TimeProvider _timeProvider;
    private readonly AccountRuntime _runtime;
    private readonly AccountBindingWorkflow _bindingWorkflow;
    private readonly SemaphoreSlim _operationGate;

    internal AccountEnrollmentWorkflow(
        TimeProvider timeProvider,
        AccountRuntime runtime,
        AccountBindingWorkflow bindingWorkflow,
        SemaphoreSlim operationGate)
    {
        _timeProvider = timeProvider;
        _runtime = runtime;
        _bindingWorkflow = bindingWorkflow;
        _operationGate = operationGate;
    }

    internal async Task<AccountOperationResult> EnrollAsync(
        CodexEnrollmentInput input,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_runtime.HasAccount)
            {
                return AccountOperationResult.ProviderFailure(new QuotaReadFailure(QuotaFailureKind.Unsupported));
            }

            var attempt = await CodexEnrollmentProbe
                .TryPrepareAsync(input, _timeProvider, cancellationToken)
                .ConfigureAwait(false);
            if (attempt.Failure is { } failure)
            {
                return failure;
            }

            var prepared = attempt.Prepared;
            if (prepared is null)
            {
                return AccountOperationResult.ProviderFailure(new QuotaReadFailure(QuotaFailureKind.Malformed));
            }

            return await _bindingWorkflow
                .BindNewAsync(input, prepared.Enrollment, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    internal async Task<AccountOperationResult> RebindAsync(CancellationToken cancellationToken)
    {
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_runtime.Configuration is not { } configuration)
            {
                return AccountOperationResult.ProviderFailure(new QuotaReadFailure(QuotaFailureKind.Unsupported));
            }

            var input = new CodexEnrollmentInput(
                configuration.ExecutablePath,
                configuration.CodexHome,
                configuration.Alias,
                ConsentGranted: true);
            var attempt = await CodexEnrollmentProbe
                .TryPrepareAsync(input, _timeProvider, cancellationToken)
                .ConfigureAwait(false);
            if (attempt.Failure is { } failure)
            {
                return failure;
            }

            var prepared = attempt.Prepared;
            if (prepared is null)
            {
                return AccountOperationResult.ProviderFailure(new QuotaReadFailure(QuotaFailureKind.Malformed));
            }

            return await _bindingWorkflow
                .RebindAsync(configuration, prepared.Enrollment, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            _operationGate.Release();
        }
    }
}
