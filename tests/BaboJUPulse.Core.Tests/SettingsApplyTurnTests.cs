using BaboJUPulse.Core.Notifications;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Core.Tests;

public sealed class SettingsApplyTurnTests
{
    private const string Saved = "end busy: Settings applied.";

    [Fact]
    public async Task ApplyFreezesTheWindowBeforeTheFirstWriteAndLeavesItOpen()
    {
        await using var context = await SettingsTestContext.CreateAsync();
        var (window, turn) = await context.OpenWindowAsync();
        var writesAtFreeze = -1;
        var writesBefore = context.Files.WriteAttempts;
        window.OnBeginBusy = () => writesAtFreeze = context.Files.WriteAttempts;
        Stage(window);

        await window.ApplyAsync();

        Assert.Equal(writesBefore, writesAtFreeze);
        Assert.Equal(["begin busy", Saved], window.Calls);
        Assert.False(turn.IsCompleted);
        Assert.False(window.Draft.IsDirty);
        Assert.Equal([SettingsTestContext.First, SettingsTestContext.Second], context.PopupOrder);
        Assert.True(context.PublishedNotifications[^1].IsEnabled);
        window.Close();
        await turn;
        Assert.Equal([SettingsTestContext.First, SettingsTestContext.Second], context.PopupOrder);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ACleanOrInvalidDraftIsNotApplied(bool invalid)
    {
        await using var context = await SettingsTestContext.CreateAsync();
        var (window, turn) = await context.OpenWindowAsync();
        if (invalid)
        {
            window.Draft.Notifications.SetNotificationsEnabled(true);
            window.Draft.Notifications.SetResourceAlertsEnabled(true);
            window.Draft.Notifications.SetThresholdText(NotificationThresholdKind.ResourceHigh, string.Empty);
            Assert.True(window.Draft.IsDirty);
        }

        await window.ApplyAsync();

        Assert.Empty(window.Calls);
        window.Close();
        await turn;
    }

    [Fact]
    public async Task ARefusedFreezeWritesNothingAndTheNextApplyRuns()
    {
        await using var context = await SettingsTestContext.CreateAsync();
        var (window, turn) = await context.OpenWindowAsync();
        Stage(window);
        var writes = context.Files.WriteAttempts;

        window.RefuseBusy = true;
        await window.ApplyAsync();
        Assert.Equal(["begin busy"], window.Calls);
        Assert.Equal(writes, context.Files.WriteAttempts);

        window.RefuseBusy = false;
        await window.ApplyAsync();
        Assert.Equal(["begin busy", "begin busy", Saved], window.Calls);
        window.Close();
        await turn;
    }

    [Fact]
    public async Task ASecondApplyIsIgnoredWhileOneRuns()
    {
        await using var context = await SettingsTestContext.CreateAsync();
        var (window, turn) = await context.OpenWindowAsync();
        Stage(window);
        context.Accounts.Hold();

        var first = window.ApplyAsync();
        await context.Accounts.Entered;
        await window.ApplyAsync();
        Assert.Equal(["begin busy"], window.Calls);
        context.Accounts.Release();
        await first;

        Assert.Equal(["begin busy", Saved], window.Calls);
        window.Close();
        await turn;
    }

    [Fact]
    public async Task AFailedApplyRestoresTheSavedOrderAndKeepsTheDraft()
    {
        await using var context = await SettingsTestContext.CreateAsync();
        var (window, turn) = await context.OpenWindowAsync();
        Stage(window);
        window.Actions.PreviewAccountOrder(window.Draft.AccountOrderIds);
        context.Files.FailWrites = true;

        await window.ApplyAsync();

        Assert.Equal(
            ["begin busy", "end busy: Account order not saved. Notification preferences not saved."],
            window.Calls);
        Assert.Equal([SettingsTestContext.Second, SettingsTestContext.First], context.PopupOrder);
        Assert.True(window.Draft.IsDirty);
        window.Close();
        await turn;
    }

    [Fact]
    public async Task AClosedWindowCannotApply()
    {
        await using var context = await SettingsTestContext.CreateAsync();
        var (closed, turn) = await context.OpenWindowAsync();
        Stage(closed);
        closed.Close();
        await turn;
        await closed.ApplyAsync();

        var (open, openTurn) = await context.OpenWindowAsync();
        await closed.ApplyAsync();

        Assert.Empty(closed.Calls);
        Assert.Empty(open.Calls);
        open.Close();
        await openTurn;
    }

    [Fact]
    public async Task AWindowThatClosesDuringApplyIsNotCalledAgain()
    {
        await using var context = await SettingsTestContext.CreateAsync();
        var (window, turn) = await context.OpenWindowAsync();
        Stage(window);
        context.Accounts.Hold();
        var apply = window.ApplyAsync();
        await context.Accounts.Entered;

        window.Close();
        await turn;
        context.Accounts.Release();
        await apply;

        Assert.Equal(["begin busy"], window.Calls);
        Assert.Equal([SettingsTestContext.First, SettingsTestContext.Second], context.PopupOrder);
    }

    [Fact]
    public async Task AStopDuringApplyWaitsForItWithoutCallingTheWindowAgain()
    {
        await using var context = await SettingsTestContext.CreateAsync();
        var (window, turn) = await context.OpenWindowAsync();
        Stage(window);
        context.Accounts.Hold();
        var apply = window.ApplyAsync();
        await context.Accounts.Entered;

        Assert.True(await context.Coordinator.StopAsync(TimeSpan.Zero));
        await turn;
        await window.ApplyAsync();
        Assert.False(context.Coordinator.Completion.IsCompleted);
        context.Accounts.Release();
        await apply;

        Assert.Equal(["begin busy", "close for shutdown"], window.Calls);
        Assert.Equal([SettingsTestContext.Second, SettingsTestContext.First], context.PopupOrder);
        await context.Coordinator.Completion.WaitAsync(SettingsTestContext.Timeout);
    }

    [Fact]
    public async Task AnUnexpectedFailurePropagatesAndUnfreezesTheWindow()
    {
        await using var context = await SettingsTestContext.CreateAsync();
        var (window, turn) = await context.OpenWindowAsync();
        Stage(window);
        var failure = new TimeoutException("Injected unexpected failure.");
        context.Accounts.Failure = failure;

        Assert.Same(failure, await Assert.ThrowsAsync<TimeoutException>(window.ApplyAsync));
        Assert.Equal(["begin busy", "end busy: "], window.Calls);

        context.Accounts.Failure = null;
        await window.ApplyAsync();
        Assert.Equal(Saved, window.Calls[^1]);
        window.Close();
        await turn;
    }

    private static void Stage(FakeSettingsWindow window)
    {
        Assert.True(window.Draft.MoveAccountUp(SettingsTestContext.First));
        window.Draft.Notifications.SetNotificationsEnabled(true);
        Assert.True(window.Draft.CanApply);
    }
}
