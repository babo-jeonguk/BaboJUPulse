using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

namespace BaboJUPulse.Core.Tests;

internal sealed class DisplayPreferencesGatedFileSystem : IPreferenceFileSystem, IDisposable
{
    private readonly IPreferenceFileSystem _inner;
    private readonly object _gate = new();
    private readonly List<string> _operations = [];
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
    private readonly ManualResetEventSlim _releaseDelete = new(initialState: false);
    private int _activeCalls;
    private int _maximumActiveCalls;
    private int _mainReadCount;
    private int _writeCount;
    private int _deleteCount;

    public DisplayPreferencesGatedFileSystem(IPreferenceFileSystem inner) => _inner = inner;

    public bool BlockReads { get; init; }

    public bool BlockWrites { get; init; }

    public bool BlockDeletes { get; init; }

    public bool ObserveCancellation { get; init; }

    public bool FailReads { get; set; }

    public bool FailWrites { get; init; }

    public Task EnteredRead => _enteredRead.Task;

    public Task EnteredWrite => _enteredWrite.Task;

    public Task EnteredDelete => _enteredDelete.Task;

    public int MaximumActiveCalls => Volatile.Read(ref _maximumActiveCalls);

    public int MainReadCount => Volatile.Read(ref _mainReadCount);

    public int WriteCount => Volatile.Read(ref _writeCount);

    public int DeleteCount => Volatile.Read(ref _deleteCount);

    public IReadOnlyList<string> Operations
    {
        get
        {
            lock (_gate)
            {
                return [.. _operations];
            }
        }
    }

    public async Task<PreferenceFileReadResult> ReadAllTextAsync(
        string path,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        using var call = BeginCall("read");
        if (!path.EndsWith(".tmp", StringComparison.Ordinal))
        {
            _ = Interlocked.Increment(ref _mainReadCount);
            if (BlockReads)
            {
                _enteredRead.TrySetResult();
                if (ObserveCancellation)
                {
                    await _releaseRead.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    // An early release must not let the read end on the context of its caller.
                    await _releaseRead.Task.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
                }
            }
        }

        if (FailReads)
        {
            throw new IOException("Injected display preference read failure.");
        }

        return await _inner
            .ReadAllTextAsync(path, maximumBytes, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task WriteAllTextAsync(
        string path,
        string text,
        CancellationToken cancellationToken)
    {
        using var call = BeginCall("write");
        _enteredWrite.TrySetResult();
        if (BlockWrites)
        {
            if (ObserveCancellation)
            {
                await _releaseWrite.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await _releaseWrite.Task.ConfigureAwait(false);
            }
        }

        if (FailWrites)
        {
            throw new IOException("Injected display preference write failure.");
        }

        await _inner.WriteAllTextAsync(path, text, cancellationToken).ConfigureAwait(false);
        _ = Interlocked.Increment(ref _writeCount);
    }

    public void MoveReplace(string sourcePath, string destinationPath)
    {
        using var call = BeginCall("replace");
        _inner.MoveReplace(sourcePath, destinationPath);
    }

    public void Delete(string path)
    {
        using var call = BeginCall("delete");
        _enteredDelete.TrySetResult();
        if (BlockDeletes)
        {
            _releaseDelete.Wait();
        }

        _inner.Delete(path);
        _ = Interlocked.Increment(ref _deleteCount);
    }

    public void CreateDirectory(string path) => _inner.CreateDirectory(path);

    public void ReleaseRead() => _releaseRead.TrySetResult();

    public void ReleaseWrite() => _releaseWrite.TrySetResult();

    public void ReleaseDelete() => _releaseDelete.Set();

    public void Dispose() => _releaseDelete.Dispose();

    private CallScope BeginCall(string name)
    {
        lock (_gate)
        {
            _operations.Add(name);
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
        private DisplayPreferencesGatedFileSystem? _owner;

        internal CallScope(DisplayPreferencesGatedFileSystem owner) => _owner = owner;

        public void Dispose()
        {
            var owner = Interlocked.Exchange(ref _owner, null);
            owner?.EndCall();
        }
    }
}
