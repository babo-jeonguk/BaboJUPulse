using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

/// <summary>Claude Code accounts through the shared account services and a fake Claude Code.</summary>
public sealed class ClaudeCodeAccountTests : IDisposable
{
    private readonly ClaudeCodeTestChild _first = new();
    private readonly ClaudeCodeTestChild _second = new();
    private readonly ClaudeCodeAccountFixture _fixture = new();

    [Fact]
    public async Task TwoFoldersAreTwoAccountsThatStillReadAfterARestart()
    {
        using (var app = _fixture.StartApp())
        {
            Assert.Null(await app.AddAsync(_first.Folder));
            Assert.Null(await app.AddAsync(_second.Folder));
            Assert.Equal(QuotaFailureKind.DuplicateContext, await app.AddAsync(_first.Folder));
        }

        using var restarted = _fixture.StartApp();
        var accounts = await restarted.LoadAsync();

        Assert.Equal(2, accounts.Count);
        foreach (var account in accounts)
        {
            await restarted.WaitForAsync(account, QuotaRefreshStatus.Ready);
        }

        Assert.Empty(_fixture.Messages);
    }

    [Fact]
    public async Task AnAccountFromAnEarlierReleaseWaitsForRemovalAndItsFolderCanBeAddedAgain()
    {
        var (legacy, captureDirectory) = await _fixture.SaveLegacyAsync(_first.Folder);
        using var app = _fixture.StartApp();

        Assert.Equal([legacy], await app.LoadAsync());
        await app.WaitForAsync(legacy, QuotaRefreshStatus.ContextUnavailable);
        Assert.Single(_fixture.Messages);
        Assert.Equal(0, _first.Starts);

        Assert.True(await app.RemoveAsync(legacy));
        Assert.Null(await app.AddAsync(_first.Folder));

        Assert.False(Directory.Exists(captureDirectory));
        var added = Assert.Single(await _fixture.SavedAccountsAsync());
        Assert.NotEqual(legacy, added);
        await app.WaitForAsync(added, QuotaRefreshStatus.Ready);
    }

    public void Dispose()
    {
        _fixture.Dispose();
        _first.Dispose();
        _second.Dispose();
    }
}
