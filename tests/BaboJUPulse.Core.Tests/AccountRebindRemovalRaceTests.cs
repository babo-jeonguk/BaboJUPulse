using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountRebindRemovalRaceTests
{
    [Fact]
    public async Task RebindWaitingBehindRemovalReturnsExplicitlyWithoutADisposedRuntime()
    {
        var result = await RebindRemovalRaceScenario.RunAsync();

        Assert.True(result.RemovalSucceeded);
        Assert.False(result.RebindSucceeded);
        Assert.True(result.RebindCompleted);
    }
}

internal sealed record RebindRemovalRaceResult(
    bool RemovalSucceeded,
    bool RebindSucceeded,
    bool RebindCompleted);

internal static class RebindRemovalRaceScenario
{
    internal static async Task<RebindRemovalRaceResult> RunAsync()
    {
        using var environment = await RebindRemovalRaceEnvironment.CreateAsync();
        return await environment.ExerciseAsync();
    }
}

internal sealed class RebindRemovalRaceEnvironment : IDisposable
{
    private readonly AccountSettingsTestContext _context;
    private readonly QuotaRefreshFakeProvider _provider;
    private readonly QuotaAccountId _accountId;

    private RebindRemovalRaceEnvironment(
        AccountSettingsTestContext context,
        QuotaRefreshFakeProvider provider,
        QuotaAccountId accountId)
    {
        _context = context;
        _provider = provider;
        _accountId = accountId;
    }

    internal static async Task<RebindRemovalRaceEnvironment> CreateAsync()
    {
        var context = new AccountSettingsTestContext();
        var provider = CreateBlockingProvider();
        context.Composition.ProviderFactory = (_, _) => provider;
        var bind = await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None);
        Assert.True(bind.IsSuccess);
        await provider.WaitForCallsAsync(1);
        var configuration = await context.Binding.LoadAsync();
        Assert.NotNull(configuration);
        return new RebindRemovalRaceEnvironment(
            context,
            provider,
            new QuotaAccountId(configuration.AccountId));
    }

    internal async Task<RebindRemovalRaceResult> ExerciseAsync()
    {
        var removal = _context.Settings.RemoveAsync(_accountId, CancellationToken.None);
        await WaitForGateAsync();
        var rebind = _context.Enrollment.RebindAsync(
            _accountId,
            AccountBindingTestContext.Input,
            CancellationToken.None);
        _provider.ReleaseSuccess();

        var removalResult = await removal.WaitAsync(TimeSpan.FromSeconds(10));
        var rebindResult = await rebind.WaitAsync(TimeSpan.FromSeconds(10));
        return new RebindRemovalRaceResult(
            removalResult.IsSuccess,
            rebindResult.IsSuccess,
            true);
    }

    private async Task WaitForGateAsync()
    {
        for (var attempt = 0; attempt < 500; attempt++)
        {
            if (_context.Runtimes.IsLifecycleGateHeld(_accountId))
            {
                return;
            }

            await Task.Delay(10);
        }

        throw new TimeoutException("The removal lifecycle gate did not become observable.");
    }

    private static QuotaRefreshFakeProvider CreateBlockingProvider()
    {
        var account = ProviderAgnosticActivationData.CreateAccount();
        var provider = new QuotaRefreshFakeProvider(
            account.ProviderId,
            ProviderAgnosticActivationData.CreateObservation(account));
        provider.Blocks();
        return provider;
    }

    public void Dispose() => _context.Dispose();
}
