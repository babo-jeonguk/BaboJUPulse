namespace BaboJUPulse.Core.Startup;

public enum StartupRegistrationOperation
{
    Enable,
    Disable,
    Repair,
    RemoveStale,
}

/// <summary>
/// The outcome of one explicit startup registration operation. A durable mutation whose
/// final state was observed as expected is <see cref="Succeeded"/>. A mutation that may
/// have been applied but could not be verified is <see cref="VerificationFailed"/>; a
/// cancellation observed before the platform call is <see cref="Canceled"/>.
/// </summary>
public enum StartupRegistrationOperationOutcome
{
    Succeeded,
    AlreadySatisfied,
    Rejected,
    Failed,
    VerificationFailed,
    Canceled,
}

/// <summary>
/// The result of one explicit startup registration operation and the final state that was
/// observed. Callers may present the message and need not inspect raw registry content.
/// </summary>
public sealed record StartupRegistrationOperationResult(
    StartupRegistrationOperation Operation,
    StartupRegistrationOperationOutcome Outcome,
    StartupRegistrationSnapshot ObservedState,
    string Message)
{
    public bool IsSuccess =>
        Outcome is StartupRegistrationOperationOutcome.Succeeded or
            StartupRegistrationOperationOutcome.AlreadySatisfied;
}

/// <summary>
/// Owns and serializes startup registration reads and mutations. One mutation runs at a
/// time, shutdown stops admission and cancels admitted work, and <see cref="Completion"/>
/// tracks the actual end of owned work so the application-lifetime collection owner is not
/// released early. Reads are non-mutating and do not create the Run key or a value.
/// </summary>
public sealed class StartupRegistrationOperationHost : IDisposable
{
    private static readonly StartupRegistrationSnapshot UnknownState = new(
        StartupRegistrationStatus.Unavailable);

    private readonly IStartupRegistrationStore _store;
    private readonly StartupRegistrationCommandResult _currentCommand;
    private readonly SemaphoreSlim _operations = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private readonly object _gate = new();
    private readonly TaskCompletionSource _operationsDrained =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _activeOperations;
    private bool _acceptingOperations = true;
    private bool _disposed;
    private int _resourcesDisposed;

    public StartupRegistrationOperationHost(
        IStartupRegistrationStore store,
        StartupRegistrationCommandResult currentCommand)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(currentCommand);

        _store = store;
        _currentCommand = currentCommand;
    }

    /// <summary>
    /// The token is captured by the caller before disposal and cancelled when shutdown
    /// stops admission. Reading the token after <see cref="Dispose"/> is not supported.
    /// </summary>
    public CancellationToken LifetimeToken => _lifetime.Token;

    /// <summary>
    /// Completes only after every admitted read, enable, disable, repair, or remove has
    /// actually ended. The bounded <see cref="StopAsync"/> result is not this completion.
    /// </summary>
    public Task Completion => _operationsDrained.Task;

    public Task<StartupRegistrationSnapshot> ReadAsync(CancellationToken cancellationToken) =>
        ExecuteAsync(ReadCoreAsync, cancellationToken);

    public Task<StartupRegistrationOperationResult> EnableAsync(
        StartupRegistrationSnapshot expectedState,
        CancellationToken cancellationToken) =>
        ExecuteOperationAsync(
            StartupRegistrationOperation.Enable,
            expectedState,
            cancellationToken);

    public Task<StartupRegistrationOperationResult> DisableAsync(
        StartupRegistrationSnapshot expectedState,
        CancellationToken cancellationToken) =>
        ExecuteOperationAsync(
            StartupRegistrationOperation.Disable,
            expectedState,
            cancellationToken);

    public Task<StartupRegistrationOperationResult> RepairAsync(
        StartupRegistrationSnapshot expectedState,
        CancellationToken cancellationToken) =>
        ExecuteOperationAsync(
            StartupRegistrationOperation.Repair,
            expectedState,
            cancellationToken);

    public Task<StartupRegistrationOperationResult> RemoveStaleAsync(
        StartupRegistrationSnapshot expectedState,
        CancellationToken cancellationToken) =>
        ExecuteOperationAsync(
            StartupRegistrationOperation.RemoveStale,
            expectedState,
            cancellationToken);

    /// <summary>
    /// Stops admission and cancels admitted work. Returns true when admitted operations did
    /// not end within <paramref name="grace"/>; <see cref="Completion"/> still tracks their
    /// actual end so ownership is not released early.
    /// </summary>
    public async Task<bool> StopAsync(TimeSpan grace)
    {
        Task drained;
        lock (_gate)
        {
            _acceptingOperations = false;
            TrySignalOperationsDrainedLocked();
            drained = _operationsDrained.Task;
        }

        if (drained.IsCompleted)
        {
            return false;
        }

        try
        {
            await _lifetime.CancelAsync().ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            // A concurrent Dispose won the drain race and released the lifetime source.
            return false;
        }

        if (drained.IsCompleted || grace <= TimeSpan.Zero)
        {
            return !drained.IsCompleted;
        }

        var completed = await Task
            .WhenAny(drained, Task.Delay(grace))
            .ConfigureAwait(false);
        return completed != drained;
    }

    public void Dispose()
    {
        Task drained;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _acceptingOperations = false;
            TrySignalOperationsDrainedLocked();
            drained = _operationsDrained.Task;
        }

        _lifetime.Cancel();
        if (drained.IsCompleted)
        {
            DisposeResources();
            return;
        }

        _ = drained.ContinueWith(
            static (_, state) =>
            {
                if (state is StartupRegistrationOperationHost owner)
                {
                    owner.DisposeResources();
                }
            },
            this,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private async Task<StartupRegistrationOperationResult> ExecuteOperationAsync(
        StartupRegistrationOperation operation,
        StartupRegistrationSnapshot expectedState,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(expectedState);

        try
        {
            return await ExecuteAsync(
                token => RunOperationAsync(operation, expectedState, token),
                cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return new StartupRegistrationOperationResult(
                operation,
                StartupRegistrationOperationOutcome.Canceled,
                UnknownState,
                StartupRegistrationMessages.CanceledBeforeMutation);
        }
    }

    private async Task<StartupRegistrationOperationResult> RunOperationAsync(
        StartupRegistrationOperation operation,
        StartupRegistrationSnapshot expectedState,
        CancellationToken cancellationToken)
    {
        var before = await ReadCoreAsync(cancellationToken).ConfigureAwait(false);
        if (!MatchesExpected(before, expectedState))
        {
            return new StartupRegistrationOperationResult(
                operation,
                StartupRegistrationOperationOutcome.Rejected,
                before,
                StartupRegistrationMessages.StateChanged);
        }

        var plan = Decide(operation, before);
        if (plan.IsTerminal)
        {
            return new StartupRegistrationOperationResult(
                operation,
                plan.Outcome,
                before,
                plan.Message);
        }

        if (plan.Mutation == MutationKind.Write && _currentCommand.Command is null)
        {
            return new StartupRegistrationOperationResult(
                operation,
                StartupRegistrationOperationOutcome.Failed,
                before,
                StartupRegistrationMessages.DescribeCommandFailure(_currentCommand.Failure));
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
        }
        catch (OperationCanceledException)
        {
            return new StartupRegistrationOperationResult(
                operation,
                StartupRegistrationOperationOutcome.Canceled,
                before,
                StartupRegistrationMessages.CanceledBeforeMutation);
        }

        StartupRegistrationStoreMutationResult mutation;
        try
        {
            mutation = await MutateAsync(plan, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return await ResolveAfterMutationCancellationAsync(operation, before, plan)
                .ConfigureAwait(false);
        }

        var observed = await ReadCoreAsync(CancellationToken.None).ConfigureAwait(false);
        if (!mutation.IsSuccess)
        {
            var outcome = observed.Status == plan.ExpectedStatus
                ? StartupRegistrationOperationOutcome.VerificationFailed
                : StartupRegistrationOperationOutcome.Failed;
            return new StartupRegistrationOperationResult(
                operation,
                outcome,
                observed,
                outcome == StartupRegistrationOperationOutcome.VerificationFailed
                    ? StartupRegistrationMessages.VerificationUnavailable
                    : StartupRegistrationMessages.MutationUnchanged);
        }

        if (observed.Status != plan.ExpectedStatus)
        {
            return new StartupRegistrationOperationResult(
                operation,
                StartupRegistrationOperationOutcome.VerificationFailed,
                observed,
                StartupRegistrationMessages.VerificationUnavailable);
        }

        return new StartupRegistrationOperationResult(
            operation,
            StartupRegistrationOperationOutcome.Succeeded,
            observed,
            SuccessMessage(operation));
    }

    private Task<StartupRegistrationStoreMutationResult> MutateAsync(
        OperationPlan plan,
        CancellationToken cancellationToken)
    {
        if (plan.Mutation == MutationKind.Write)
        {
            if (_currentCommand.Command is not { } command)
            {
                return Task.FromResult(new StartupRegistrationStoreMutationResult(
                    IsSuccess: false,
                    StartupRegistrationFailure.ExecutableUnavailable));
            }

            return _store.WriteAsync(command.CommandLine, cancellationToken);
        }

        return _store.DeleteAsync(cancellationToken);
    }

    private async Task<StartupRegistrationOperationResult> ResolveAfterMutationCancellationAsync(
        StartupRegistrationOperation operation,
        StartupRegistrationSnapshot before,
        OperationPlan plan)
    {
        // Verification is deliberately non-cancelable: a cancellation observed after the
        // platform call may still have left a durable change.
        var observed = await ReadCoreAsync(CancellationToken.None).ConfigureAwait(false);
        if (observed.Status == plan.ExpectedStatus)
        {
            return new StartupRegistrationOperationResult(
                operation,
                StartupRegistrationOperationOutcome.Succeeded,
                observed,
                "The startup registration change was applied before cancellation was observed. Reopen Startup settings to confirm the current state.");
        }

        if (observed.Status == before.Status)
        {
            return new StartupRegistrationOperationResult(
                operation,
                StartupRegistrationOperationOutcome.Canceled,
                observed,
                StartupRegistrationMessages.CanceledBeforeMutation);
        }

        return new StartupRegistrationOperationResult(
            operation,
            StartupRegistrationOperationOutcome.VerificationFailed,
            observed,
            StartupRegistrationMessages.VerificationUnavailable);
    }

    private async Task<StartupRegistrationSnapshot> ReadCoreAsync(CancellationToken cancellationToken)
    {
        StartupRegistrationStoreReadResult read;
        try
        {
            read = await _store.ReadAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (IsExpectedStoreFailure(exception))
        {
            read = new StartupRegistrationStoreReadResult(
                StartupRegistrationStoreReadStatus.Unavailable,
                Failure: MapFailure(exception));
        }

        return Classify(read);
    }

    private StartupRegistrationSnapshot Classify(StartupRegistrationStoreReadResult read) =>
        read.Status switch
        {
            StartupRegistrationStoreReadStatus.Missing => new StartupRegistrationSnapshot(
                StartupRegistrationStatus.Absent),
            StartupRegistrationStoreReadStatus.Malformed => new StartupRegistrationSnapshot(
                StartupRegistrationStatus.Conflicting),
            StartupRegistrationStoreReadStatus.Unavailable => new StartupRegistrationSnapshot(
                StartupRegistrationStatus.Unavailable,
                Failure: read.Failure ?? StartupRegistrationFailure.StorageFailure),
            StartupRegistrationStoreReadStatus.Present => ClassifyPresent(read.Value),
            _ => new StartupRegistrationSnapshot(
                StartupRegistrationStatus.Unavailable,
                Failure: StartupRegistrationFailure.StorageFailure),
        };

    private StartupRegistrationSnapshot ClassifyPresent(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return new StartupRegistrationSnapshot(StartupRegistrationStatus.Conflicting);
        }

        if (_currentCommand.Command is { } command &&
            string.Equals(value, command.CommandLine, StringComparison.Ordinal))
        {
            return new StartupRegistrationSnapshot(StartupRegistrationStatus.Registered, value);
        }

        return StartupRegistrationCommand.TryParseOwned(value, out _)
            ? new StartupRegistrationSnapshot(StartupRegistrationStatus.Stale, value)
            : new StartupRegistrationSnapshot(StartupRegistrationStatus.Conflicting, value);
    }

    private static bool MatchesExpected(
        StartupRegistrationSnapshot observed,
        StartupRegistrationSnapshot expected) =>
        observed.Status == expected.Status &&
        observed.Failure == expected.Failure &&
        string.Equals(observed.ObservedCommand, expected.ObservedCommand, StringComparison.Ordinal);

    private static OperationPlan Decide(
        StartupRegistrationOperation operation,
        StartupRegistrationSnapshot state)
    {
        if (state.Status == StartupRegistrationStatus.Unavailable)
        {
            return OperationPlan.Terminal(
                StartupRegistrationOperationOutcome.Failed,
                StartupRegistrationMessages.DescribeUnavailable(state.Failure));
        }

        return operation switch
        {
            StartupRegistrationOperation.Enable => DecideEnable(state),
            StartupRegistrationOperation.Disable => DecideDisable(state),
            StartupRegistrationOperation.Repair => DecideRepair(state),
            StartupRegistrationOperation.RemoveStale => DecideRemoveStale(state),
            _ => OperationPlan.Terminal(
                StartupRegistrationOperationOutcome.Failed,
                StartupRegistrationMessages.MutationUnchanged),
        };
    }

    private static OperationPlan DecideEnable(StartupRegistrationSnapshot state) =>
        state.Status switch
        {
            StartupRegistrationStatus.Absent => OperationPlan.Write(StartupRegistrationStatus.Registered),
            StartupRegistrationStatus.Registered => OperationPlan.Terminal(
                StartupRegistrationOperationOutcome.AlreadySatisfied,
                "Startup registration is already enabled for the current executable."),
            StartupRegistrationStatus.Stale => OperationPlan.Terminal(
                StartupRegistrationOperationOutcome.Rejected,
                "A startup entry exists for a different BaboJUPulse executable path. Use Repair to replace it with the current executable, or Remove to delete the stale app-owned entry."),
            StartupRegistrationStatus.Conflicting => OperationPlan.Terminal(
                StartupRegistrationOperationOutcome.Rejected,
                StartupRegistrationMessages.ConflictingEntry),
            _ => OperationPlan.Terminal(
                StartupRegistrationOperationOutcome.Failed,
                StartupRegistrationMessages.MutationUnchanged),
        };

    private static OperationPlan DecideDisable(StartupRegistrationSnapshot state) =>
        state.Status switch
        {
            StartupRegistrationStatus.Absent => OperationPlan.Terminal(
                StartupRegistrationOperationOutcome.AlreadySatisfied,
                "Startup registration is already disabled."),
            StartupRegistrationStatus.Registered => OperationPlan.Delete(),
            StartupRegistrationStatus.Stale => OperationPlan.Terminal(
                StartupRegistrationOperationOutcome.Rejected,
                "The startup entry is app-owned but points to a different executable path. Use Remove to delete it; Disable changes only the matching current registration."),
            StartupRegistrationStatus.Conflicting => OperationPlan.Terminal(
                StartupRegistrationOperationOutcome.Rejected,
                StartupRegistrationMessages.ConflictingEntry),
            _ => OperationPlan.Terminal(
                StartupRegistrationOperationOutcome.Failed,
                StartupRegistrationMessages.MutationUnchanged),
        };

    private static OperationPlan DecideRepair(StartupRegistrationSnapshot state) =>
        state.Status switch
        {
            StartupRegistrationStatus.Stale => OperationPlan.Write(StartupRegistrationStatus.Registered),
            StartupRegistrationStatus.Registered => OperationPlan.Terminal(
                StartupRegistrationOperationOutcome.AlreadySatisfied,
                "Startup registration already matches the current executable."),
            StartupRegistrationStatus.Absent => OperationPlan.Terminal(
                StartupRegistrationOperationOutcome.Rejected,
                "There is no startup registration to repair. Use Enable to create one."),
            StartupRegistrationStatus.Conflicting => OperationPlan.Terminal(
                StartupRegistrationOperationOutcome.Rejected,
                StartupRegistrationMessages.ConflictingEntry),
            _ => OperationPlan.Terminal(
                StartupRegistrationOperationOutcome.Failed,
                StartupRegistrationMessages.MutationUnchanged),
        };

    private static OperationPlan DecideRemoveStale(StartupRegistrationSnapshot state) =>
        state.Status switch
        {
            StartupRegistrationStatus.Stale => OperationPlan.Delete(),
            StartupRegistrationStatus.Absent => OperationPlan.Terminal(
                StartupRegistrationOperationOutcome.AlreadySatisfied,
                "There is no stale app-owned startup entry to remove."),
            StartupRegistrationStatus.Registered => OperationPlan.Terminal(
                StartupRegistrationOperationOutcome.Rejected,
                "The startup registration matches the current executable. Use Disable to remove it."),
            StartupRegistrationStatus.Conflicting => OperationPlan.Terminal(
                StartupRegistrationOperationOutcome.Rejected,
                StartupRegistrationMessages.ConflictingEntry),
            _ => OperationPlan.Terminal(
                StartupRegistrationOperationOutcome.Failed,
                StartupRegistrationMessages.MutationUnchanged),
        };

    private static string SuccessMessage(StartupRegistrationOperation operation) => operation switch
    {
        StartupRegistrationOperation.Enable => "Startup registration was added for the current executable.",
        StartupRegistrationOperation.Disable => "Startup registration was removed for the current executable.",
        StartupRegistrationOperation.Repair => "The app-owned startup registration was updated to the current executable path.",
        StartupRegistrationOperation.RemoveStale => "The stale app-owned startup registration was removed.",
        _ => "The startup registration operation completed.",
    };

    private static bool IsExpectedStoreFailure(Exception exception) =>
        exception is IOException or
            UnauthorizedAccessException or
            System.Security.SecurityException or
            PlatformNotSupportedException or
            InvalidOperationException or
            NotSupportedException;

    private static StartupRegistrationFailure MapFailure(Exception exception) => exception switch
    {
        UnauthorizedAccessException or System.Security.SecurityException =>
            StartupRegistrationFailure.AccessDenied,
        PlatformNotSupportedException => StartupRegistrationFailure.UnsupportedPlatform,
        _ => StartupRegistrationFailure.StorageFailure,
    };

    private async Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken)
    {
        using var scope = BeginOperation(cancellationToken);
        await _operations.WaitAsync(scope.Token).ConfigureAwait(false);
        try
        {
            return await operation(scope.Token).ConfigureAwait(false);
        }
        finally
        {
            _operations.Release();
        }
    }

    private OperationScope BeginOperation(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_disposed || !_acceptingOperations)
            {
                throw new OperationCanceledException("Startup registration operations have stopped.");
            }

            var linked = CancellationTokenSource.CreateLinkedTokenSource(
                _lifetime.Token,
                cancellationToken);
            _activeOperations++;
            return new OperationScope(this, linked);
        }
    }

    private void EndOperation()
    {
        lock (_gate)
        {
            _activeOperations--;
            TrySignalOperationsDrainedLocked();
        }
    }

    private void TrySignalOperationsDrainedLocked()
    {
        if (!_acceptingOperations && _activeOperations == 0)
        {
            _operationsDrained.TrySetResult();
        }
    }

    private void DisposeResources()
    {
        if (Interlocked.Exchange(ref _resourcesDisposed, 1) != 0)
        {
            return;
        }

        _operations.Dispose();
        _lifetime.Dispose();
    }

    private enum MutationKind
    {
        None,
        Write,
        Delete,
    }

    private sealed record OperationPlan(
        bool IsTerminal,
        StartupRegistrationOperationOutcome Outcome,
        string Message,
        MutationKind Mutation,
        StartupRegistrationStatus ExpectedStatus)
    {
        internal static OperationPlan Terminal(
            StartupRegistrationOperationOutcome outcome,
            string message) =>
            new(
                IsTerminal: true,
                outcome,
                message,
                MutationKind.None,
                StartupRegistrationStatus.Unavailable);

        internal static OperationPlan Write(StartupRegistrationStatus expectedStatus) =>
            new(
                IsTerminal: false,
                StartupRegistrationOperationOutcome.VerificationFailed,
                string.Empty,
                MutationKind.Write,
                expectedStatus);

        internal static OperationPlan Delete() =>
            new(
                IsTerminal: false,
                StartupRegistrationOperationOutcome.VerificationFailed,
                string.Empty,
                MutationKind.Delete,
                StartupRegistrationStatus.Absent);
    }

    private sealed class OperationScope : IDisposable
    {
        private readonly CancellationTokenSource _linked;
        private StartupRegistrationOperationHost? _owner;

        internal OperationScope(
            StartupRegistrationOperationHost owner,
            CancellationTokenSource linked)
        {
            _owner = owner;
            _linked = linked;
        }

        internal CancellationToken Token => _linked.Token;

        public void Dispose()
        {
            var owner = Interlocked.Exchange(ref _owner, null);
            owner?.EndOperation();
            _linked.Dispose();
        }
    }
}
