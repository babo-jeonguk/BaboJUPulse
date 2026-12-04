using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeContextTests
{
    [Fact]
    public void NewEnrollmentRequiresAnExistingAbsoluteConfigurationDirectory()
    {
        using var fixture = new ContextFixture();
        var composition = fixture.Composition;

        Assert.Equal(
            QuotaFailureKind.ContextRequired,
            composition.ValidateEnrollmentContext(
                Request(),
                [],
                rebindAccountId: null)?.Kind);

        Assert.Equal(
            QuotaFailureKind.ContextUnavailable,
            composition.ValidateEnrollmentContext(
                Request(Path.Combine(fixture.Root, "missing")),
                [],
                rebindAccountId: null)?.Kind);

        Assert.Null(composition.ValidateEnrollmentContext(
            Request(fixture.CreateDirectory("first")),
            [],
            rebindAccountId: null));
    }

    [Fact]
    public void DuplicateConfigurationDirectoryIsRejectedByCaseTrailingSeparatorAndAlias()
    {
        using var fixture = new ContextFixture();
        var composition = fixture.Composition;
        var directory = fixture.CreateDirectory("first");
        var existing = Configuration(directory);
        var trailing = Path.Combine(fixture.Root, "first") + Path.DirectorySeparatorChar;
        var withDot = Path.Combine(fixture.Root, ".", "first");

        Assert.Equal(
            QuotaFailureKind.DuplicateContext,
            composition.ValidateEnrollmentContext(
                Request(trailing), [existing], rebindAccountId: null)?.Kind);
        Assert.Equal(
            QuotaFailureKind.DuplicateContext,
            composition.ValidateEnrollmentContext(
                Request(withDot), [existing], rebindAccountId: null)?.Kind);

        if (TryCreateDirectoryLink(
            Path.Combine(fixture.Root, "alias"),
            directory))
        {
            Assert.Equal(
                QuotaFailureKind.DuplicateContext,
                composition.ValidateEnrollmentContext(
                    Request(Path.Combine(fixture.Root, "alias")),
                    [existing],
                    rebindAccountId: null)?.Kind);
        }

        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(
                QuotaFailureKind.DuplicateContext,
                composition.ValidateEnrollmentContext(
                    Request(directory.ToUpperInvariant()),
                    [existing],
                    rebindAccountId: null)?.Kind);
        }
    }

    [Fact]
    public void LegacyRecordBlocksASecondAccountButRemainsUsableAlone()
    {
        using var fixture = new ContextFixture();
        var composition = fixture.Composition;
        var legacy = Configuration(configDirectory: null);
        var modern = Configuration(fixture.CreateDirectory("modern"));

        Assert.Null(composition.ValidateActivationContext(legacy, [legacy]));
        Assert.Equal(
            QuotaFailureKind.ContextRequired,
            composition.ValidateActivationContext(legacy, [legacy, modern])?.Kind);
        Assert.Equal(
            QuotaFailureKind.ContextRequired,
            composition.ValidateActivationContext(modern, [legacy, modern])?.Kind);
        Assert.Equal(
            QuotaFailureKind.ContextRequired,
            composition.ValidateEnrollmentContext(
                Request(fixture.CreateDirectory("new")),
                [legacy],
                rebindAccountId: null)?.Kind);
    }

    [Fact]
    public void RestartActivationReportsUnavailableOrCollidingContextsWithoutDiscardingTheRecord()
    {
        using var fixture = new ContextFixture();
        var composition = fixture.Composition;
        var first = Configuration(fixture.CreateDirectory("first"));
        var missing = Configuration(Path.Combine(fixture.Root, "missing"));
        var sameDirectory = Configuration(first.ProviderSettings[ClaudeCodeProviderComposition.ConfigDirectoryKey]);

        Assert.Null(composition.ValidateActivationContext(first, [first]));
        Assert.Null(composition.ValidateActivationContext(first, [first, missing]));
        Assert.Equal(
            QuotaFailureKind.ContextUnavailable,
            composition.ValidateActivationContext(missing, [first, missing])?.Kind);
        Assert.Equal(
            QuotaFailureKind.ContextUnavailable,
            composition.ValidateActivationContext(missing, [missing])?.Kind);
        Assert.Equal(
            QuotaFailureKind.DuplicateContext,
            composition.ValidateActivationContext(first, [first, sameDirectory])?.Kind);
        Assert.Equal(
            QuotaFailureKind.DuplicateContext,
            composition.ValidateActivationContext(sameDirectory, [first, sameDirectory])?.Kind);
    }

    [Fact]
    public async Task ConcurrentDuplicateEnrollmentCommitsAtMostOnce()
    {
        using var fixture = new ContextFixture();
        var directory = fixture.CreateDirectory("shared");
        var request = Request(directory);
        var firstWorkflow = fixture.CreateEnrollmentWorkflow();
        var secondWorkflow = fixture.CreateEnrollmentWorkflow();

        var results = await Task.WhenAll(
            firstWorkflow.EnrollAsync(request, CancellationToken.None),
            secondWorkflow.EnrollAsync(request, CancellationToken.None));

        Assert.Equal(1, results.Count(result => result.IsSuccess));
        Assert.Contains(results, result =>
            result.Failure?.Kind is QuotaFailureKind.DuplicateContext or QuotaFailureKind.ContextUnavailable);
        Assert.Equal(1, await fixture.AccountCountAsync());
    }

    [Fact]
    public async Task TwoDeclaredDirectoriesProduceIndependentGenerationsAndCaptureState()
    {
        using var fixture = new ContextFixture();

        var (first, second) = await fixture.EnrollTwoAsync(
            fixture.CreateDirectory("first"),
            fixture.CreateDirectory("second"));

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.NotEqual(first.AccountId, second.AccountId);
        Assert.Equal(2, await fixture.AccountCountAsync());
        var generations = await fixture.ReadGenerationsAsync();
        Assert.Equal(2, generations.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(2, (await fixture.ReadConfigDirectoriesAsync()).Distinct(StringComparer.Ordinal).Count());
    }

    private static AccountEnrollmentRequest Request(string? configDirectory = null)
    {
        var settings = new Dictionary<string, string>(StringComparer.Ordinal);
        if (configDirectory is not null)
        {
            settings[ClaudeCodeProviderComposition.ConfigDirectoryKey] = configDirectory;
        }

        return new AccountEnrollmentRequest("Claude Code", consentGranted: true, settings);
    }

    private static AccountConfiguration Configuration(string? configDirectory)
    {
        var settings = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [ClaudeCodeProviderComposition.CaptureGenerationKey] = Guid.NewGuid().ToString("D"),
            [ClaudeCodeProviderComposition.CaptureContextKey] = Guid.NewGuid().ToString("D"),
        };
        if (configDirectory is not null)
        {
            settings[ClaudeCodeProviderComposition.ConfigDirectoryKey] = configDirectory;
        }

        return new AccountConfiguration
        {
            AccountId = Guid.NewGuid(),
            ProviderId = ClaudeCodeQuotaProvider.ClaudeCodeProviderId.Value,
            Alias = "Claude Code",
            Enabled = true,
            ProviderSettings = settings,
            BindingKeyId = Guid.NewGuid(),
            BindingFingerprint = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=",
            AuthorizationKind = QuotaAuthorizationKind.LocalCapture,
        };
    }

    private static bool TryCreateDirectoryLink(string linkPath, string targetPath)
    {
        try
        {
            Directory.CreateSymbolicLink(linkPath, targetPath);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        catch (PlatformNotSupportedException)
        {
            return false;
        }
    }

    private sealed class ContextFixture : IDisposable
    {
        private readonly AccountStoreTestSupport.TempStore _store = new();
        private readonly AccountRuntimeSet _runtimes;
        private readonly AccountBindingWorkflow _bindingWorkflow;
        private readonly ClaudeCodeProviderComposition _composition;
        private readonly AccountEnrollmentWorkflow _workflow;

        internal ContextFixture()
        {
            Root = Path.Combine(_store.Directory, "claude-root");
            Directory.CreateDirectory(Root);
            _composition = new ClaudeCodeProviderComposition(
                TimeProvider.System,
                Path.Combine(Root, "capture"));
            _runtimes = CreateRuntimes(_composition);
            _bindingWorkflow = CreateBindingWorkflow(_store.Store, _composition, _runtimes);
            _workflow = CreateEnrollmentWorkflow(_runtimes, _bindingWorkflow, _composition);
        }

        internal string Root { get; }

        internal ClaudeCodeProviderComposition Composition => _composition;

        internal string CreateDirectory(string name)
        {
            var path = Path.Combine(Root, name);
            Directory.CreateDirectory(path);
            return path;
        }

        internal AccountEnrollmentWorkflow CreateEnrollmentWorkflow() =>
            CreateEnrollmentWorkflow(_runtimes, _bindingWorkflow, _composition);

        internal async Task<(AccountOperationResult First, AccountOperationResult Second)> EnrollTwoAsync(
            string firstDirectory,
            string secondDirectory) =>
            (await _workflow.EnrollAsync(Request(firstDirectory), CancellationToken.None),
             await _workflow.EnrollAsync(Request(secondDirectory), CancellationToken.None));

        internal async Task<string[]> ReadGenerationsAsync() =>
            (await _store.Store.LoadAsync(CancellationToken.None)).Accounts
                .Select(account =>
                    account.ProviderSettings[ClaudeCodeProviderComposition.CaptureGenerationKey])
                .ToArray();

        internal async Task<string[]> ReadConfigDirectoriesAsync() =>
            (await _store.Store.LoadAsync(CancellationToken.None)).Accounts
                .Select(account =>
                    account.ProviderSettings[ClaudeCodeProviderComposition.ConfigDirectoryKey])
                .ToArray();

        internal async Task<int> AccountCountAsync() =>
            (await _store.Store.LoadAsync(CancellationToken.None)).Accounts.Count;

        public void Dispose()
        {
            _runtimes.Dispose();
            _store.Dispose();
        }

        private static AccountRuntimeSet CreateRuntimes(ClaudeCodeProviderComposition composition) =>
            new(
                TimeProvider.System,
                QuotaRefreshPolicy.Default,
                new QuotaProviderCompositionResolver([composition]),
                static (_, _, _) => { });

        private static AccountBindingWorkflow CreateBindingWorkflow(
            LocalAccountStore store,
            ClaudeCodeProviderComposition composition,
            AccountRuntimeSet runtimes) =>
            new(
                store,
                new AccountBindingService(new InMemoryAccountKeyStore(), TimeProvider.System),
                runtimes,
                new AccountLocalState(
                    (_, settings, _) => composition.RemoveLocalStateAsync(settings, CancellationToken.None),
                    (_, settings, cancellationToken) =>
                        composition.CreateLocalStateAsync(settings, cancellationToken)));

        private static AccountEnrollmentWorkflow CreateEnrollmentWorkflow(
            AccountRuntimeSet runtimes,
            AccountBindingWorkflow bindingWorkflow,
            ClaudeCodeProviderComposition composition) =>
            new(
                runtimes,
                bindingWorkflow,
                composition,
                runtimes.OperationLimiter,
                new AccountEnrollmentReservations());
    }
}
