using System.Text.Json;
using System.Text.Json.Serialization;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountCollectionMigrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    [Fact]
    public async Task VersionTwoRecordsForEveryAuthorizationModelMigrateWithoutLoss()
    {
        using var temp = new AccountStoreTestSupport.TempStore();
        foreach (var model in CreateModels(temp))
        {
            var load = await MigrateAsync(temp, model);
            AssertMigrated(model, load);
        }
    }

    private static AccountConfiguration[] CreateModels(AccountStoreTestSupport.TempStore temp)
    {
        var codex = temp.CreateConfiguration("codex", "Codex") with
        {
            Enabled = false,
            LastVerifiedAt = new DateTimeOffset(2026, 2, 3, 4, 5, 6, TimeSpan.Zero),
        };
        codex = codex with
        {
            PendingCleanupTargets =
            [
                AccountKeyTarget.Create(codex.ProviderId, codex.AccountId, codex.BindingKeyId),
            ],
        };
        return
        [
            codex,
            CreateKeyModel(temp),
            CreateCaptureModel(temp, "claude-code", "Claude"),
            CreateCaptureModel(temp, "antigravity", "Antigravity"),
        ];
    }

    private static AccountConfiguration CreateKeyModel(AccountStoreTestSupport.TempStore temp) =>
        temp.CreateConfiguration("opencode-go", "OpenCode") with
        {
            AuthorizationKind = QuotaAuthorizationKind.UserSuppliedKey,
            ProviderSecretKeyId = Guid.NewGuid(),
            ProviderSettings = new Dictionary<string, string>(StringComparer.Ordinal),
        };

    private static AccountConfiguration CreateCaptureModel(
        AccountStoreTestSupport.TempStore temp,
        string providerId,
        string alias) =>
        temp.CreateConfiguration(providerId, alias) with
        {
            AuthorizationKind = QuotaAuthorizationKind.LocalCapture,
            ProviderSettings = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["captureGeneration"] = Guid.NewGuid().ToString("D"),
                ["captureContext"] = Guid.NewGuid().ToString("D"),
            },
        };

    private static async Task<LocalAccountLoadResult> MigrateAsync(
        AccountStoreTestSupport.TempStore temp,
        AccountConfiguration model)
    {
        temp.WriteRaw(JsonSerializer.Serialize(
            new AccountConfigurationFile { Version = 2, Account = model },
            JsonOptions));
        return await temp.Store.LoadAsync(CancellationToken.None);
    }

    private static void AssertMigrated(
        AccountConfiguration model,
        LocalAccountLoadResult load)
    {
        Assert.False(load.IsReadOnly);
        Assert.True(load.IsLegacyVersion2);
        Assert.Equal(model.AccountId, load.Configuration?.AccountId);
        Assert.Equal(model.ProviderId, load.Configuration?.ProviderId);
        Assert.Equal(model.Alias, load.Configuration?.Alias);
        Assert.Equal(model.AuthorizationKind, load.Configuration?.AuthorizationKind);
        Assert.Equal(model.BindingKeyId, load.Configuration?.BindingKeyId);
        Assert.Equal(model.BindingFingerprint, load.Configuration?.BindingFingerprint);
        Assert.Equal(model.ProviderSecretKeyId, load.Configuration?.ProviderSecretKeyId);
        Assert.Equal(model.ProviderSettings, load.Configuration?.ProviderSettings);
        Assert.Equal(model.Enabled, load.Configuration?.Enabled);
        Assert.Equal(model.PendingCleanupTargets, load.Configuration?.PendingCleanupTargets);
        Assert.Equal(model.LastVerifiedAt, load.Configuration?.LastVerifiedAt);
    }
}
