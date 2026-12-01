using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class LocalAccountStoreTests
{
    [Fact]
    public async Task MissingFileIsNotCorrupt()
    {
        using var temp = new AccountStoreTestSupport.TempStore();

        var load = await temp.Store.LoadAsync(CancellationToken.None);

        Assert.Null(load.Configuration);
        Assert.False(load.RequiresReconfirmation);
    }

    [Fact]
    public async Task RoundTripPersistsOnlyMinimalConfiguration()
    {
        using var temp = new AccountStoreTestSupport.TempStore();
        await temp.SaveAsync();

        var load = await temp.Store.LoadAsync(CancellationToken.None);
        var configuration = load.Configuration;

        Assert.NotNull(configuration);
        Assert.True(load.RequiresReconfirmation == false);
        Assert.Equal("Work account", configuration.Alias);
        Assert.Equal("codex", configuration.ProviderId);
        Assert.Equal(QuotaAuthorizationKind.DelegatedProviderLogin, configuration.AuthorizationKind);
        Assert.Equal(Path.Combine(temp.Directory, "codex.exe"), configuration.ProviderSettings["executablePath"]);
        Assert.NotEqual(Guid.Empty, configuration.BindingKeyId);
        Assert.False(string.IsNullOrWhiteSpace(configuration.BindingFingerprint));

        var json = temp.ReadRaw();
        Assert.DoesNotContain("person@", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("token", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("userId", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("email", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task OverwriteKeepsTheLatestConfigurationAndNoTemporaryFile()
    {
        using var temp = new AccountStoreTestSupport.TempStore();
        await temp.SaveAsync(alias: "First");
        await temp.SaveAsync(alias: "Second");

        var load = await temp.Store.LoadAsync(CancellationToken.None);

        Assert.Equal("Second", load.Configuration?.Alias);
        Assert.Empty(Directory.GetFiles(temp.Directory, "*.tmp"));
    }

    [Fact]
    public async Task DeleteRemovesTheLocalRecord()
    {
        using var temp = new AccountStoreTestSupport.TempStore();
        await temp.SaveAsync();

        await temp.Store.SaveAsync(null, CancellationToken.None);

        Assert.False(temp.Exists);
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

        await Assert.ThrowsAsync<ArgumentException>(
            () => temp.Store.SaveAsync(configuration, CancellationToken.None));

        temp.WriteRaw(
            """{"version":2,"account":{"accountId":"11111111-1111-1111-1111-111111111111","providerId":"opencode-go","alias":"x","enabled":true,"providerSettings":{},"bindingKeyId":"22222222-2222-2222-2222-222222222222","bindingFingerprint":"abc","authorizationKind":1}}""");
        var load = await temp.Store.LoadAsync(CancellationToken.None);
        Assert.Null(load.Configuration);
        Assert.True(load.RequiresReconfirmation);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("""{"version":99,"account":null}""")]
    [InlineData("""{"version":2,"account":{"accountId":"00000000-0000-0000-0000-000000000000","providerId":"codex","alias":"x","enabled":true,"providerSettings":{},"bindingKeyId":"00000000-0000-0000-0000-000000000000","bindingFingerprint":"","authorizationKind":0}}""")]
    [InlineData("""{"version":2,"account":{"accountId":"11111111-1111-1111-1111-111111111111","providerId":"fake","alias":"x","enabled":true,"providerSettings":{},"bindingKeyId":"22222222-2222-2222-2222-222222222222","bindingFingerprint":"abc"}}""")]
    public async Task CorruptOrUnsupportedLocalStateRequiresReconfirmation(string json)
    {
        using var temp = new AccountStoreTestSupport.TempStore();
        temp.WriteRaw(json);

        var load = await temp.Store.LoadAsync(CancellationToken.None);

        Assert.Null(load.Configuration);
        Assert.True(load.RequiresReconfirmation);
    }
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
            Store = new LocalAccountStore(Path.Combine(Directory, "accounts.json"));
        }

        internal string Directory { get; }

        internal LocalAccountStore Store { get; }

        internal bool Exists => File.Exists(Store.FilePath);

        internal AccountConfiguration CreateConfiguration(string alias = "Work account") =>
            new()
            {
                AccountId = Guid.Parse("11111111-1111-1111-1111-111111111111"),
                ProviderId = "codex",
                Alias = alias,
                Enabled = true,
                ProviderSettings = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["executablePath"] = Path.Combine(Directory, "codex.exe"),
                    ["codexHome"] = Directory,
                },
                BindingKeyId = Guid.Parse("22222222-2222-2222-2222-222222222222"),
                BindingFingerprint = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=",
                AuthorizationKind = QuotaAuthorizationKind.DelegatedProviderLogin,
                LastVerifiedAt = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero),
            };

        internal Task SaveAsync(string alias = "Work account") =>
            Store.SaveAsync(CreateConfiguration(alias), CancellationToken.None);

        internal void WriteRaw(string json) => File.WriteAllText(Store.FilePath, json);

        internal string ReadRaw() => File.ReadAllText(Store.FilePath);

        public void Dispose()
        {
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
}
