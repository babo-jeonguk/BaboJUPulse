using BaboJUPulse.Core.Preferences;

namespace BaboJUPulse.Core.Tests;

public sealed class DisplayPreferencesStoreFailureTests : IDisposable
{
    private readonly string _directory;
    private readonly string _filePath;

    public DisplayPreferencesStoreFailureTests()
    {
        _directory = Path.Combine(
            Path.GetTempPath(),
            "BaboJUPulseDisplayPreferencesFailureTests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _filePath = Path.Combine(_directory, "display-preferences.json");
    }

    [Fact]
    public async Task DirectoryPreparationFailureIsATypedStorageFailureAndPreservesThePreviousFile()
    {
        var original = DisplayPreferences.Default with { AccountOrder = [Guid.NewGuid()] };
        var store = new DisplayPreferencesStore(_filePath);
        Assert.True((await store.SaveAsync(original, CancellationToken.None)).IsSuccess);
        var bytes = await File.ReadAllBytesAsync(_filePath);
        var failing = new DisplayPreferencesStore(
            _filePath,
            new PreparationFailingFileSystem(PhysicalDisplayPreferencesFileSystem.Instance));

        var result = await failing.SaveAsync(DisplayPreferences.Default, CancellationToken.None);

        Assert.Equal(DisplayPreferencesStoreOutcome.StorageFailure, result.Outcome);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(_filePath));
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
    }

    [Fact]
    public async Task ResetWhenThePreferencePathIsNotADeletableFileIsATypedFailure()
    {
        Directory.CreateDirectory(_filePath);
        var store = new DisplayPreferencesStore(_filePath);

        var result = await store.ResetAsync(CancellationToken.None);

        Assert.Equal(DisplayPreferencesStoreOutcome.StorageFailure, result.Outcome);
        Assert.True(Directory.Exists(_filePath));
    }

    [Fact]
    public async Task ResetWithoutAPreferenceFileIsASuccessfulNoOp()
    {
        var store = new DisplayPreferencesStore(_filePath);

        var result = await store.ResetAsync(CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.False(File.Exists(_filePath));
    }

    [Fact]
    public async Task ResetAccessFailureIsATypedStorageFailureAndPreservesThePreviousFile()
    {
        var original = DisplayPreferences.Default with { AccountOrder = [Guid.NewGuid()] };
        var store = new DisplayPreferencesStore(_filePath);
        Assert.True((await store.SaveAsync(original, CancellationToken.None)).IsSuccess);
        var bytes = await File.ReadAllBytesAsync(_filePath);
        var failing = new DisplayPreferencesStore(
            _filePath,
            new DeleteAccessFailingFileSystem(PhysicalDisplayPreferencesFileSystem.Instance));

        var result = await failing.ResetAsync(CancellationToken.None);

        Assert.Equal(DisplayPreferencesStoreOutcome.StorageFailure, result.Outcome);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(_filePath));
    }

    [Fact]
    public async Task ResetIoFailureIsATypedStorageFailureAndPreservesThePreviousFile()
    {
        var original = DisplayPreferences.Default with { AccountOrder = [Guid.NewGuid()] };
        var store = new DisplayPreferencesStore(_filePath);
        Assert.True((await store.SaveAsync(original, CancellationToken.None)).IsSuccess);
        var bytes = await File.ReadAllBytesAsync(_filePath);
        var failing = new DisplayPreferencesStore(
            _filePath,
            new DeleteIoFailingFileSystem(PhysicalDisplayPreferencesFileSystem.Instance));

        var result = await failing.ResetAsync(CancellationToken.None);

        Assert.Equal(DisplayPreferencesStoreOutcome.StorageFailure, result.Outcome);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(_filePath));
    }

    [Fact]
    public async Task ResetThatCompletesBeforeCancellationIsReportedAsDurableSuccess()
    {
        var original = DisplayPreferences.Default with { AccountOrder = [Guid.NewGuid()] };
        var store = new DisplayPreferencesStore(_filePath);
        Assert.True((await store.SaveAsync(original, CancellationToken.None)).IsSuccess);
        using var cancellation = new CancellationTokenSource();
        var completing = new DisplayPreferencesStore(
            _filePath,
            new DeleteCompletingFileSystem(
                PhysicalDisplayPreferencesFileSystem.Instance,
                cancellation));

        var result = await completing.ResetAsync(cancellation.Token);

        Assert.True(result.IsSuccess);
        Assert.False(File.Exists(_filePath));
    }

    [Fact]
    public async Task CancellationObservedAfterReadBackBeforeReplaceLeavesThePreviousFile()
    {
        var original = DisplayPreferences.Default with { AccountOrder = [Guid.NewGuid()] };
        var store = new DisplayPreferencesStore(_filePath);
        Assert.True((await store.SaveAsync(original, CancellationToken.None)).IsSuccess);
        var bytes = await File.ReadAllBytesAsync(_filePath);
        using var cancellation = new CancellationTokenSource();
        var canceling = new DisplayPreferencesStore(
            _filePath,
            new ReadBackCancelingFileSystem(
                PhysicalDisplayPreferencesFileSystem.Instance,
                cancellation));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => canceling.SaveAsync(DisplayPreferences.Default, cancellation.Token));

        Assert.Equal(bytes, await File.ReadAllBytesAsync(_filePath));
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
    }

    [Fact]
    public async Task CancellationObservedAfterDurableReplaceIsReportedAsSuccess()
    {
        var original = DisplayPreferences.Default with { AccountOrder = [Guid.NewGuid()] };
        var updated = DisplayPreferences.Default with { AccountOrder = [Guid.NewGuid()] };
        var store = new DisplayPreferencesStore(_filePath);
        Assert.True((await store.SaveAsync(original, CancellationToken.None)).IsSuccess);
        using var cancellation = new CancellationTokenSource();
        var canceling = new DisplayPreferencesStore(
            _filePath,
            new ReplaceCompletingFileSystem(
                PhysicalDisplayPreferencesFileSystem.Instance,
                cancellation));

        var result = await canceling.SaveAsync(updated, cancellation.Token);
        var loaded = await new DisplayPreferencesStore(_filePath).LoadAsync(CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(cancellation.IsCancellationRequested);
        Assert.Equal(DisplayPreferencesLoadStatus.Valid, loaded.Status);
        Assert.Equal(updated.AccountOrder, loaded.Preferences.AccountOrder);
    }

    [Fact]
    public async Task PreferenceWriteAndResetLeaveUnrelatedAccountDataUnchanged()
    {
        var accountPath = Path.Combine(_directory, "accounts.json");
        const string accountJson = """{"version":3,"accounts":[]}""";
        await File.WriteAllTextAsync(accountPath, accountJson);
        var store = new DisplayPreferencesStore(_filePath);

        Assert.True((await store.SaveAsync(DisplayPreferences.Default, CancellationToken.None)).IsSuccess);
        Assert.True((await store.ResetAsync(CancellationToken.None)).IsSuccess);

        Assert.Equal(accountJson, await File.ReadAllTextAsync(accountPath));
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

    private class DelegatingFileSystem : IDisplayPreferencesFileSystem
    {
        private readonly IDisplayPreferencesFileSystem _inner;

        protected DelegatingFileSystem(IDisplayPreferencesFileSystem inner) => _inner = inner;

        public virtual Task<DisplayPreferencesFileReadResult> ReadAllTextAsync(
            string path,
            int maximumBytes,
            CancellationToken cancellationToken) =>
            _inner.ReadAllTextAsync(path, maximumBytes, cancellationToken);

        public virtual Task WriteAllTextAsync(
            string path,
            string text,
            CancellationToken cancellationToken) =>
            _inner.WriteAllTextAsync(path, text, cancellationToken);

        public virtual void MoveReplace(string sourcePath, string destinationPath) =>
            _inner.MoveReplace(sourcePath, destinationPath);

        public virtual void Delete(string path) => _inner.Delete(path);

        public virtual void CreateDirectory(string path) => _inner.CreateDirectory(path);
    }

    private sealed class PreparationFailingFileSystem : DelegatingFileSystem
    {
        public PreparationFailingFileSystem(IDisplayPreferencesFileSystem inner)
            : base(inner)
        {
        }

        public override void CreateDirectory(string path) =>
            throw new IOException("Injected display preference directory preparation failure.");
    }

    private sealed class DeleteAccessFailingFileSystem : DelegatingFileSystem
    {
        public DeleteAccessFailingFileSystem(IDisplayPreferencesFileSystem inner)
            : base(inner)
        {
        }

        public override void Delete(string path) =>
            throw new UnauthorizedAccessException("Injected display preference reset access failure.");
    }

    private sealed class DeleteIoFailingFileSystem : DelegatingFileSystem
    {
        public DeleteIoFailingFileSystem(IDisplayPreferencesFileSystem inner)
            : base(inner)
        {
        }

        public override void Delete(string path) =>
            throw new IOException("Injected display preference reset I/O failure.");
    }

    private sealed class DeleteCompletingFileSystem : DelegatingFileSystem
    {
        private readonly CancellationTokenSource _cancellation;

        public DeleteCompletingFileSystem(
            IDisplayPreferencesFileSystem inner,
            CancellationTokenSource cancellation)
            : base(inner) =>
            _cancellation = cancellation;

        public override void Delete(string path)
        {
            base.Delete(path);
            _cancellation.Cancel();
        }
    }

    private sealed class ReadBackCancelingFileSystem : DelegatingFileSystem
    {
        private readonly CancellationTokenSource _cancellation;

        public ReadBackCancelingFileSystem(
            IDisplayPreferencesFileSystem inner,
            CancellationTokenSource cancellation)
            : base(inner) =>
            _cancellation = cancellation;

        public override async Task<DisplayPreferencesFileReadResult> ReadAllTextAsync(
            string path,
            int maximumBytes,
            CancellationToken cancellationToken)
        {
            var result = await base
                .ReadAllTextAsync(path, maximumBytes, cancellationToken)
                .ConfigureAwait(false);
            if (path.EndsWith(".tmp", StringComparison.Ordinal))
            {
                await _cancellation.CancelAsync().ConfigureAwait(false);
            }

            return result;
        }
    }

    private sealed class ReplaceCompletingFileSystem : DelegatingFileSystem
    {
        private readonly CancellationTokenSource _cancellation;

        public ReplaceCompletingFileSystem(
            IDisplayPreferencesFileSystem inner,
            CancellationTokenSource cancellation)
            : base(inner) =>
            _cancellation = cancellation;

        public override void MoveReplace(string sourcePath, string destinationPath)
        {
            base.MoveReplace(sourcePath, destinationPath);
            _cancellation.Cancel();
        }
    }
}
