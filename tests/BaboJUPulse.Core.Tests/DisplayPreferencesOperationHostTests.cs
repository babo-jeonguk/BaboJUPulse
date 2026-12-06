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
        using var fileSystem = new DisplayPreferencesGatedFileSystem(PhysicalDisplayPreferencesFileSystem.Instance)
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
        using var fileSystem = new DisplayPreferencesGatedFileSystem(PhysicalDisplayPreferencesFileSystem.Instance)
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
        using var fileSystem = new DisplayPreferencesGatedFileSystem(PhysicalDisplayPreferencesFileSystem.Instance)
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
        using var fileSystem = new DisplayPreferencesGatedFileSystem(PhysicalDisplayPreferencesFileSystem.Instance)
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
        using var fileSystem = new DisplayPreferencesGatedFileSystem(PhysicalDisplayPreferencesFileSystem.Instance)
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

    private DisplayPreferencesOperationHost CreateHost(DisplayPreferencesGatedFileSystem fileSystem) =>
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

}
