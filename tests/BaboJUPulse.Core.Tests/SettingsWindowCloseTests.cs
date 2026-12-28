namespace BaboJUPulse.Core.Tests;

public sealed class SettingsWindowCloseTests
{
    [Fact]
    public async Task ShutdownRestoresTheOrderBeforeItClosesTheWindow()
    {
        await using var context = await SettingsTestContext.CreateAsync();
        var (window, turn) = await context.OpenWindowAsync();
        window.Actions.PreviewAccountOrder([SettingsTestContext.First, SettingsTestContext.Second]);
        Assert.Equal([SettingsTestContext.First, SettingsTestContext.Second], context.PopupOrder);
        IReadOnlyList<Guid> orderAtClose = [];
        window.OnCloseForShutdown = () => orderAtClose = context.PopupOrder;
        Assert.False(window.Actions.IsStopping());

        Assert.False(await context.Coordinator.StopAsync(SettingsTestContext.Timeout));
        await turn;

        Assert.Equal(["close for shutdown"], window.Calls);
        Assert.Equal([SettingsTestContext.Second, SettingsTestContext.First], orderAtClose);
        Assert.True(window.Actions.IsStopping());
        await context.Coordinator.Completion.WaitAsync(SettingsTestContext.Timeout);
    }

    [Fact]
    public async Task ClosingTheWindowRestoresTheSavedOrder()
    {
        await using var context = await SettingsTestContext.CreateAsync();
        var (window, turn) = await context.OpenWindowAsync();
        window.Actions.PreviewAccountOrder([SettingsTestContext.First, SettingsTestContext.Second]);

        window.Close();
        await turn;

        Assert.False(context.ViewModel.AccountList.HasAccountOrderPreview);
        Assert.Equal([SettingsTestContext.Second, SettingsTestContext.First], context.PopupOrder);
    }

    [Fact]
    public async Task DisposingClosesTheOpenWindowAndRefusesLaterRequests()
    {
        await using var context = await SettingsTestContext.CreateAsync();
        var (window, turn) = await context.OpenWindowAsync();

        context.Coordinator.Dispose();
        await turn;

        Assert.Equal(["close for shutdown"], window.Calls);
        await context.OpenAsync();
        Assert.Equal(1, context.Windows.Offered);
    }
}
