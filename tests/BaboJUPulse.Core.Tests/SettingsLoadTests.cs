namespace BaboJUPulse.Core.Tests;

public sealed class SettingsLoadTests
{
    [Fact]
    public async Task TheFirstLoadPublishesOnceAndLaterRequestsShareIt()
    {
        using var context = await SettingsTestContext.CreateAsync();
        Assert.Equal([SettingsTestContext.First, SettingsTestContext.Second], context.PopupOrder);

        await context.Coordinator.LoadAsync(CancellationToken.None);
        await context.Coordinator.LoadAsync(CancellationToken.None);
        var (window, turn) = await context.OpenWindowAsync();
        window.Close();
        await turn;

        Assert.Equal([SettingsTestContext.Second, SettingsTestContext.First], context.PopupOrder);
        _ = Assert.Single(context.PublishedNotifications);
        Assert.Empty(context.Messages);
        Assert.False(context.ViewModel.HasPreferencesNotice);
    }

    [Fact]
    public async Task ALoadPublishesOnTheCallersContext()
    {
        using var context = await SettingsTestContext.CreateAsync(
            new SettingsTestOptions { HoldDisplayRead = true });
        var caller = new MarkedSynchronizationContext();
        SynchronizationContext? orderedOn = null;
        SynchronizationContext? publishedOn = null;
        context.ViewModel.AccountList.Items.CollectionChanged +=
            (_, _) => orderedOn = SynchronizationContext.Current;
        context.OnNotificationsPublished = () => publishedOn = SynchronizationContext.Current;

        var load = caller.Start(() => context.Coordinator.LoadAsync(CancellationToken.None));
        await context.DisplayFile.EnteredRead;
        context.DisplayFile.ReleaseRead();
        await load;

        Assert.Same(caller, orderedOn);
        Assert.Same(caller, publishedOn);
    }

    [Fact]
    public async Task ACanceledLoadIsTriedAgain()
    {
        using var context = await SettingsTestContext.CreateAsync(new SettingsTestOptions
        {
            HoldDisplayRead = true,
            DisplayReadObservesCancellation = true,
        });
        using var cancellation = new CancellationTokenSource();

        var load = context.Coordinator.LoadAsync(cancellation.Token);
        await context.DisplayFile.EnteredRead;
        await cancellation.CancelAsync();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => load);
        Assert.Empty(context.PublishedNotifications);

        context.DisplayFile.ReleaseRead();
        await context.Coordinator.LoadAsync(CancellationToken.None);
        Assert.Equal([SettingsTestContext.Second, SettingsTestContext.First], context.PopupOrder);
        _ = Assert.Single(context.PublishedNotifications);
    }

    [Fact]
    public async Task AFailedLoadPropagatesAndIsTriedAgain()
    {
        using var context = await SettingsTestContext.CreateAsync();
        var failure = new TimeoutException("Injected publication failure.");
        context.OnNotificationsPublished = () => throw failure;

        var thrown = await Assert.ThrowsAsync<TimeoutException>(
            () => context.Coordinator.LoadAsync(CancellationToken.None));
        Assert.Same(failure, thrown);

        context.OnNotificationsPublished = null;
        await context.Coordinator.LoadAsync(CancellationToken.None);
        Assert.Equal(2, context.PublishedNotifications.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AStopDuringTheLoadPublishesNothingMore(bool afterDisplay)
    {
        using var context = await SettingsTestContext.CreateAsync(new SettingsTestOptions
        {
            HoldDisplayRead = !afterDisplay,
            HoldNotificationRead = afterDisplay,
        });
        var held = afterDisplay ? context.NotificationFile : context.DisplayFile;
        var load = context.Coordinator.LoadAsync(CancellationToken.None);
        await held.EnteredRead;
        var order = context.PopupOrder;

        Assert.True(await context.Coordinator.StopAsync(TimeSpan.Zero));
        Assert.False(context.Coordinator.Completion.IsCompleted);
        held.ReleaseRead();
        _ = await Record.ExceptionAsync(() => load);

        await context.Coordinator.Completion.WaitAsync(SettingsTestContext.Timeout);
        Assert.Equal(order, context.PopupOrder);
        Assert.Empty(context.PublishedNotifications);
    }

    [Fact]
    public async Task AStoppedCoordinatorRefusesEvenASharedLoad()
    {
        using var context = await SettingsTestContext.CreateAsync();
        await context.Coordinator.LoadAsync(CancellationToken.None);

        Assert.False(await context.Coordinator.StopAsync(SettingsTestContext.Timeout));

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => context.Coordinator.LoadAsync(CancellationToken.None));
    }

    [Fact]
    public async Task UnreadablePreferencesWarnUntilTheirSectionIsSaved()
    {
        using var context = await SettingsTestContext.CreateAsync(
            new SettingsTestOptions { RawPreferences = "{ not json" });
        await context.Coordinator.LoadAsync(CancellationToken.None);
        Assert.True(context.ViewModel.HasPreferencesNotice);
        _ = Assert.Single(context.Messages);

        var (window, turn) = await context.OpenWindowAsync();
        Assert.True(window.Draft.DisplayRecoveryPending);
        Assert.True(window.Draft.NotificationRecoveryPending);
        Assert.Equal(context.ViewModel.PreferencesNotice, window.Draft.DisplayRecoveryMessage);
        Assert.Equal(context.Messages[0], window.Draft.NotificationRecoveryMessage);
        Assert.True(window.Draft.MoveAccountUp(SettingsTestContext.Second));
        await window.ApplyAsync();
        window.Close();
        await turn;
        Assert.False(context.ViewModel.HasPreferencesNotice);

        (window, turn) = await context.OpenWindowAsync();
        Assert.False(window.Draft.DisplayRecoveryPending);
        Assert.True(window.Draft.NotificationRecoveryPending);
        window.Draft.Notifications.SetNotificationsEnabled(true);
        await window.ApplyAsync();
        window.Close();
        await turn;

        (window, turn) = await context.OpenWindowAsync();
        Assert.False(window.Draft.NotificationRecoveryPending);
        Assert.Null(window.Draft.NotificationRecoveryMessage);
        window.Close();
        await turn;
    }
}
