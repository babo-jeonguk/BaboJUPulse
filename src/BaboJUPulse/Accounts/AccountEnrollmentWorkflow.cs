using System.Security.Cryptography;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Infrastructure;

namespace BaboJUPulse.Accounts;

/// <summary>
/// Implements explicit enrollment and rebind. It performs the provider read before any
/// new binding is written, writes the new credential before swapping the configuration
/// reference, and activates the new account generation only after persistence succeeds.
/// </summary>
internal sealed class AccountEnrollmentWorkflow
{
    private readonly LocalAccountStore _store;
    private readonly TimeProvider _timeProvider;
    private readonly AccountRuntime _runtime;
    private readonly SemaphoreSlim _operationGate;

    internal AccountEnrollmentWorkflow(
        LocalAccountStore store,
        TimeProvider timeProvider,
        AccountRuntime runtime,
        SemaphoreSlim operationGate)
    {
        _store = store;
        _timeProvider = timeProvider;
        _runtime = runtime;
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
                .TryPrepareAsync(input.ExecutablePath, input.CodexHome, _timeProvider, cancellationToken)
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

            return await AccountBinder.BindNewAsync(
                _store,
                input,
                prepared,
                _timeProvider,
                _runtime,
                cancellationToken).ConfigureAwait(false);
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

            var attempt = await CodexEnrollmentProbe
                .TryPrepareAsync(configuration.ExecutablePath, configuration.CodexHome, _timeProvider, cancellationToken)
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

            return await AccountBinder.RebindAsync(
                _store,
                configuration,
                prepared,
                _timeProvider,
                _runtime,
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _operationGate.Release();
        }
    }
}
