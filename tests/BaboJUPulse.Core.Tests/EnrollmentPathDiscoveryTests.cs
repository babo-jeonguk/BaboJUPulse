using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas.Discovery;

namespace BaboJUPulse.Core.Tests;

public sealed class EnrollmentPathDiscoveryTests
{
    [Fact]
    public async Task ZeroCandidatesWhenPathIsEmptyOrHasNoExactExecutable()
    {
        var empty = new FakeDiscoverySource();
        var emptyResult = await EnrollmentPathDiscovery.DiscoverAsync(
            EnrollmentDiscoveryTarget.CodexExecutable,
            empty,
            CancellationToken.None);
        Assert.Empty(emptyResult.Candidates);
        Assert.True(emptyResult.IsComplete);

        var source = new FakeDiscoverySource
        {
            CurrentDirectory = @"C:\Work",
        };
        source.SetEnvironment("PATH", @"C:\Tools");
        source.AddDirectory(@"C:\Tools");
        source.AddFile(@"C:\Tools\codex.cmd");
        source.AddFile(@"C:\Tools\other.exe");

        var result = await EnrollmentPathDiscovery.DiscoverAsync(
            EnrollmentDiscoveryTarget.CodexExecutable,
            source,
            CancellationToken.None);

        Assert.Empty(result.Candidates);
        Assert.True(result.IsComplete);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(@"relative\cwd")]
    public async Task CurrentDirectoryFailureReturnsIncompleteWithoutEnumeratingPath(
        string? currentDirectory)
    {
        var source = new FakeDiscoverySource
        {
            CurrentDirectory = currentDirectory,
        };
        source.SetEnvironment("PATH", @"C:\Tools");
        source.AddDirectory(@"C:\Tools");
        source.AddFile(@"C:\Tools\codex.exe");

        var result = await EnrollmentPathDiscovery.DiscoverAsync(
            EnrollmentDiscoveryTarget.CodexExecutable,
            source,
            CancellationToken.None);

        Assert.Empty(result.Candidates);
        Assert.False(result.IsComplete);
        Assert.Empty(source.Inspections);
    }

    [Fact]
    public async Task OneCodexCandidateUsesExplicitLocalAbsolutePathEntry()
    {
        var source = new FakeDiscoverySource
        {
            CurrentDirectory = @"C:\Work",
        };
        source.SetEnvironment("PATH", @"C:\Tools");
        source.AddDirectory(@"C:\Tools");
        source.AddFile(@"C:\Tools\codex.exe");

        var result = await EnrollmentPathDiscovery.DiscoverAsync(
            EnrollmentDiscoveryTarget.CodexExecutable,
            source,
            CancellationToken.None);

        Assert.Equal([@"C:\Tools\codex.exe"], result.Candidates);
        Assert.True(result.IsComplete);
    }

    [Fact]
    public async Task AntigravityReturnsBothExpectedExactNamesAsMultipleCandidates()
    {
        var source = new FakeDiscoverySource
        {
            CurrentDirectory = @"C:\Work",
        };
        source.SetEnvironment("PATH", @"C:\First;C:\Second");
        source.AddDirectory(@"C:\First");
        source.AddDirectory(@"C:\Second");
        source.AddFile(@"C:\First\agy.exe");
        source.AddFile(@"C:\Second\antigravity.exe");
        source.AddFile(@"C:\First\agy.cmd");

        var result = await EnrollmentPathDiscovery.DiscoverAsync(
            EnrollmentDiscoveryTarget.AntigravityExecutable,
            source,
            CancellationToken.None);

        Assert.Equal(
            [@"C:\First\agy.exe", @"C:\Second\antigravity.exe"],
            result.Candidates);
        Assert.True(result.IsComplete);
        Assert.DoesNotContain(result.Candidates, path => path.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task MultiplePathCandidatesPreservePathOrderAndCollapseDuplicates()
    {
        var source = new FakeDiscoverySource
        {
            CurrentDirectory = @"C:\Work",
        };
        source.SetEnvironment(
            "PATH",
            @"C:\Tools;c:/tools/;C:\Tools;C:\Other;;.;.\;C:\Tools");
        source.AddDirectory(@"C:\Tools");
        source.AddDirectory(@"C:\Other");
        source.AddFile(@"C:\Tools\codex.exe");
        source.AddFile(@"C:\Other\codex.exe");

        var result = await EnrollmentPathDiscovery.DiscoverAsync(
            EnrollmentDiscoveryTarget.CodexExecutable,
            source,
            CancellationToken.None);

        Assert.Equal(
            [@"C:\Tools\codex.exe", @"C:\Other\codex.exe"],
            result.Candidates);
        Assert.Equal(1, source.InspectCount(@"C:\Tools\codex.exe"));
        Assert.Equal(1, source.InspectCount(@"C:\Other\codex.exe"));
    }

    [Fact]
    public async Task PathAliasWithSamePhysicalIdentityAsCurrentDirectoryIsExcluded()
    {
        var source = new FakeDiscoverySource
        {
            CurrentDirectory = @"C:\Work",
        };
        var currentIdentity = source.IdentityFor(@"C:\Work");
        source.SetEnvironment("PATH", @"C:\WorkAlias");
        source.AddDirectory(@"C:\WorkAlias", identity: currentIdentity);
        source.AddFile(@"C:\WorkAlias\codex.exe");

        var result = await EnrollmentPathDiscovery.DiscoverAsync(
            EnrollmentDiscoveryTarget.CodexExecutable,
            source,
            CancellationToken.None);

        Assert.Empty(result.Candidates);
        Assert.True(result.IsComplete);
        Assert.Equal(0, source.InspectCount(@"C:\WorkAlias\codex.exe"));
    }

    [Fact]
    public async Task DuplicatePathDirectoriesUsePhysicalIdentityRatherThanPathText()
    {
        var source = new FakeDiscoverySource
        {
            CurrentDirectory = @"C:\Work",
        };
        var toolsIdentity = source.IdentityFor(@"C:\Tools");
        source.SetEnvironment("PATH", @"C:\Tools;C:\ToolsAlias;C:\Other");
        source.AddDirectory(@"C:\Tools", identity: toolsIdentity);
        source.AddDirectory(@"C:\ToolsAlias", identity: toolsIdentity);
        source.AddDirectory(@"C:\Other");
        source.AddFile(@"C:\Tools\codex.exe");
        source.AddFile(@"C:\ToolsAlias\codex.exe");
        source.AddFile(@"C:\Other\codex.exe");

        var result = await EnrollmentPathDiscovery.DiscoverAsync(
            EnrollmentDiscoveryTarget.CodexExecutable,
            source,
            CancellationToken.None);

        Assert.Equal(
            [@"C:\Tools\codex.exe", @"C:\Other\codex.exe"],
            result.Candidates);
        Assert.True(result.IsComplete);
        Assert.Equal(0, source.InspectCount(@"C:\ToolsAlias\codex.exe"));
    }

    [Fact]
    public async Task CaseOnlyPathDirectoriesWithDifferentIdentitiesStayTwoExactCandidatesAndRequireExplicitChoice()
    {
        var source = new FakeDiscoverySource(caseSensitivePaths: true)
        {
            CurrentDirectory = @"C:\Work",
        };
        source.SetEnvironment("PATH", @"C:\Tools;C:\tools");
        source.AddDirectory(
            @"C:\Tools",
            identity: new EnrollmentDiscoveryDirectoryIdentity(1, 7, 0));
        source.AddDirectory(
            @"C:\tools",
            identity: new EnrollmentDiscoveryDirectoryIdentity(1, 8, 0));
        source.AddFile(@"C:\Tools\codex.exe");
        source.AddFile(@"C:\tools\codex.exe");

        var result = await EnrollmentPathDiscovery.DiscoverAsync(
            EnrollmentDiscoveryTarget.CodexExecutable,
            source,
            CancellationToken.None);

        Assert.Equal(
            [@"C:\Tools\codex.exe", @"C:\tools\codex.exe"],
            result.Candidates);
        Assert.True(result.IsComplete);
        Assert.Equal(1, source.InspectCount(@"C:\Tools\codex.exe"));
        Assert.Equal(1, source.InspectCount(@"C:\tools\codex.exe"));

        var field = new EnrollmentDiscoveryField();
        var update = field.ApplyDiscovery(field.BeginDiscovery(), result);

        Assert.Equal(EnrollmentDiscoveryUpdateKind.ChoicesAvailable, update.Kind);
        Assert.False(update.TargetChanged);
        Assert.Equal(string.Empty, field.Text);
        Assert.True(field.HasChoices);
        Assert.Equal(result.Candidates, field.Choices);
        Assert.Equal(
            EnrollmentDiscoveryUpdateKind.Ignored,
            field.ChooseCandidate(@"C:\TOOLS\codex.exe").Kind);
        Assert.Equal(string.Empty, field.Text);

        var chosen = field.ChooseCandidate(@"C:\tools\codex.exe");

        Assert.Equal(EnrollmentDiscoveryUpdateKind.ChoiceApplied, chosen.Kind);
        Assert.True(chosen.TargetChanged);
        Assert.Equal(@"C:\tools\codex.exe", field.Text);
    }

    [Fact]
    public async Task CaseOnlyPathDirectoriesWithSameIdentityStillCollapseToOneCandidate()
    {
        var source = new FakeDiscoverySource(caseSensitivePaths: true)
        {
            CurrentDirectory = @"C:\Work",
        };
        var identity = new EnrollmentDiscoveryDirectoryIdentity(1, 9, 0);
        source.SetEnvironment("PATH", @"C:\Tools;C:\tools");
        source.AddDirectory(@"C:\Tools", identity: identity);
        source.AddDirectory(@"C:\tools", identity: identity);
        source.AddFile(@"C:\Tools\codex.exe");
        source.AddFile(@"C:\tools\codex.exe");

        var result = await EnrollmentPathDiscovery.DiscoverAsync(
            EnrollmentDiscoveryTarget.CodexExecutable,
            source,
            CancellationToken.None);

        Assert.Equal([@"C:\Tools\codex.exe"], result.Candidates);
        Assert.True(result.IsComplete);
        Assert.Equal(0, source.InspectCount(@"C:\tools\codex.exe"));
    }

    [Fact]
    public async Task DirectoryIdentityDistinguishesUpperFileIdBitsForPathDuplicates()
    {
        var source = new FakeDiscoverySource
        {
            CurrentDirectory = @"C:\Work",
        };
        source.SetEnvironment("PATH", @"C:\Low;C:\High");
        source.AddDirectory(
            @"C:\Low",
            identity: new EnrollmentDiscoveryDirectoryIdentity(1, 7, 0));
        source.AddDirectory(
            @"C:\High",
            identity: new EnrollmentDiscoveryDirectoryIdentity(1, 7, 1));
        source.AddFile(@"C:\Low\codex.exe");
        source.AddFile(@"C:\High\codex.exe");

        var result = await EnrollmentPathDiscovery.DiscoverAsync(
            EnrollmentDiscoveryTarget.CodexExecutable,
            source,
            CancellationToken.None);

        Assert.Equal(
            [@"C:\Low\codex.exe", @"C:\High\codex.exe"],
            result.Candidates);
        Assert.True(result.IsComplete);
        Assert.Equal(1, source.InspectCount(@"C:\High\codex.exe"));
    }

    [Fact]
    public async Task DirectoryIdentityDistinguishesUpperFileIdBitsFromCurrentDirectory()
    {
        var source = new FakeDiscoverySource
        {
            CurrentDirectory = @"C:\Work",
        };
        source.AddDirectory(
            @"C:\Work",
            identity: new EnrollmentDiscoveryDirectoryIdentity(1, 7, 1));
        source.SetEnvironment("PATH", @"C:\LowerUpper");
        source.AddDirectory(
            @"C:\LowerUpper",
            identity: new EnrollmentDiscoveryDirectoryIdentity(1, 7, 0));
        source.AddFile(@"C:\LowerUpper\codex.exe");

        var result = await EnrollmentPathDiscovery.DiscoverAsync(
            EnrollmentDiscoveryTarget.CodexExecutable,
            source,
            CancellationToken.None);

        Assert.Equal([@"C:\LowerUpper\codex.exe"], result.Candidates);
        Assert.True(result.IsComplete);
    }

    [Fact]
    public async Task CurrentDirectoryIdentityUnavailableReturnsIncompleteBeforePathEnumeration()
    {
        var source = new FakeDiscoverySource
        {
            CurrentDirectory = @"C:\Work",
        };
        source.AddDirectory(@"C:\Work", identityUnavailable: true);
        source.SetEnvironment("PATH", @"C:\Tools");
        source.AddDirectory(@"C:\Tools");
        source.AddFile(@"C:\Tools\codex.exe");

        var result = await EnrollmentPathDiscovery.DiscoverAsync(
            EnrollmentDiscoveryTarget.CodexExecutable,
            source,
            CancellationToken.None);

        Assert.Empty(result.Candidates);
        Assert.False(result.IsComplete);
        Assert.Equal(0, source.InspectCount(@"C:\Tools"));
        Assert.Equal(0, source.InspectCount(@"C:\Tools\codex.exe"));
    }

    [Fact]
    public async Task PathDirectoryIdentityUnavailableIsSkippedAndMarksIncomplete()
    {
        var source = new FakeDiscoverySource
        {
            CurrentDirectory = @"C:\Work",
        };
        source.SetEnvironment("PATH", @"C:\NoIdentity");
        source.AddDirectory(@"C:\NoIdentity", identityUnavailable: true);
        source.AddFile(@"C:\NoIdentity\codex.exe");

        var result = await EnrollmentPathDiscovery.DiscoverAsync(
            EnrollmentDiscoveryTarget.CodexExecutable,
            source,
            CancellationToken.None);

        Assert.Empty(result.Candidates);
        Assert.False(result.IsComplete);
        Assert.Equal(0, source.InspectCount(@"C:\NoIdentity\codex.exe"));
    }

    [Fact]
    public async Task CurrentDirectoryRelativeEmptyAndNetworkEntriesAreExcluded()
    {
        var source = new FakeDiscoverySource
        {
            CurrentDirectory = @"C:\Work",
        };
        source.SetEnvironment(
            "PATH",
            @".;.\;C:\Work;relative\bin;..\up;\\server\share;C:\Bad\..\Tools");
        source.AddDirectory(@"C:\Work");
        source.AddFile(@"C:\Work\codex.exe");
        source.AddDirectory(@"C:\Relative");

        var result = await EnrollmentPathDiscovery.DiscoverAsync(
            EnrollmentDiscoveryTarget.CodexExecutable,
            source,
            CancellationToken.None);

        Assert.Empty(result.Candidates);
        Assert.True(result.IsComplete);
        Assert.NotEmpty(source.Inspections);
        Assert.All(source.Inspections, inspection =>
        {
            Assert.Equal(@"C:\Work", inspection.Path);
            Assert.Equal(EnrollmentDiscoveryPathKind.Directory, inspection.Kind);
        });
        Assert.Equal(0, source.InspectCount(@"C:\Work\codex.exe"));
    }

    [Fact]
    public async Task ReparseRedirectsAndNetworkStatusesAreExcluded()
    {
        var source = new FakeDiscoverySource
        {
            CurrentDirectory = @"C:\Work",
        };
        source.SetEnvironment("PATH", @"C:\Redirect;C:\Mapped;C:\Tools");
        source.AddDirectory(@"C:\Redirect", reparse: true);
        source.AddDirectory(@"C:\Mapped", network: true);
        source.AddFile(@"C:\Redirect\codex.exe");
        source.AddFile(@"C:\Mapped\codex.exe");
        source.AddDirectory(@"C:\Tools");
        source.AddFile(@"C:\Tools\codex.exe", reparse: true);
        source.AddFile(@"C:\Mapped\codex.exe", network: true);

        var result = await EnrollmentPathDiscovery.DiscoverAsync(
            EnrollmentDiscoveryTarget.CodexExecutable,
            source,
            CancellationToken.None);

        Assert.Empty(result.Candidates);
        Assert.True(result.IsComplete);
    }

    [Fact]
    public async Task InaccessibleLocationsAreSkippedAndMarkTheResultPartial()
    {
        var source = new FakeDiscoverySource
        {
            CurrentDirectory = @"C:\Work",
        };
        source.SetEnvironment("PATH", @"C:\Missing;C:\Blocked;C:\Tools;C:\Throws");
        source.AddDirectory(@"C:\Blocked", inaccessible: true);
        source.AddDirectory(@"C:\Tools");
        source.AddFile(@"C:\Tools\codex.exe");
        source.ThrowOn(@"C:\Throws", new UnauthorizedAccessException("blocked"));

        var result = await EnrollmentPathDiscovery.DiscoverAsync(
            EnrollmentDiscoveryTarget.CodexExecutable,
            source,
            CancellationToken.None);

        Assert.Equal([@"C:\Tools\codex.exe"], result.Candidates);
        Assert.False(result.IsComplete);
    }

    [Fact]
    public async Task DiscoveryIsBoundedByPathEntriesAndCandidates()
    {
        var source = new FakeDiscoverySource
        {
            CurrentDirectory = @"C:\Work",
        };
        var entries = Enumerable.Range(0, EnrollmentPathDiscovery.MaximumPathEntries + 1)
            .Select(index => $@"C:\D{index}")
            .ToArray();
        source.SetEnvironment("PATH", string.Join(';', entries));
        for (var index = 0; index < entries.Length; index++)
        {
            source.AddDirectory(entries[index]);
            if (index == 0 || index == entries.Length - 1)
            {
                source.AddFile($@"{entries[index]}\codex.exe");
            }
        }

        var result = await EnrollmentPathDiscovery.DiscoverAsync(
            EnrollmentDiscoveryTarget.CodexExecutable,
            source,
            CancellationToken.None);

        Assert.Equal([@"C:\D0\codex.exe"], result.Candidates);
        Assert.False(result.IsComplete);
        Assert.Equal(0, source.InspectCount($@"{entries[^1]}\codex.exe"));
    }

    [Fact]
    public async Task PathComponentBoundRejectsOverlongNestedEntries()
    {
        var deep = @"C:\" + string.Join(
            '\\',
            Enumerable.Range(0, EnrollmentPathDiscovery.MaximumPathComponents + 1).Select(index => $"d{index}"));
        var source = new FakeDiscoverySource
        {
            CurrentDirectory = @"C:\Work",
        };
        source.SetEnvironment("PATH", deep);
        source.AddDirectory(deep);
        source.AddFile(deep + @"\codex.exe");

        var result = await EnrollmentPathDiscovery.DiscoverAsync(
            EnrollmentDiscoveryTarget.CodexExecutable,
            source,
            CancellationToken.None);

        Assert.Empty(result.Candidates);
        Assert.True(result.IsComplete);
        var inspection = Assert.Single(source.Inspections);
        Assert.Equal(@"C:\Work", inspection.Path);
        Assert.Equal(EnrollmentDiscoveryPathKind.Directory, inspection.Kind);
    }

    [Fact]
    public async Task ClaudeUsesExplicitConfigDirectoryOrDefaultProfileWithoutReadingContents()
    {
        var defaultSource = new FakeDiscoverySource
        {
            CurrentDirectory = @"C:\Work",
        };
        defaultSource.SetEnvironment("USERPROFILE", @"C:\Profile");
        defaultSource.AddDirectory(@"C:\Profile\.claude");

        var defaultResult = await EnrollmentPathDiscovery.DiscoverAsync(
            EnrollmentDiscoveryTarget.ClaudeCodeConfigDirectory,
            defaultSource,
            CancellationToken.None);

        Assert.Equal([@"C:\Profile\.claude"], defaultResult.Candidates);
        Assert.True(defaultResult.IsComplete);
        Assert.All(defaultSource.Inspections, inspection =>
            Assert.Equal(EnrollmentDiscoveryPathKind.Directory, inspection.Kind));

        var explicitSource = new FakeDiscoverySource
        {
            CurrentDirectory = @"C:\Work",
        };
        explicitSource.SetEnvironment("USERPROFILE", @"C:\Profile");
        explicitSource.SetEnvironment("CLAUDE_CONFIG_DIR", @"D:\Configs\Work");
        explicitSource.AddDirectory(@"C:\Profile\.claude");
        explicitSource.AddDirectory(@"D:\Configs\Work");

        var explicitResult = await EnrollmentPathDiscovery.DiscoverAsync(
            EnrollmentDiscoveryTarget.ClaudeCodeConfigDirectory,
            explicitSource,
            CancellationToken.None);

        Assert.Equal([@"D:\Configs\Work"], explicitResult.Candidates);
        Assert.True(explicitResult.IsComplete);
        Assert.DoesNotContain(explicitSource.Inspections, inspection =>
            string.Equals(inspection.Path, @"C:\Profile\.claude", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ClaudeExcludesNetworkReparseInaccessibleAndMissingLocations()
    {
        var source = new FakeDiscoverySource
        {
            CurrentDirectory = @"C:\Work",
        };
        source.SetEnvironment("USERPROFILE", @"C:\Profile");
        source.AddDirectory(@"C:\Profile\.claude", reparse: true);
        Assert.Empty((await EnrollmentPathDiscovery.DiscoverAsync(
            EnrollmentDiscoveryTarget.ClaudeCodeConfigDirectory,
            source,
            CancellationToken.None)).Candidates);

        source.SetEnvironment("CLAUDE_CONFIG_DIR", @"\\server\share\claude");
        Assert.Empty((await EnrollmentPathDiscovery.DiscoverAsync(
            EnrollmentDiscoveryTarget.ClaudeCodeConfigDirectory,
            source,
            CancellationToken.None)).Candidates);

        source.SetEnvironment("CLAUDE_CONFIG_DIR", @"C:\Blocked");
        source.AddDirectory(@"C:\Blocked", inaccessible: true);
        var blocked = await EnrollmentPathDiscovery.DiscoverAsync(
            EnrollmentDiscoveryTarget.ClaudeCodeConfigDirectory,
            source,
            CancellationToken.None);
        Assert.Empty(blocked.Candidates);
        Assert.False(blocked.IsComplete);
    }

    [Fact]
    public async Task CancellationStopsDiscoveryAndDoesNotReturnLateCandidates()
    {
        using var cancellation = new CancellationTokenSource();
        var source = new BlockingDiscoverySource();

        var discovery = EnrollmentPathDiscovery.DiscoverAsync(
            EnrollmentDiscoveryTarget.CodexExecutable,
            source,
            cancellation.Token);
        await source.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => discovery.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.True(source.InspectionCanceled);
    }

    private sealed class BlockingDiscoverySource : IEnrollmentDiscoverySource
    {
        internal TaskCompletionSource Entered { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal bool InspectionCanceled { get; private set; }

        public string? GetEnvironmentVariable(string name) =>
            name == "PATH" ? @"C:\Tools" : null;

        public string? GetCurrentDirectory() => @"C:\Work";

        public async ValueTask<EnrollmentDiscoveryPathStatus> InspectAsync(
            string path,
            EnrollmentDiscoveryPathKind kind,
            CancellationToken cancellationToken)
        {
            _ = path;
            _ = kind;
            Entered.TrySetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                InspectionCanceled = cancellationToken.IsCancellationRequested;
                throw;
            }

            return EnrollmentDiscoveryPathStatus.Missing;
        }
    }

    private sealed class FakeDiscoverySource : IEnrollmentDiscoverySource
    {
        private readonly Dictionary<string, string> _environment =
            new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, EnrollmentDiscoveryPathStatus> _paths;
        private readonly Dictionary<string, EnrollmentDiscoveryDirectoryIdentity> _identities;
        private readonly Dictionary<string, Exception> _exceptions;
        private readonly bool _caseSensitive;
        private readonly StringComparison _pathComparison;
        private ulong _nextFileId = 100;

        internal FakeDiscoverySource(bool caseSensitivePaths = false)
        {
            _caseSensitive = caseSensitivePaths;
            _pathComparison = caseSensitivePaths
                ? StringComparison.Ordinal
                : StringComparison.OrdinalIgnoreCase;
            var comparer = caseSensitivePaths
                ? StringComparer.Ordinal
                : StringComparer.OrdinalIgnoreCase;
            _paths = new Dictionary<string, EnrollmentDiscoveryPathStatus>(comparer);
            _identities = new Dictionary<string, EnrollmentDiscoveryDirectoryIdentity>(comparer);
            _exceptions = new Dictionary<string, Exception>(comparer);
        }

        internal string? CurrentDirectory { get; set; }

        internal List<(string Path, EnrollmentDiscoveryPathKind Kind)> Inspections { get; } = [];

        public string? GetEnvironmentVariable(string name) =>
            _environment.TryGetValue(name, out var value) ? value : null;

        public string? GetCurrentDirectory() => CurrentDirectory;

        internal void SetEnvironment(string name, string value) => _environment[name] = value;

        internal EnrollmentDiscoveryDirectoryIdentity IdentityFor(string path)
        {
            var key = Key(path);
            if (_identities.TryGetValue(key, out var identity))
            {
                return identity;
            }

            identity = new EnrollmentDiscoveryDirectoryIdentity(1, ++_nextFileId, 0);
            _identities[key] = identity;
            return identity;
        }

        internal void AddDirectory(
            string path,
            bool reparse = false,
            bool network = false,
            bool inaccessible = false,
            EnrollmentDiscoveryDirectoryIdentity? identity = null,
            bool identityUnavailable = false)
        {
            var directoryIdentity = identity ?? (identityUnavailable ? null : IdentityFor(path));
            if (directoryIdentity is { } explicitIdentity)
            {
                _identities[Key(path)] = explicitIdentity;
            }

            _paths[Key(path)] = inaccessible
                ? EnrollmentDiscoveryPathStatus.Inaccessible(isDirectory: true)
                : new EnrollmentDiscoveryPathStatus(
                    Exists: true,
                    IsDirectory: true,
                    IsReparsePoint: reparse,
                    IsNetwork: network,
                    IsAccessible: true)
                {
                    DirectoryIdentity = reparse || network || identityUnavailable ? null : directoryIdentity,
                };
        }

        internal void AddFile(string path, bool reparse = false, bool network = false)
        {
            _paths[Key(path)] = new EnrollmentDiscoveryPathStatus(
                Exists: true,
                IsDirectory: false,
                IsReparsePoint: reparse,
                IsNetwork: network,
                IsAccessible: true);
        }

        internal void ThrowOn(string path, Exception exception) => _exceptions[Key(path)] = exception;

        internal int InspectCount(string path) =>
            Inspections.Count(inspection =>
                string.Equals(Normalize(inspection.Path), Normalize(path), _pathComparison));

        public ValueTask<EnrollmentDiscoveryPathStatus> InspectAsync(
            string path,
            EnrollmentDiscoveryPathKind kind,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var key = Key(path);
            Inspections.Add((path, kind));
            if (_exceptions.TryGetValue(key, out var exception))
            {
                throw exception;
            }

            if (_paths.TryGetValue(key, out var status))
            {
                return new ValueTask<EnrollmentDiscoveryPathStatus>(status);
            }

            if (kind == EnrollmentDiscoveryPathKind.Directory &&
                CurrentDirectory is not null &&
                string.Equals(
                    Normalize(path),
                    Normalize(CurrentDirectory),
                    _pathComparison))
            {
                return new ValueTask<EnrollmentDiscoveryPathStatus>(
                    new EnrollmentDiscoveryPathStatus(
                        Exists: true,
                        IsDirectory: true,
                        IsReparsePoint: false,
                        IsNetwork: false,
                        IsAccessible: true)
                    {
                        DirectoryIdentity = IdentityFor(path),
                    });
            }

            return new ValueTask<EnrollmentDiscoveryPathStatus>(
                EnrollmentDiscoveryPathStatus.Missing);
        }

        private string Key(string path) =>
            _caseSensitive ? Normalize(path) : Normalize(path).ToUpperInvariant();

        private static string Normalize(string path) =>
            path.Replace('/', '\\').TrimEnd('\\');
    }
}
