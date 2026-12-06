using BaboJUPulse.Core.Preferences;

namespace BaboJUPulse.Core.Tests;

public sealed class DisplayPreferencesOperationHostTests : IDisposable
{
    private readonly string _directory;
    private readonly string _filePath;

    public DisplayPreferencesOperationHostTests()
    {
        _directory = Path.Combine(
            Path.GetTempPath(),
            "BaboJUPulseDisplayPreferencesOperationTests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _filePath = Path.Combine(_directory, "display-preferences.json");
    }

    [Fact]
    public async Task ConcurrentSavesAreSerializedWithoutOverlappingFilesystemWork()
    {
        using var fileSystem = new GatedFileSystem(PhysicalDisplayPreferencesFileSystem.Instance)
        {
            BlockWrites = true,
        };
        using var host = CreateHost(fileSystem);
        var first = Preferences(Guid.NewGuid());
        var second = Preferences(Guid.NewGuid());

        var firstSave = host.SaveAsync(first, CancellationToken.None);
        await fileSystem.EnteredWrite;
        var secondSave = host.SaveAsync(second, CancellationToken.None);

        Assert.False(secondSave.IsCompleted);
        fileSystem.ReleaseWrite();
        var results = await Task.WhenAll(firstSave, secondSave);
        var loaded = await new DisplayPreferencesStore(_filePath).LoadAsync(CancellationToken.None);

        Assert.All(results, result => Assert.True(result.IsSuccess));
        Assert.Equal(1, fileSystem.MaximumActiveCalls);
        Assert.Equal(2, fileSystem.WriteCount);
        Assert.Equal(second.AccountOrder, loaded.Preferences.AccountOrder);
    }

    [Fact]
    public async Task InitialLoadAndSettingsCommitAreSerialized()
    {
        using var fileSystem = new GatedFileSystem(PhysicalDisplayPreferencesFileSystem.Instance)
        {
            BlockReads = true,
        };
        using var host = CreateHost(fileSystem);

        var load = host.LoadAsync(CancellationToken.None);
        await fileSystem.EnteredRead;
        var save = host.SaveAsync(Preferences(Guid.NewGuid()), CancellationToken.None);
        fileSystem.ReleaseRead();
        var loaded = await load;
        var saved = await save;

        Assert.Equal(DisplayPreferencesLoadStatus.Missing, loaded.Status);
        Assert.True(saved.IsSuccess);
        Assert.Equal(1, fileSystem.MaximumActiveCalls);
        Assert.Equal("read", fileSystem.Operations[0]);
    }

    [Fact]
    public async Task StopIsBoundedRejectsNewAdmissionAndCompletesWhenAdmittedWorkEnds()
    {
        using var fileSystem = new GatedFileSystem(PhysicalDisplayPreferencesFileSystem.Instance)
        {
            BlockDeletes = true,
        };
        var store = new DisplayPreferencesStore(_filePath, fileSystem);
        Assert.True((await store.SaveAsync(Preferences(Guid.NewGuid()), CancellationToken.None)).IsSuccess);
        using var host = new DisplayPreferencesOperationHost(store);
        var reset = Task.Run(() => host.ResetAsync(CancellationToken.None));
        await fileSystem.EnteredDelete;

        var timedOut = await host.StopAsync(TimeSpan.Zero);
        var owner = new StubOwner();
        var ownerRelease = ReleaseOwnerAfterCompletionAsync(host.Completion, owner);

        Assert.True(timedOut);
        Assert.False(host.Completion.IsCompleted);
        Assert.False(owner.IsDisposed);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => host.SaveAsync(Preferences(Guid.NewGuid()), CancellationToken.None));

        fileSystem.ReleaseDelete();
        var result = await reset;
        await host.Completion;
        await ownerRelease;

        Assert.True(result.IsSuccess);
        Assert.True(owner.IsDisposed);
        Assert.False(File.Exists(_filePath));
    }

    [Fact]
    public async Task DisposingWhileASaveIsPendingDoesNotFaultOrReuseDisposedResources()
    {
        using var fileSystem = new GatedFileSystem(PhysicalDisplayPreferencesFileSystem.Instance)
        {
            BlockWrites = true,
        };
        using var host = CreateHost(fileSystem);
        var save = host.SaveAsync(Preferences(Guid.NewGuid()), CancellationToken.None);
        await fileSystem.EnteredWrite;

        host.Dispose();
        fileSystem.ReleaseWrite();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => save);
        await host.Completion;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => host.LoadAsync(CancellationToken.None));
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
    }

    [Fact]
    public async Task StoppingACancelablePendingSaveLeavesThePreviousFile()
    {
        var previous = Preferences(Guid.NewGuid());
        Assert.True((await new DisplayPreferencesStore(_filePath).SaveAsync(previous, CancellationToken.None)).IsSuccess);
        var bytes = await File.ReadAllBytesAsync(_filePath);
        using var fileSystem = new GatedFileSystem(PhysicalDisplayPreferencesFileSystem.Instance)
        {
            BlockWrites = true,
            ObserveCancellation = true,
        };
        using var host = CreateHost(fileSystem);
        var save = host.SaveAsync(Preferences(Guid.NewGuid()), CancellationToken.None);
        await fileSystem.EnteredWrite;

        _ = await host.StopAsync(TimeSpan.Zero);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => save);
        await host.Completion;
        Assert.Equal(bytes, await File.ReadAllBytesAsync(_filePath));
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private DisplayPreferencesOperationHost CreateHost(GatedFileSystem fileSystem) =>
        new(new DisplayPreferencesStore(_filePath, fileSystem));

    private static DisplayPreferences Preferences(Guid accountId) =>
        DisplayPreferences.Default with { AccountOrder = [accountId] };

    private static async Task ReleaseOwnerAfterCompletionAsync(Task completion, StubOwner owner)
    {
        await completion;
        owner.Dispose();
    }

    private sealed class StubOwner : IDisposable
    {
        public bool IsDisposed { get; private set; }

        public void Dispose() => IsDisposed = true;
    }

    private sealed class GatedFileSystem : IDisplayPreferencesFileSystem, IDisposable
    {
        private readonly IDisplayPreferencesFileSystem _inner;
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
        private int _writeCount;
        private int _deleteCount;

        public GatedFileSystem(IDisplayPreferencesFileSystem inner) => _inner = inner;

        public bool BlockReads { get; init; }

        public bool BlockWrites { get; init; }

        public bool BlockDeletes { get; init; }

        public bool ObserveCancellation { get; init; }

        public Task EnteredRead => _enteredRead.Task;

        public Task EnteredWrite => _enteredWrite.Task;

        public Task EnteredDelete => _enteredDelete.Task;

        public int MaximumActiveCalls => Volatile.Read(ref _maximumActiveCalls);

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

        public async Task<DisplayPreferencesFileReadResult> ReadAllTextAsync(
            string path,
            int maximumBytes,
            CancellationToken cancellationToken)
        {
            using var call = BeginCall("read");
            if (BlockReads && !path.EndsWith(".tmp", StringComparison.Ordinal))
            {
                _enteredRead.TrySetResult();
                if (ObserveCancellation)
                {
                    await _releaseRead.Task.WaitAsync(cancellationToken);
                }
                else
                {
                    await _releaseRead.Task;
                }
            }

            return await _inner
                .ReadAllTextAsync(path, maximumBytes, cancellationToken)
                ;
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
                    await _releaseWrite.Task.WaitAsync(cancellationToken);
                }
                else
                {
                    await _releaseWrite.Task;
                }
            }

            await _inner.WriteAllTextAsync(path, text, cancellationToken);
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
            private GatedFileSystem? _owner;

            internal CallScope(GatedFileSystem owner) => _owner = owner;

            public void Dispose()
            {
                var owner = Interlocked.Exchange(ref _owner, null);
                owner?.EndCall();
            }
        }
    }
}
