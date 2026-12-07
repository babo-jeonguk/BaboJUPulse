namespace BaboJUPulse.Core.Startup;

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

    public Task<StartupRegistrationOperationResult> EnableAsync(CancellationToken cancellationToken) =>
        ExecuteOperationAsync(
            StartupRegistrationOperation.Enable,
            () => _operations.EnableAsync(cancellationToken));

    public Task<StartupRegistrationOperationResult> DisableAsync(CancellationToken cancellationToken) =>
        ExecuteOperationAsync(
            StartupRegistrationOperation.Disable,
            () => _operations.DisableAsync(cancellationToken));

    public Task<StartupRegistrationOperationResult> RepairAsync(CancellationToken cancellationToken) =>
        ExecuteOperationAsync(
            StartupRegistrationOperation.Repair,
            () => _operations.RepairAsync(cancellationToken));

    public Task<StartupRegistrationOperationResult> RemoveStaleAsync(CancellationToken cancellationToken) =>
        ExecuteOperationAsync(
            StartupRegistrationOperation.RemoveStale,
            () => _operations.RemoveStaleAsync(cancellationToken));

    public void Stop()
    {
        lock (_gate)
        {
            _accepting = false;
        }
    }

    private async Task<StartupRegistrationOperationResult> ExecuteOperationAsync(
        StartupRegistrationOperation operation,
        Func<Task<StartupRegistrationOperationResult>> execute)
    {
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
