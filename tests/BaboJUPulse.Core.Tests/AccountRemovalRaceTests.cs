using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountRemovalRaceTests
{
    [Theory]
    [InlineData("rebind", false)]
    [InlineData("enable", false)]
    [InlineData("alias", false)]
    [InlineData("disable", true)]
    public async Task ACommandWaitingBehindRemovalReportsTheMissingAccount(string command, bool succeeds)
    {
        using var environment = await AccountRemovalRaceEnvironment.CreateAsync();

        var (removal, waiting) = await environment.RunBehindRemovalAsync(command);

        Assert.True(removal.IsSuccess);
        Assert.Equal(succeeds, waiting.IsSuccess);
        Assert.False(waiting.IsStorageFailure);
        Assert.False(waiting.IsLocalBindingFailure);
        Assert.False(waiting.IsDeferredActivation);
        Assert.Equal(1, environment.ProviderCalls);
        Assert.False(environment.HasRuntime);
        Assert.False(await environment.HasStoredAccountAsync());
    }
}

internal sealed class AccountRemovalRaceEnvironment : IDisposable
{
    private readonly AccountSettingsTestContext _context;
    private readonly QuotaRefreshFakeProvider _provider;
    private readonly QuotaAccountId _accountId;

    private AccountRemovalRaceEnvironment(
        AccountSettingsTestContext context,
        QuotaRefreshFakeProvider provider,
        QuotaAccountId accountId)
    {
        _context = context;
        _provider = provider;
        _accountId = accountId;
    }

    internal static async Task<AccountRemovalRaceEnvironment> CreateAsync()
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
        return new AccountRemovalRaceEnvironment(
            context,
            provider,
            new QuotaAccountId(configuration.AccountId));
    }

    internal int ProviderCalls => _provider.Calls;

    internal bool HasRuntime => _context.Runtimes.TryGet(_accountId, out _);

    internal async Task<bool> HasStoredAccountAsync() =>
        await _context.Binding.LoadAsync() is not null;

    internal async Task<(AccountOperationResult Removal, AccountOperationResult Waiting)>
        RunBehindRemovalAsync(string command)
    {
        var removal = _context.Settings.RemoveAsync(_accountId, CancellationToken.None);
        await WaitForGateAsync();
        var waiting = StartCommand(command);
        Assert.False(waiting.IsCompleted);
        _provider.ReleaseSuccess();

        return (
            await removal.WaitAsync(TimeSpan.FromSeconds(10)),
            await waiting.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    private Task<AccountOperationResult> StartCommand(string command) => command switch
    {
        "rebind" => _context.Enrollment.RebindAsync(
            _accountId,
            AccountBindingTestContext.Input,
            CancellationToken.None),
        "enable" => _context.Settings.EnableAsync(_accountId, CancellationToken.None),
        "disable" => _context.Settings.DisableAsync(_accountId, CancellationToken.None),
        "alias" => _context.Settings.UpdateAliasAsync(_accountId, "Renamed", CancellationToken.None),
        _ => throw new ArgumentOutOfRangeException(nameof(command)),
    };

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
