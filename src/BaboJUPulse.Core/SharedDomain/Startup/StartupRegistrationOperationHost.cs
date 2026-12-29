using BaboJUPulse.Core.SharedDomain.SharedInputs.SharedOperations;

namespace BaboJUPulse.Core.SharedDomain.Startup;

public enum StartupRegistrationOperation
{
    Enable,
    Disable,
    Repair,
    RemoveStale,
}

/// <summary>
/// After <see cref="VerificationFailed"/> or <see cref="Canceled"/>, the change may still have been
/// applied.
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

public sealed class StartupRegistrationOperationHost : IDisposable
{
    private static readonly StartupRegistrationSnapshot UnknownState = new(
        StartupRegistrationStatus.Unavailable);

    private readonly IStartupRegistrationStore _store;
    private readonly StartupRegistrationCommandResult _currentCommand;
    private readonly SerializedOperationEngine _engine = new();

    public StartupRegistrationOperationHost(
        IStartupRegistrationStore store,
        StartupRegistrationCommandResult currentCommand)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(currentCommand);

        _store = store;
        _currentCommand = currentCommand;
    }

    /// <summary>Read this before <see cref="Dispose"/>. A later read is not supported.</summary>
    public CancellationToken LifetimeToken => _engine.LifetimeToken;

    /// <summary>
    /// Completes after a stop, once all admitted work has ended. A timeout of <see cref="StopAsync"/>
    /// does not complete it.
    /// </summary>
    public Task Completion => _engine.Completion;

    public Task<StartupRegistrationSnapshot> ReadAsync(CancellationToken cancellationToken) =>
        _engine.ExecuteAsync(ReadCoreAsync, cancellationToken);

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

    /// <summary>Returns true when admitted work still runs after <paramref name="grace"/>.</summary>
    public Task<bool> StopAsync(TimeSpan grace) => _engine.StopAsync(grace);

    public void Dispose() => _engine.Dispose();

    private async Task<StartupRegistrationOperationResult> ExecuteOperationAsync(
        StartupRegistrationOperation operation,
        StartupRegistrationSnapshot expectedState,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(expectedState);

        try
        {
            return await _engine.ExecuteAsync(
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
        // Not cancelable: a cancellation after the platform call may still have left a durable change.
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
}
