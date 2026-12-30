using BaboJUPulse.Core.Providers.Antigravity;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AntigravityLegacyAccountTests : IDisposable
{
    private static readonly Dictionary<string, string> Manual = new(StringComparer.Ordinal)
    {
        [AntigravityManualCliConfiguration.AcquisitionModeKey] = AntigravityManualCliConfiguration.ManualMode,
        [AntigravityManualCliConfiguration.ExecutablePathKey] = AntigravityManualProviderTests.ExecutablePath,
    };

    private static readonly Dictionary<string, string> Passive = new(StringComparer.Ordinal)
    {
        ["intendedEmail"] = "developer@example.com",
    };

    private readonly AntigravityLegacyAccountFixture _fixture = new();

    [Fact]
    public async Task ASavedPassiveAccountAsksToBeAddedAgain()
    {
        var legacy = await _fixture.SaveAsync();
        using var manager = _fixture.CreateManager();

        _ = await manager.LoadAsync(CancellationToken.None);

        Assert.True(manager.TryReadQuotaState(legacy, out var state));
        Assert.NotNull(state);
        Assert.Equal(QuotaRefreshStatus.ContextUnavailable, state.Status);
        Assert.False(manager.TryRequestRefresh(legacy, QuotaRefreshTrigger.Manual));
        Assert.Contains("Remove it and add it again", Assert.Single(_fixture.Messages), StringComparison.Ordinal);

        var row = TestProviders.Row(legacy);
        row.Update(state, isEnabled: true);
        Assert.Equal("Re-add account", row.StatusText);
        Assert.Contains("Remove this account and add it again", row.TooltipText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASavedPassiveAccountKeepsTheOnlySlotUntilItIsRemoved()
    {
        var legacy = await _fixture.SaveAsync();
        using var manager = _fixture.CreateManager();
        _ = await manager.LoadAsync(CancellationToken.None);

        Assert.False(await AntigravityLegacyAccountFixture.AddAsync(manager, Manual));

        Assert.True((await manager.RemoveAsync(legacy, CancellationToken.None)).IsSuccess);
        Assert.True(await AntigravityLegacyAccountFixture.AddAsync(manager, Manual));

        var added = Assert.Single(await _fixture.SavedAccountsAsync());
        Assert.NotEqual(legacy.Value, added.AccountId);
        Assert.Equal(QuotaAuthorizationKind.DelegatedProviderLogin, added.AuthorizationKind);
    }

    [Fact]
    public async Task ADisabledPassiveAccountKeepsTheOnlySlotUntilItIsRemoved()
    {
        var legacy = await _fixture.SaveAsync(enabled: false);
        using var manager = _fixture.CreateManager();
        _ = await manager.LoadAsync(CancellationToken.None);

        Assert.False(await AntigravityLegacyAccountFixture.AddAsync(manager, Manual));

        Assert.True((await manager.RemoveAsync(legacy, CancellationToken.None)).IsSuccess);
        Assert.False(Directory.Exists(_fixture.Capture.Paths.GenerationDirectory));
        Assert.True(await AntigravityLegacyAccountFixture.AddAsync(manager, Manual));
    }

    [Fact]
    public async Task AFailedCleanupKeepsTheAccountForAnotherTry()
    {
        var legacy = await _fixture.SaveAsync();
        _fixture.Capture.Write(markerContext: Guid.NewGuid());
        using var manager = _fixture.CreateManager();
        _ = await manager.LoadAsync(CancellationToken.None);

        Assert.True((await manager.RemoveAsync(legacy, CancellationToken.None)).IsCleanupIncomplete);
        Assert.True(File.Exists(_fixture.Capture.Paths.SnapshotPath));
        Assert.Equal(legacy.Value, Assert.Single(await _fixture.SavedAccountsAsync()).AccountId);

        _fixture.Capture.Write();
        Assert.True((await manager.RemoveAsync(legacy, CancellationToken.None)).IsSuccess);
        Assert.False(Directory.Exists(_fixture.Capture.Paths.GenerationDirectory));
    }

    [Fact]
    public async Task ThePassiveSourceCannotBeAddedAnyMore()
    {
        using var manager = _fixture.CreateManager();

        Assert.False(await AntigravityLegacyAccountFixture.AddAsync(manager, Passive));

        Assert.Empty(await _fixture.SavedAccountsAsync());
        Assert.False(Directory.Exists(_fixture.CaptureRoot));
    }

    public void Dispose() => _fixture.Dispose();
}
