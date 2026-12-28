using BaboJUPulse.Core.Presentation.Settings;

namespace BaboJUPulse.Core.Tests;

public sealed class SettingsStartupConfirmationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheOpenWindowAsksBeforeARepair(bool accepts)
    {
        await using var context = await CreateStaleAsync();
        var (window, turn) = await context.OpenWindowAsync();
        var writesWhenAsked = -1;
        window.OnConfirm = _ =>
        {
            writesWhenAsked = context.Startup.WriteCount;
            return accepts;
        };
        Assert.True(window.Draft.Startup.RequestRepair());

        await window.ApplyAsync();

        Assert.Equal(
            [
                "begin busy",
                "confirm Repair",
                accepts ? "end busy: Settings applied." : "end busy: Changes were not applied.",
            ],
            window.Calls);
        Assert.Equal(0, writesWhenAsked);
        Assert.Equal(accepts ? 1 : 0, context.Startup.WriteCount);
        Assert.Empty(context.Windows.ConfirmationsWithoutWindow);
        window.Close();
        await turn;
    }

    [Fact]
    public async Task AChangeWithoutRiskIsNotConfirmed()
    {
        await using var context = await SettingsTestContext.CreateAsync();
        var (window, turn) = await context.OpenWindowAsync();
        Assert.True(window.Draft.Startup.SetEnabled(true));

        await window.ApplyAsync();

        Assert.Equal(["begin busy", "end busy: Settings applied."], window.Calls);
        Assert.Equal(CoordinatorEnvironment.CurrentCommand, context.Startup.Value);
        window.Close();
        await turn;
    }

    [Fact]
    public async Task AWindowThatClosedDuringApplyIsNotAsked()
    {
        await using var context = await CreateStaleAsync();
        var (window, turn) = await context.OpenWindowAsync();
        Assert.True(window.Draft.MoveAccountUp(SettingsTestContext.First));
        Assert.True(window.Draft.Startup.RequestRepair());
        context.Accounts.Hold();
        var apply = window.ApplyAsync();
        await context.Accounts.Entered;

        window.Close();
        await turn;
        context.Accounts.Release();
        await apply;

        Assert.Equal(["begin busy"], window.Calls);
        Assert.Equal([StartupConfirmationRequest.Repair], context.Windows.ConfirmationsWithoutWindow);
    }

    [Fact]
    public async Task AConfirmationAcceptedDuringShutdownCountsAsDeclined()
    {
        await using var context = await CreateStaleAsync();
        using var closeEntered = new ManualResetEventSlim(initialState: false);
        using var closeRelease = new ManualResetEventSlim(initialState: false);
        var (window, turn) = await context.OpenWindowAsync();
        Assert.True(window.Draft.Startup.RequestRepair());

        // The stop has begun but has not canceled the work yet, so only the check after the
        // confirmation can refuse the change.
        context.Windows.BeforeWindowThread = () =>
        {
            closeEntered.Set();
            _ = closeRelease.Wait(SettingsTestContext.Timeout);
        };
        Task<bool>? stop = null;
        window.OnConfirm = _ =>
        {
            stop = Task.Run(() => context.Coordinator.StopAsync(SettingsTestContext.Timeout));
            Assert.True(closeEntered.Wait(SettingsTestContext.Timeout));
            Assert.False(context.Coordinator.LifetimeToken.IsCancellationRequested);
            return true;
        };

        await window.ApplyAsync();

        Assert.Equal(["begin busy", "confirm Repair"], window.Calls);
        Assert.Equal(0, context.Startup.WriteCount);
        closeRelease.Set();
        Assert.NotNull(stop);
        Assert.False(await stop);
        await turn;
    }

    private static Task<SettingsTestContext> CreateStaleAsync() =>
        SettingsTestContext.CreateAsync(new SettingsTestOptions
        {
            Startup = new FakeStartupRegistrationStore { Value = CoordinatorEnvironment.StaleCommand },
        });
}
