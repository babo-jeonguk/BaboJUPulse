using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

/// <summary>Quota Alerts that read the state of real Account runtimes.</summary>
public sealed class AccountAlertTests
{
    [Fact]
    public async Task EachLowWindowRaisesOneAlertWithoutAnotherRead()
    {
        using var fixture = new AccountAlertFixture();
        await fixture.ActivateAsync();
        var calls = fixture.Provider.Calls;

        Assert.Equal(1, fixture.Evaluate());
        Assert.Equal(1, fixture.EvaluateAfterTheInterval());
        Assert.Equal(0, fixture.EvaluateAfterTheInterval());
        Assert.Equal(calls, fixture.Provider.Calls);
    }

    [Fact]
    public async Task AnExplicitManualAccountRaisesNoAlert()
    {
        using var fixture = new AccountAlertFixture(explicitManual: true);
        await fixture.ActivateAsync();

        Assert.Equal(QuotaRefreshStatus.Ready, fixture.Runtime.GetCurrentState()?.Status);
        Assert.Equal(0, fixture.Evaluate());
    }

    [Fact]
    public async Task AWaitingAlertIsDroppedBeforeTheDisabledStateIsPublished()
    {
        using var fixture = new AccountAlertFixture();
        await fixture.ActivateAsync();
        Assert.Equal(1, fixture.Evaluate());
        var disabled = fixture.Publications.HoldNext(isEnabled: false);
        var stop = Task.Run(fixture.Runtime.StopAsync);
        await disabled.WaitUntilReachedAsync();

        Assert.Equal(0, fixture.EvaluateAfterTheInterval());

        disabled.Release();
        _ = await BoundedWait.ForAsync(stop, "the stop");
        Assert.Equal(0, fixture.EvaluateAfterTheInterval());
    }

    [Fact]
    public async Task ALowResultOvertakenByADisableRaisesNoAlert()
    {
        using var fixture = new AccountAlertFixture();
        var low = fixture.Publications.HoldNext(isEnabled: true);
        var disabled = fixture.Publications.HoldNext(isEnabled: false);
        var activation = fixture.ActivateAsync();
        await low.WaitUntilReachedAsync();
        var stop = Task.Run(fixture.Runtime.StopAsync);
        await RuntimeManualWaits.WaitForDisabledAsync(fixture.Runtime);

        // The low result finishes its publication after the disable, and the disabled state
        // has not been published yet.
        low.Release();
        await disabled.WaitUntilReachedAsync();
        Assert.Equal(0, fixture.Evaluate());

        disabled.Release();
        _ = await BoundedWait.ForAsync(stop, "the stop");
        await activation;
        Assert.Equal(0, fixture.Evaluate());
    }

    [Fact]
    public async Task ARemovedAccountRaisesNoAlertAndItsReplacementStartsFresh()
    {
        using var fixture = new AccountAlertFixture();
        await fixture.ActivateAsync();
        Assert.Equal(1, fixture.Evaluate());

        await fixture.RemoveAsync();
        await fixture.ActivateAsync();
        Assert.Equal(1, fixture.EvaluateAfterTheInterval());

        await fixture.RemoveAsync();
        Assert.Equal(0, fixture.EvaluateAfterTheInterval());
    }
}
