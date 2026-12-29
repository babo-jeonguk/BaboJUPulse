using System.Text.Json;
using System.Text.Json.Serialization;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class LocalAccountStoreTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    [Fact]
    public async Task MissingFileIsNotCorrupt()
    {
        using var temp = new AccountStoreTestSupport.TempStore();

        var load = await temp.Store.LoadAsync(CancellationToken.None);

        Assert.Empty(load.Accounts);
        Assert.Empty(load.Problems);
        Assert.False(load.RequiresReconfirmation);
        Assert.False(load.IsReadOnly);
    }

    [Fact]
    public async Task AddingOneAccountWritesAHealthyVersionThreeCollection()
    {
        using var temp = new AccountStoreTestSupport.TempStore();
        var configuration = temp.CreateConfiguration();

        var result = await temp.Store.AddAsync(configuration, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var load = await temp.Store.LoadAsync(CancellationToken.None);
        Assert.NotNull(load.Configuration);
        Assert.Equal(configuration.AccountId, load.Configuration.AccountId);
        Assert.Equal("Work account", load.Configuration.Alias);
        Assert.Equal(QuotaAuthorizationKind.DelegatedProviderLogin, load.Configuration.AuthorizationKind);
        Assert.False(load.IsLegacyVersion2);
        var json = temp.ReadRaw();
        Assert.Contains("\"version\": 3", json, StringComparison.Ordinal);
        Assert.DoesNotContain("person@", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("token", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("userId", json, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(Directory.GetFiles(temp.Directory, "*.tmp"));
    }

    [Fact]
    public async Task UpdatingOneAccountPreservesTheOtherRecord()
    {
        using var temp = new AccountStoreTestSupport.TempStore();
        var first = temp.CreateConfiguration("codex", "First");
        var second = temp.CreateConfiguration("opencode-go", "Second");
        Assert.True((await temp.Store.AddAsync(first, CancellationToken.None)).IsSuccess);
        Assert.True((await temp.Store.AddAsync(second, CancellationToken.None)).IsSuccess);

        var result = await temp.Store.UpdateAsync(first with { Alias = "Renamed" }, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var load = await temp.Store.LoadAsync(CancellationToken.None);
        Assert.Equal(2, load.Accounts.Count);
        Assert.Equal("Renamed", load.Accounts[0].Alias);
        Assert.Equal("Second", load.Accounts[1].Alias);
    }

    [Fact]
    public async Task RemovingOneAccountPreservesTheOtherAndDeletesOnlyItsOwnTarget()
    {
        using var temp = new AccountStoreTestSupport.TempStore();
        var first = temp.CreateConfiguration("codex", "First");
        var second = temp.CreateConfiguration("opencode-go", "Second");
        Assert.True((await temp.Store.AddAsync(first, CancellationToken.None)).IsSuccess);
        Assert.True((await temp.Store.AddAsync(second, CancellationToken.None)).IsSuccess);

        var result = await temp.Store.RemoveAsync(first.AccountId, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var load = await temp.Store.LoadAsync(CancellationToken.None);
        Assert.Single(load.Accounts);
        Assert.Equal(second.AccountId, load.Accounts[0].AccountId);
    }

    [Fact]
    public async Task RemovingTheLastAccountDeletesTheConfigurationFile()
    {
        using var temp = new AccountStoreTestSupport.TempStore();
        var configuration = temp.CreateConfiguration();
        Assert.True((await temp.Store.AddAsync(configuration, CancellationToken.None)).IsSuccess);

        var result = await temp.Store.RemoveAsync(configuration.AccountId, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.False(temp.Exists);
    }

    [Fact]
    public async Task VersionTwoRecordMigratesLazilyWithoutChangingIdentity()
    {
        using var temp = new AccountStoreTestSupport.TempStore();
        var legacy = temp.CreateConfiguration();
        temp.WriteRaw(JsonSerializer.Serialize(
            new AccountConfigurationFile { Version = 2, Account = legacy },
            JsonOptions));

        var first = await temp.Store.LoadAsync(CancellationToken.None);
        Assert.False(first.IsReadOnly);
        Assert.True(first.IsLegacyVersion2);
        Assert.Equal(legacy.AccountId, first.Configuration?.AccountId);
        Assert.Contains("\"version\":2", temp.ReadRaw(), StringComparison.Ordinal);

        var result = await temp.Store.UpdateAsync(legacy with { Alias = "Migrated" }, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var second = await temp.Store.LoadAsync(CancellationToken.None);
        Assert.False(second.IsLegacyVersion2);
        Assert.Equal(legacy.AccountId, second.Configuration?.AccountId);
        Assert.Equal("Migrated", second.Configuration?.Alias);
        Assert.Contains("\"version\": 3", temp.ReadRaw(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("""{"version":99,"accounts":[]}""")]
    [InlineData("""{"version":3,"accounts":{}}""")]
    [InlineData("""{"version":3,"accounts":[],"version":3}""")]
    public async Task CorruptOrUnsupportedEnvelopeFailsClosedWithoutMutation(string json)
    {
        using var temp = new AccountStoreTestSupport.TempStore();
        temp.WriteRaw(json);
        var original = temp.ReadRaw();

        var load = await temp.Store.LoadAsync(CancellationToken.None);
        var result = await temp.Store.AddAsync(temp.CreateConfiguration("codex", "New"), CancellationToken.None);

        Assert.True(load.EnvelopeUnreadable);
        Assert.True(load.IsReadOnly);
        Assert.Equal(AccountStoreOutcome.ReadOnly, result.Outcome);
        Assert.Equal(original, temp.ReadRaw());
    }

    [Fact]
    public async Task InvalidRecordMakesTheCollectionReadOnlyAndIsPreserved()
    {
        using var temp = new AccountStoreTestSupport.TempStore();
        var valid = temp.CreateConfiguration("codex", "Valid");
        var json = $$"""{"version":3,"accounts":[{{JsonSerializer.Serialize(valid, JsonOptions)}},{"accountId":"not-a-guid"}]}""";
        temp.WriteRaw(json);

        var load = await temp.Store.LoadAsync(CancellationToken.None);
        var result = await temp.Store.AddAsync(temp.CreateConfiguration("opencode-go", "New"), CancellationToken.None);

        Assert.True(load.IsReadOnly);
        Assert.Single(load.Problems);
        Assert.Equal(AccountCollectionProblemKind.InvalidRecord, load.Problems[0].Kind);
        Assert.Equal(AccountStoreOutcome.ReadOnly, result.Outcome);
        Assert.Equal(json, temp.ReadRaw());
    }

    [Fact]
    public async Task DuplicateAccountIdsQuarantineEverySharingRecord()
    {
        using var temp = new AccountStoreTestSupport.TempStore();
        var first = temp.CreateConfiguration("codex", "First");
        var duplicate = first with { ProviderId = "opencode-go", Alias = "Duplicate" };
        temp.WriteRaw(SerializeCollection(first, duplicate));

        var load = await temp.Store.LoadAsync(CancellationToken.None);

        Assert.True(load.IsReadOnly);
        Assert.Empty(load.Accounts);
        Assert.All(load.Problems, problem =>
            Assert.Equal(AccountCollectionProblemKind.DuplicateAccountId, problem.Kind));
    }

    [Fact]
    public async Task DuplicateCaptureGenerationQuarantinesBothAccounts()
    {
        using var temp = new AccountStoreTestSupport.TempStore();
        var generation = Guid.NewGuid().ToString("D");
        var first = AccountStoreTestSupport.TempStore.CreateLocalCaptureConfiguration("antigravity", generation);
        var second = AccountStoreTestSupport.TempStore.CreateLocalCaptureConfiguration(
            "antigravity",
            generation.ToUpperInvariant());
        temp.WriteRaw(SerializeCollection(first, second));

        var load = await temp.Store.LoadAsync(CancellationToken.None);

        Assert.True(load.IsReadOnly);
        Assert.Empty(load.Accounts);
        Assert.Contains(load.Problems, problem =>
            problem.Kind == AccountCollectionProblemKind.DuplicateCaptureGeneration);
        Assert.Contains(load.Problems, problem =>
            problem.Kind == AccountCollectionProblemKind.DuplicateProvider);
    }

    [Fact]
    public async Task TwoClaudeLocalCaptureRecordsWithDistinctGenerationsLoadForPerAccountValidation()
    {
        using var temp = new AccountStoreTestSupport.TempStore();
        var first = AccountStoreTestSupport.TempStore.CreateLocalCaptureConfiguration(
            "claude-code",
            Guid.NewGuid().ToString("D"));
        var second = AccountStoreTestSupport.TempStore.CreateLocalCaptureConfiguration(
            "claude-code",
            Guid.NewGuid().ToString("D"));
        temp.WriteRaw(SerializeCollection(first, second));

        var load = await temp.Store.LoadAsync(CancellationToken.None);
        var result = await temp.Store.RemoveAsync(first.AccountId, CancellationToken.None);

        Assert.False(load.IsReadOnly);
        Assert.Equal(2, load.Accounts.Count);
        Assert.Empty(load.Problems);
        Assert.Equal(AccountStoreOutcome.Success, result.Outcome);
    }

    [Fact]
    public async Task SameProviderCodexAndOpenCodeCollectionsLoadWithoutRepair()
    {
        using var temp = new AccountStoreTestSupport.TempStore();
        var codex = temp.CreateConfiguration("codex", "Codex one");
        var codexSecond = temp.CreateConfiguration("codex", "Codex two");
        var openCode = temp.CreateConfiguration("opencode-go", "OpenCode one");
        var openCodeSecond = temp.CreateConfiguration("opencode-go", "OpenCode two");
        temp.WriteRaw(SerializeCollection(codex, codexSecond, openCode, openCodeSecond));

        var load = await temp.Store.LoadAsync(CancellationToken.None);

        Assert.False(load.IsReadOnly);
        Assert.Equal(4, load.Accounts.Count);
        Assert.Empty(load.Problems);
        Assert.Null(load.Configuration);
    }

    [Fact]
    public async Task CollectionAtTheThirtyTwoAccountLimitLoadsAndThirtyThreeIsReadOnly()
    {
        using var temp = new AccountStoreTestSupport.TempStore();
        var accounts = Enumerable
            .Range(0, 32)
            .Select(index => temp.CreateConfiguration(index % 2 == 0 ? "codex" : "opencode-go", $"Account {index}"))
            .ToArray();
        temp.WriteRaw(SerializeCollection(accounts));

        var load = await temp.Store.LoadAsync(CancellationToken.None);

        Assert.False(load.IsReadOnly);
        Assert.Equal(32, load.Accounts.Count);

        temp.WriteRaw(SerializeCollection([.. accounts, temp.CreateConfiguration("codex", "Extra")]));
        var overLimit = await temp.Store.LoadAsync(CancellationToken.None);

        Assert.True(overLimit.IsReadOnly);
        Assert.Empty(overLimit.Accounts);
        Assert.Contains(overLimit.Problems, problem =>
            problem.Kind == AccountCollectionProblemKind.AccountLimitExceeded);
    }

    [Fact]
    public async Task AdditionalClaudeRecordsAreStoredIndependently()
    {
        using var temp = new AccountStoreTestSupport.TempStore();
        var first = AccountStoreTestSupport.TempStore.CreateLocalCaptureConfiguration(
            "claude-code",
            Guid.NewGuid().ToString("D"));
        Assert.True((await temp.Store.AddAsync(first, CancellationToken.None)).IsSuccess);
        var second = AccountStoreTestSupport.TempStore.CreateLocalCaptureConfiguration(
            "claude-code",
            Guid.NewGuid().ToString("D"));

        var result = await temp.Store.AddAsync(second, CancellationToken.None);

        Assert.Equal(AccountStoreOutcome.Success, result.Outcome);
        var load = await temp.Store.LoadAsync(CancellationToken.None);
        Assert.Equal(2, load.Accounts.Count);
        Assert.Contains(load.Accounts, account => account.AccountId == first.AccountId);
        Assert.Contains(load.Accounts, account => account.AccountId == second.AccountId);
    }

    [Fact]
    public async Task AdditionalCodexAndOpenCodeAccountsAreStoredIndependently()
    {
        using var temp = new AccountStoreTestSupport.TempStore();
        var first = temp.CreateConfiguration("codex", "First");
        Assert.True((await temp.Store.AddAsync(first, CancellationToken.None)).IsSuccess);

        var second = temp.CreateConfiguration("codex", "Second");
        var third = temp.CreateConfiguration("opencode-go", "Third");
        Assert.True((await temp.Store.AddAsync(second, CancellationToken.None)).IsSuccess);
        Assert.True((await temp.Store.AddAsync(third, CancellationToken.None)).IsSuccess);

        var result = await temp.Store.RemoveAsync(first.AccountId, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var load = await temp.Store.LoadAsync(CancellationToken.None);
        Assert.Equal(2, load.Accounts.Count);
        Assert.DoesNotContain(load.Accounts, account => account.AccountId == first.AccountId);
        Assert.Contains(load.Accounts, account => account.AccountId == second.AccountId);
        Assert.Contains(load.Accounts, account => account.AccountId == third.AccountId);
    }

    [Fact]
    public async Task ThirtyThirdAddIsRejectedWithoutChangingTheCommittedFile()
    {
        using var temp = new AccountStoreTestSupport.TempStore();
        for (var index = 0; index < 32; index++)
        {
            var configuration = temp.CreateConfiguration(
                index % 2 == 0 ? "codex" : "opencode-go",
                $"Account {index}") with
            {
                Enabled = index % 3 != 0,
            };
            Assert.True((await temp.Store.AddAsync(configuration, CancellationToken.None)).IsSuccess);
        }

        var original = temp.ReadRaw();
        var overLimit = await temp.Store.AddAsync(
            temp.CreateConfiguration("codex", "Over limit"),
            CancellationToken.None);

        Assert.Equal(AccountStoreOutcome.LimitReached, overLimit.Outcome);
        Assert.Equal(original, temp.ReadRaw());
        Assert.Equal(32, (await temp.Store.LoadAsync(CancellationToken.None)).Accounts.Count);
    }

    [Fact]
    public async Task ConcurrentStoreInstancesCannotLoseEachOthersAccounts()
    {
        using var temp = new AccountStoreTestSupport.TempStore();
        using var firstStore = new LocalAccountStore(temp.Store.FilePath, TestProviders.Catalog);
        using var secondStore = new LocalAccountStore(temp.Store.FilePath, TestProviders.Catalog);

        var codex = temp.CreateConfiguration("codex", "Codex");
        var openCode = temp.CreateConfiguration("opencode-go", "OpenCode");

        var results = await Task.WhenAll(
            firstStore.AddAsync(codex, CancellationToken.None),
            secondStore.AddAsync(openCode, CancellationToken.None));

        Assert.All(results, result => Assert.True(result.IsSuccess));
        var load = await firstStore.LoadAsync(CancellationToken.None);
        Assert.Equal(2, load.Accounts.Count);
        Assert.Contains(load.Accounts, account => account.ProviderId == "codex");
        Assert.Contains(load.Accounts, account => account.ProviderId == "opencode-go");
    }

    [Fact]
    public async Task FailedPrecommitWriteRetainsThePreviousCommittedFile()
    {
        using var temp = new AccountStoreTestSupport.TempStore();
        var first = temp.CreateConfiguration("codex", "First");
        Assert.True((await temp.Store.AddAsync(first, CancellationToken.None)).IsSuccess);
        var original = temp.ReadRaw();

        using var failing = new LocalAccountStore(
            temp.Store.FilePath,
            TestProviders.Catalog,
            new AccountStoreTestSupport.FailingFileSystem());
        var result = await failing.AddAsync(
            temp.CreateConfiguration("opencode-go", "Second"),
            CancellationToken.None);

        Assert.Equal(AccountStoreOutcome.StorageFailure, result.Outcome);
        Assert.Equal(original, temp.ReadRaw());
    }

    [Fact]
    public async Task AStaleUpdateCannotOverwriteANewerBindingOrAnotherAccount()
    {
        using var temp = new AccountStoreTestSupport.TempStore();
        var first = temp.CreateConfiguration("codex", "First");
        var second = temp.CreateConfiguration("opencode-go", "Second");
        Assert.True((await temp.Store.AddAsync(first, CancellationToken.None)).IsSuccess);
        Assert.True((await temp.Store.AddAsync(second, CancellationToken.None)).IsSuccess);
        var stale = await temp.Store.LoadAsync(CancellationToken.None);
        var staleFirst = stale.Accounts.Single(account => account.AccountId == first.AccountId);

        var rebind = first with
        {
            BindingKeyId = Guid.NewGuid(),
            BindingFingerprint = "BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB=",
        };
        Assert.True((await temp.Store.UpdateAsync(staleFirst, rebind, CancellationToken.None)).IsSuccess);

        var rename = await temp.Store.UpdateAsync(staleFirst with { Alias = "Stale rename" }, CancellationToken.None);
        var staleRemoval = await temp.Store.RemoveAsync(staleFirst, CancellationToken.None);

        Assert.Equal(AccountStoreOutcome.Conflict, rename.Outcome);
        Assert.Equal(AccountStoreOutcome.Conflict, staleRemoval.Outcome);
        var load = await temp.Store.LoadAsync(CancellationToken.None);
        Assert.Equal(2, load.Accounts.Count);
        var persistedFirst = load.Accounts.Single(account => account.AccountId == first.AccountId);
        Assert.Equal(rebind.BindingKeyId, persistedFirst.BindingKeyId);
        Assert.Equal(rebind.BindingFingerprint, persistedFirst.BindingFingerprint);
        Assert.Equal("First", persistedFirst.Alias);
        Assert.Equal("Second", load.Accounts.Single(account => account.AccountId == second.AccountId).Alias);
    }

    [Fact]
    public async Task AnExpectedUpdateStillRejectsAMissingAccount()
    {
        using var temp = new AccountStoreTestSupport.TempStore();
        var missing = temp.CreateConfiguration("codex", "Missing");

        var result = await temp.Store.UpdateAsync(missing, missing with { Alias = "Renamed" }, CancellationToken.None);

        Assert.Equal(AccountStoreOutcome.AccountNotFound, result.Outcome);
    }

    [Fact]
    public async Task UserSuppliedKeyRecordWithoutSecretReferenceIsRejected()
    {
        using var temp = new AccountStoreTestSupport.TempStore();
        var configuration = temp.CreateConfiguration() with
        {
            ProviderId = "opencode-go",
            AuthorizationKind = QuotaAuthorizationKind.UserSuppliedKey,
        };

        var result = await temp.Store.AddAsync(configuration, CancellationToken.None);

        Assert.Equal(AccountStoreOutcome.StorageFailure, result.Outcome);
        Assert.False(temp.Exists);
    }

    private static string SerializeCollection(params AccountConfiguration[] accounts) =>
        JsonSerializer.Serialize(
            new AccountCollectionFile { Version = 3, Accounts = accounts },
            JsonOptions);
}

internal static class AccountStoreTestSupport
{
    internal sealed class TempStore : IDisposable
    {
        internal TempStore()
        {
            Directory = Path.Combine(
                Path.GetTempPath(),
                "BaboJUPulseAccountTests",
                Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(Directory);
            Store = new LocalAccountStore(Path.Combine(Directory, "accounts.json"), TestProviders.Catalog);
        }

        internal string Directory { get; }

        internal LocalAccountStore Store { get; }

        internal bool Exists => File.Exists(Store.FilePath);

        internal AccountConfiguration CreateConfiguration(
            string providerId = "codex",
            string alias = "Work account") =>
            new()
            {
                AccountId = Guid.NewGuid(),
                ProviderId = providerId,
                Alias = alias,
                Enabled = true,
                ProviderSettings = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["executablePath"] = Path.Combine(Directory, "codex.exe"),
                },
                BindingKeyId = Guid.NewGuid(),
                BindingFingerprint = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=",
                AuthorizationKind = QuotaAuthorizationKind.DelegatedProviderLogin,
                LastVerifiedAt = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero),
            };

        internal static AccountConfiguration CreateLocalCaptureConfiguration(
            string providerId,
            string generation) =>
            new()
            {
                AccountId = Guid.NewGuid(),
                ProviderId = providerId,
                Alias = providerId,
                Enabled = true,
                ProviderSettings = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["captureGeneration"] = generation,
                    ["captureContext"] = Guid.NewGuid().ToString("D"),
                },
                BindingKeyId = Guid.NewGuid(),
                BindingFingerprint = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=",
                AuthorizationKind = QuotaAuthorizationKind.LocalCapture,
                LastVerifiedAt = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero),
            };

        internal void WriteRaw(string json) => File.WriteAllText(Store.FilePath, json);

        internal string ReadRaw() => File.ReadAllText(Store.FilePath);

        public void Dispose()
        {
            Store.Dispose();
            try
            {
                System.IO.Directory.Delete(Directory, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    internal sealed class FailingFileSystem : IAccountStoreFileSystem
    {
        private readonly PhysicalAccountStoreFileSystem _inner = PhysicalAccountStoreFileSystem.Instance;

        public Task<AccountFileReadResult> ReadAllTextAsync(
            string path,
            int maximumBytes,
            CancellationToken cancellationToken) =>
            _inner.ReadAllTextAsync(path, maximumBytes, cancellationToken);

        public Task WriteAllTextAsync(string path, string text, CancellationToken cancellationToken) =>
            throw new IOException("Injected precommit write failure.");

        public void MoveReplace(string sourcePath, string destinationPath) =>
            _inner.MoveReplace(sourcePath, destinationPath);

        public void Delete(string path) => _inner.Delete(path);

        public void CreateDirectory(string path) => _inner.CreateDirectory(path);

        public IEnumerable<string> EnumerateOwnedTemporaryFiles(string directory, string fileNamePrefix) =>
            _inner.EnumerateOwnedTemporaryFiles(directory, fileNamePrefix);

        public Task<IDisposable> AcquireExclusiveLeaseAsync(
            string path,
            TimeSpan timeout,
            CancellationToken cancellationToken) =>
            _inner.AcquireExclusiveLeaseAsync(path, timeout, cancellationToken);
    }
}
