namespace BaboJUPulse.Core.SharedDomain.Startup;

/// <summary>
/// Admits one startup settings surface at a time and decides whether a result may still be
/// presented. A read or mutation that finishes after teardown is returned as canceled so a
/// closing UI is not published. Mutations are still owned and serialized by the operation
/// host; this boundary adds settings admission and late-publication suppression.
/// </summary>
public sealed class StartupRegistrationSession
{
    private readonly StartupRegistrationOperationHost _operations;
    private readonly object _gate = new();
    private int _settingsActive;
    private bool _accepting = true;

    public StartupRegistrationSession(StartupRegistrationOperationHost operations)
    {
        ArgumentNullException.ThrowIfNull(operations);
        _operations = operations;
    }

    public bool IsAccepting
    {
        get
        {
            lock (_gate)
            {
                return _accepting;
            }
        }
    }

    public bool TryBeginSettings()
    {
        lock (_gate)
        {
            if (!_accepting || _settingsActive != 0)
            {
                return false;
            }

            _settingsActive = 1;
            return true;
        }
    }

    public void EndSettings()
    {
        lock (_gate)
        {
            _settingsActive = 0;
        }
    }

    public async Task<StartupRegistrationSnapshot> ReadAsync(CancellationToken cancellationToken)
    {
        EnsureAccepting();
        var state = await _operations.ReadAsync(cancellationToken).ConfigureAwait(false);
        EnsureAccepting();
        return state;
    }

    public Task<StartupRegistrationOperationResult> EnableAsync(
        StartupRegistrationSnapshot expectedState,
        CancellationToken cancellationToken) =>
        ExecuteOperationAsync(
            StartupRegistrationOperation.Enable,
            expectedState,
            () => _operations.EnableAsync(expectedState, cancellationToken));

    public Task<StartupRegistrationOperationResult> DisableAsync(
        StartupRegistrationSnapshot expectedState,
        CancellationToken cancellationToken) =>
        ExecuteOperationAsync(
            StartupRegistrationOperation.Disable,
            expectedState,
            () => _operations.DisableAsync(expectedState, cancellationToken));

    public Task<StartupRegistrationOperationResult> RepairAsync(
        StartupRegistrationSnapshot expectedState,
        CancellationToken cancellationToken) =>
        ExecuteOperationAsync(
            StartupRegistrationOperation.Repair,
            expectedState,
            () => _operations.RepairAsync(expectedState, cancellationToken));

    public Task<StartupRegistrationOperationResult> RemoveStaleAsync(
        StartupRegistrationSnapshot expectedState,
        CancellationToken cancellationToken) =>
        ExecuteOperationAsync(
            StartupRegistrationOperation.RemoveStale,
            expectedState,
            () => _operations.RemoveStaleAsync(expectedState, cancellationToken));

    public void Stop()
    {
        lock (_gate)
        {
            _accepting = false;
        }
    }

    private async Task<StartupRegistrationOperationResult> ExecuteOperationAsync(
        StartupRegistrationOperation operation,
        StartupRegistrationSnapshot expectedState,
        Func<Task<StartupRegistrationOperationResult>> execute)
    {
        ArgumentNullException.ThrowIfNull(expectedState);
        EnsureAccepting();
        var result = await execute().ConfigureAwait(false);
        if (!IsAccepting)
        {
            return result with
            {
                Outcome = StartupRegistrationOperationOutcome.Canceled,
                Message = "The startup settings surface closed before the result could be shown.",
            };
        }

        return result;
    }

    private void EnsureAccepting()
    {
        if (!IsAccepting)
        {
            throw new OperationCanceledException("Startup registration settings have stopped.");
        }
    }
}
