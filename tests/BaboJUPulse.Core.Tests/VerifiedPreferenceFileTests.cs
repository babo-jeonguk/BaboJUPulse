using System.Security;
using System.Text;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

namespace BaboJUPulse.Core.Tests;

public sealed class VerifiedPreferenceFileTests : IDisposable
{
    private const string Previous = "valid previous";
    private const string Replacement = "valid replacement";
    private const string Neighbor = "neighbor";

    private readonly string _directory;
    private readonly string _filePath;
    private readonly string[] _neighborPaths;

    public VerifiedPreferenceFileTests()
    {
        _directory = Path.Combine(
            Path.GetTempPath(),
            "BaboJUPulseVerifiedPreferenceFileTests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _filePath = Path.Combine(_directory, "sample-preferences.json");
        _neighborPaths =
        [
            Path.Combine(_directory, "accounts.json"),
            Path.Combine(_directory, "other-preferences.json"),
            Path.Combine(_directory, "other-preferences.json.tmp"),
        ];
        File.WriteAllText(_filePath, Previous);
        foreach (var path in _neighborPaths)
        {
            File.WriteAllText(path, Neighbor);
        }
    }

    [Fact]
    public async Task ReplaceStagesBesideTheDocumentAndCommitsTheVerifiedText()
    {
        var fileSystem = new ScriptedPreferenceFileSystem();

        Assert.True(await ReplaceAsync(fileSystem));

        Assert.Equal(Replacement, await File.ReadAllTextAsync(_filePath));
        var staged = Assert.Single(fileSystem.Written);
        Assert.NotEqual(_filePath, staged);
        Assert.Equal(_directory, Path.GetDirectoryName(staged));
        Assert.Equal((staged, VerifiedPreferenceFile.MaximumFileBytes), Assert.Single(fileSystem.Reads));
        Assert.Empty(fileSystem.Deleted);
        AssertOnlyNeighborsBesideTheDocument();
    }

    [Fact]
    public async Task ReplaceAcceptsAnyReadBackTheStoreCanLoad()
    {
        var fileSystem = new ScriptedPreferenceFileSystem
        {
            AfterRead = static _ => new PreferenceFileReadResult(PreferenceFileReadStatus.Success, "valid but different"),
        };

        Assert.True(await ReplaceAsync(fileSystem));
        Assert.Equal(Replacement, await File.ReadAllTextAsync(_filePath));
    }

    [Fact]
    public async Task TextTheStoreCannotLoadIsNeverWritten()
    {
        var fileSystem = new ScriptedPreferenceFileSystem();

        Assert.False(await Open(fileSystem).TryReplaceAsync(static () => "broken", CancellationToken.None));

        Assert.Empty(fileSystem.Written);
        AssertPreviousDocumentKept();
    }

    [Fact]
    public async Task AnUnusableReadBackKeepsThePreviousDocument()
    {
        PreferenceFileReadResult[] unusable =
        [
            PreferenceFileReadResult.Missing,
            PreferenceFileReadResult.Failed,
            new(PreferenceFileReadStatus.TooLarge, string.Empty),
            new(PreferenceFileReadStatus.Success, "broken"),
        ];

        foreach (var readBack in unusable)
        {
            using var cancellation = new CancellationTokenSource();
            var fileSystem = new ScriptedPreferenceFileSystem
            {
                AfterRead = _ =>
                {
                    // The rejected read-back wins over a cancellation seen at the same point.
                    cancellation.Cancel();
                    return readBack;
                },
            };

            Assert.False(await ReplaceAsync(fileSystem, cancellation.Token));
            AssertPreviousDocumentKept();
        }
    }

    [Theory]
    [InlineData("write")]
    [InlineData("read")]
    [InlineData("replace")]
    public async Task AnExpectedStorageFailureKeepsThePreviousDocument(string stage)
    {
        foreach (var failure in ExpectedFailures())
        {
            Assert.False(await ReplaceAsync(FailAt(stage, failure)));
            AssertPreviousDocumentKept();
        }
    }

    [Fact]
    public async Task AFailedDirectoryPreparationProducesNoTextAndDeletesNothing()
    {
        var fileSystem = FailAt("prepare", new IOException("Injected failure."));
        var serialized = false;

        Assert.False(await Open(fileSystem).TryReplaceAsync(
            () =>
            {
                serialized = true;
                return Replacement;
            },
            CancellationToken.None));

        Assert.False(serialized);
        Assert.Empty(fileSystem.Deleted);
        AssertPreviousDocumentKept();
    }

    [Fact]
    public async Task AnUnexpectedFailureEscapesAndKeepsThePreviousDocument()
    {
        var failure = new InvalidOperationException("Injected failure.");

        foreach (var stage in new[] { "prepare", "write", "read", "replace" })
        {
            Assert.Same(
                failure,
                await Assert.ThrowsAsync<InvalidOperationException>(() => ReplaceAsync(FailAt(stage, failure))));
            AssertPreviousDocumentKept();
        }

        Assert.Same(
            failure,
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => Open().TryReplaceAsync(() => throw failure, CancellationToken.None)));
        AssertPreviousDocumentKept();
    }

    [Fact]
    public async Task AFailedCleanupDoesNotReplaceTheOriginalOutcome()
    {
        var fileSystem = new ScriptedPreferenceFileSystem
        {
            AfterRead = static _ => PreferenceFileReadResult.Failed,
            BeforeDelete = static () => throw new IOException("Injected cleanup failure."),
        };

        Assert.False(await ReplaceAsync(fileSystem));

        Assert.Equal(Previous, await File.ReadAllTextAsync(_filePath));
        Assert.Equal(fileSystem.Written, fileSystem.Deleted);
    }

    [Theory]
    [InlineData("before")]
    [InlineData("write")]
    [InlineData("read")]
    public async Task CancellationBeforeTheReplaceKeepsThePreviousDocument(string stage)
    {
        using var cancellation = new CancellationTokenSource();
        if (stage == "before")
        {
            await cancellation.CancelAsync();
        }

        var fileSystem = new ScriptedPreferenceFileSystem
        {
            AfterWrite = () => CancelAt("write"),
            AfterRead = result =>
            {
                CancelAt("read");
                return result;
            },
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ReplaceAsync(fileSystem, cancellation.Token));

        Assert.Equal(stage == "read" ? 1 : 0, fileSystem.Reads.Count);
        AssertPreviousDocumentKept();

        void CancelAt(string current)
        {
            if (current == stage)
            {
                cancellation.Cancel();
            }
        }
    }

    [Fact]
    public async Task CancellationAfterTheReplaceStillReportsSuccess()
    {
        using var cancellation = new CancellationTokenSource();
        var fileSystem = new ScriptedPreferenceFileSystem { AfterReplace = cancellation.Cancel };

        Assert.True(await ReplaceAsync(fileSystem, cancellation.Token));
        Assert.True(cancellation.IsCancellationRequested);
        Assert.Equal(Replacement, await File.ReadAllTextAsync(_filePath));
    }

    [Fact]
    public void ResetDeletesOnlyTheDocumentAndAcceptsAnAbsentOne()
    {
        var file = Open();

        Assert.True(file.TryReset(CancellationToken.None));
        Assert.False(File.Exists(_filePath));
        AssertOnlyNeighborsBesideTheDocument();
        Assert.True(file.TryReset(CancellationToken.None));
    }

    [Fact]
    public void ResetReportsATargetThatCannotBeDeleted()
    {
        foreach (var failure in ExpectedFailures())
        {
            Assert.False(Open(FailAt("delete", failure)).TryReset(CancellationToken.None));
            AssertPreviousDocumentKept();
        }

        File.Delete(_filePath);
        Directory.CreateDirectory(_filePath);
        Assert.False(Open().TryReset(CancellationToken.None));
        Assert.True(Directory.Exists(_filePath));
    }

    [Fact]
    public void ResetObservesCancellationOnlyBeforeTheDelete()
    {
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => Open().TryReset(canceled.Token));
        AssertPreviousDocumentKept();

        using var cancellation = new CancellationTokenSource();
        var fileSystem = new ScriptedPreferenceFileSystem { AfterDelete = cancellation.Cancel };
        Assert.True(Open(fileSystem).TryReset(cancellation.Token));
        Assert.False(File.Exists(_filePath));
    }

    [Fact]
    public async Task ReadIsBoundedStrictAndNeverRewritesTheDocument()
    {
        var atLimit = new string('a', VerifiedPreferenceFile.MaximumFileBytes);
        Assert.Equal(PreferenceFileReadStatus.Success, await ReadStatusAsync(Encoding.UTF8.GetBytes(atLimit)));
        Assert.Equal(PreferenceFileReadStatus.TooLarge, await ReadStatusAsync(Encoding.UTF8.GetBytes(atLimit + "a")));
        Assert.Equal(PreferenceFileReadStatus.Failed, await ReadStatusAsync([0xC3, 0x28]));

        File.Delete(_filePath);
        Assert.Equal(PreferenceFileReadStatus.Missing, (await Open().ReadAsync(CancellationToken.None)).Status);
        Assert.False(File.Exists(_filePath));

        var failure = new IOException("Injected failure.");
        Assert.Same(
            failure,
            await Assert.ThrowsAsync<IOException>(
                () => Open(FailAt("read", failure)).ReadAsync(CancellationToken.None)));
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

    private static Exception[] ExpectedFailures() =>
    [
        new IOException("Injected failure."),
        new UnauthorizedAccessException("Injected failure."),
        new NotSupportedException("Injected failure."),
        new SecurityException("Injected failure."),
    ];

    private static ScriptedPreferenceFileSystem FailAt(string stage, Exception failure)
    {
        return new ScriptedPreferenceFileSystem
        {
            BeforeCreateDirectory = () => ThrowAt("prepare"),
            AfterWrite = () => ThrowAt("write"),
            AfterRead = result =>
            {
                ThrowAt("read");
                return result;
            },
            BeforeReplace = () => ThrowAt("replace"),
            BeforeDelete = () => ThrowAt("delete"),
        };

        void ThrowAt(string current)
        {
            if (current == stage)
            {
                throw failure;
            }
        }
    }

    private VerifiedPreferenceFile Open(ScriptedPreferenceFileSystem? fileSystem = null) =>
        new(
            _filePath,
            fileSystem ?? new ScriptedPreferenceFileSystem(),
            "sample",
            static text => text.StartsWith("valid", StringComparison.Ordinal));

    private Task<bool> ReplaceAsync(
        ScriptedPreferenceFileSystem fileSystem,
        CancellationToken cancellationToken = default) =>
        Open(fileSystem).TryReplaceAsync(static () => Replacement, cancellationToken);

    private async Task<PreferenceFileReadStatus> ReadStatusAsync(byte[] content)
    {
        await File.WriteAllBytesAsync(_filePath, content);
        var result = await Open().ReadAsync(CancellationToken.None);
        Assert.Equal(content, await File.ReadAllBytesAsync(_filePath));
        return result.Status;
    }

    private void AssertPreviousDocumentKept()
    {
        Assert.Equal(Previous, File.ReadAllText(_filePath));
        AssertOnlyNeighborsBesideTheDocument();
    }

    private void AssertOnlyNeighborsBesideTheDocument()
    {
        Assert.Equal(
            _neighborPaths.Order(StringComparer.Ordinal),
            Directory.GetFiles(_directory)
                .Where(path => path != _filePath)
                .Order(StringComparer.Ordinal));
        Assert.All(_neighborPaths, path => Assert.Equal(Neighbor, File.ReadAllText(path)));
    }
}
