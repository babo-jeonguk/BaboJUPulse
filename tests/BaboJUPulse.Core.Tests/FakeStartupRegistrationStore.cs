using BaboJUPulse.Core.SharedDomain.Startup;

namespace BaboJUPulse.Core.Tests;

internal sealed class FakeStartupRegistrationStore : IStartupRegistrationStore
{
    private readonly object _gate = new();
    private readonly TaskCompletionSource _enteredRead =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _enteredWrite =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _enteredDelete =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _releaseRead =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _releaseWrite =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _releaseDelete =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _enteredVerificationRead =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _releaseVerificationRead =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _writeCancellationObserved =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _deleteCancellationObserved =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private string? _value;
    private int _activeCalls;
    private int _maximumActiveCalls;
    private int _readCount;
    private int _writeCount;
    private int _deleteCount;

    public bool BlockReads { get; init; }

    public bool BlockWrites { get; init; }

    public bool BlockDeletes { get; init; }

    public bool ObserveCancellation { get; init; }

    public bool BlockVerificationRead { get; init; }

    public bool FailReadsAfterMutation { get; init; }

    public bool CancelAfterWrite { get; init; }

    public bool CancelAfterDelete { get; init; }

    public StartupRegistrationStoreReadStatus? ForcedReadStatus { get; set; }

    public StartupRegistrationFailure? ReadFailure { get; init; }

    public StartupRegistrationFailure? WriteFailure { get; set; }

    public StartupRegistrationFailure? DeleteFailure { get; init; }

    public Task EnteredRead => _enteredRead.Task;

    public Task EnteredWrite => _enteredWrite.Task;

    public Task EnteredDelete => _enteredDelete.Task;

    public Task EnteredVerificationRead => _enteredVerificationRead.Task;

    public Task WriteCancellationObserved => _writeCancellationObserved.Task;

    public Task DeleteCancellationObserved => _deleteCancellationObserved.Task;

    public int MaximumActiveCalls => Volatile.Read(ref _maximumActiveCalls);

    public int ReadCount => Volatile.Read(ref _readCount);

    public int WriteCount => Volatile.Read(ref _writeCount);

    public int DeleteCount => Volatile.Read(ref _deleteCount);

    public string? Value
    {
        get
        {
            lock (_gate)
            {
                return _value;
            }
        }

        set
        {
            lock (_gate)
            {
                _value = value;
            }
        }
    }

    public async Task<StartupRegistrationStoreReadResult> ReadAsync(
        CancellationToken cancellationToken)
    {
        using var call = BeginCall();
        _ = Interlocked.Increment(ref _readCount);
        var isVerificationRead = WriteCount > 0 || DeleteCount > 0;
        if (BlockReads || (BlockVerificationRead && isVerificationRead))
        {
            if (BlockVerificationRead && isVerificationRead)
            {
                _enteredVerificationRead.TrySetResult();
                if (ObserveCancellation)
                {
                    await _releaseVerificationRead.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await _releaseVerificationRead.Task.ConfigureAwait(false);
                }
            }
            else
            {
                _enteredRead.TrySetResult();
                if (ObserveCancellation)
                {
                    await _releaseRead.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await _releaseRead.Task.ConfigureAwait(false);
                }
            }
        }

        if (ForcedReadStatus is { } status)
        {
            return new StartupRegistrationStoreReadResult(status, Value, ReadFailure);
        }

        if (ReadFailure is { } failure)
        {
            return new StartupRegistrationStoreReadResult(
                StartupRegistrationStoreReadStatus.Unavailable,
                Failure: failure);
        }

        if (FailReadsAfterMutation && isVerificationRead)
        {
            return new StartupRegistrationStoreReadResult(
                StartupRegistrationStoreReadStatus.Unavailable,
                Failure: StartupRegistrationFailure.StorageFailure);
        }

        return Value is null
            ? new StartupRegistrationStoreReadResult(StartupRegistrationStoreReadStatus.Missing)
            : new StartupRegistrationStoreReadResult(
                StartupRegistrationStoreReadStatus.Present,
                Value);
    }

    public async Task<StartupRegistrationStoreMutationResult> WriteAsync(
        string commandLine,
        CancellationToken cancellationToken)
    {
        using var call = BeginCall();
        _enteredWrite.TrySetResult();
        if (BlockWrites)
        {
            if (ObserveCancellation)
            {
                await WaitForReleaseAsync(_releaseWrite.Task, _writeCancellationObserved, cancellationToken)
                    .ConfigureAwait(false);
            }
            else
            {
                await _releaseWrite.Task.ConfigureAwait(false);
            }
        }

        if (WriteFailure is { } failure)
        {
            _ = Interlocked.Increment(ref _writeCount);
            return new StartupRegistrationStoreMutationResult(IsSuccess: false, failure);
        }

        Value = commandLine;
        _ = Interlocked.Increment(ref _writeCount);
        if (CancelAfterWrite)
        {
            throw new OperationCanceledException("Injected cancellation after a durable write.");
        }

        return new StartupRegistrationStoreMutationResult(IsSuccess: true);
    }

    public async Task<StartupRegistrationStoreMutationResult> DeleteAsync(
        CancellationToken cancellationToken)
    {
        using var call = BeginCall();
        _enteredDelete.TrySetResult();
        if (BlockDeletes)
        {
            if (ObserveCancellation)
            {
                await WaitForReleaseAsync(_releaseDelete.Task, _deleteCancellationObserved, cancellationToken)
                    .ConfigureAwait(false);
            }
            else
            {
                await _releaseDelete.Task.ConfigureAwait(false);
            }
        }

        if (DeleteFailure is { } failure)
        {
            _ = Interlocked.Increment(ref _deleteCount);
            return new StartupRegistrationStoreMutationResult(IsSuccess: false, failure);
        }

        Value = null;
        _ = Interlocked.Increment(ref _deleteCount);
        if (CancelAfterDelete)
        {
            throw new OperationCanceledException("Injected cancellation after a durable delete.");
        }

        return new StartupRegistrationStoreMutationResult(IsSuccess: true);
    }

    public void ReleaseRead() => _releaseRead.TrySetResult();

    public void ReleaseWrite() => _releaseWrite.TrySetResult();

    public void ReleaseDelete() => _releaseDelete.TrySetResult();

    public void ReleaseVerificationRead() => _releaseVerificationRead.TrySetResult();

    private static async Task WaitForReleaseAsync(
        Task release,
        TaskCompletionSource cancellationObserved,
        CancellationToken cancellationToken)
    {
        try
        {
            await release.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            cancellationObserved.TrySetResult();
            throw;
        }
    }

    private CallScope BeginCall()
    {
        lock (_gate)
        {
            _activeCalls++;
            if (_activeCalls > _maximumActiveCalls)
            {
                _maximumActiveCalls = _activeCalls;
            }
        }

        return new CallScope(this);
    }

    private void EndCall()
    {
        lock (_gate)
        {
            _activeCalls--;
        }
    }

    private sealed class CallScope : IDisposable
    {
        private FakeStartupRegistrationStore? _owner;

        internal CallScope(FakeStartupRegistrationStore owner) => _owner = owner;

        public void Dispose()
        {
            var owner = Interlocked.Exchange(ref _owner, null);
            owner?.EndCall();
        }
    }
}
