namespace BaboJUPulse.Core.Tests;

public sealed class SettingsLoadTests
{
    [Fact]
    public async Task TheFirstLoadPublishesOnceAndLaterRequestsShareIt()
    {
        await using var context = await SettingsTestContext.CreateAsync();
        Assert.Equal([SettingsTestContext.First, SettingsTestContext.Second], context.PopupOrder);

        await context.LoadAsync();
        await context.LoadAsync();
        var (window, turn) = await context.OpenWindowAsync();
        window.Close();
        await turn;

        Assert.Equal([SettingsTestContext.Second, SettingsTestContext.First], context.PopupOrder);
        _ = Assert.Single(context.PublishedNotifications);
        Assert.Empty(context.Messages);
        Assert.False(context.ViewModel.HasPreferencesNotice);
    }

    [Fact]
    public async Task RequestsDuringTheFirstLoadShareItsOnePublication()
    {
        await using var context = await SettingsTestContext.CreateAsync(
            new SettingsTestOptions { RawPreferences = "{ not json", HoldDisplayRead = true });
        var notices = 0;
        context.ViewModel.PropertyChanged += (_, changed) =>
            notices += changed.PropertyName == nameof(context.ViewModel.PreferencesNotice) ? 1 : 0;
        var first = context.LoadAsync();
        await context.DisplayFile.EnteredRead.WaitAsync(SettingsTestContext.Timeout);

        // Both calls return only where they wait, so they have reached the held load.
        var second = context.LoadAsync();
        var turn = await context.RequestWindowAsync();
        Assert.False(second.IsCompleted);
        Assert.False(turn.IsCompleted);
        context.DisplayFile.ReleaseRead();
        await Task.WhenAll(first, second);
        var window = await context.Windows.NextShownAsync();
        window.Close();
        await turn;

        Assert.Equal(1, notices);
        _ = Assert.Single(context.Messages);
        _ = Assert.Single(context.PublishedNotifications);
        Assert.Equal(1, context.DisplayFile.MainReadCount);
        Assert.Equal(1, context.NotificationFile.MainReadCount);
    }

    [Fact]
    public async Task ALoadPublishesOnTheCallersContext()
    {
        await using var context = await SettingsTestContext.CreateAsync(
            new SettingsTestOptions { HoldDisplayRead = true });
        var caller = new MarkedSynchronizationContext();
        SynchronizationContext? orderedOn = null;
        SynchronizationContext? publishedOn = null;
        context.ViewModel.AccountList.Items.CollectionChanged +=
            (_, _) => orderedOn = SynchronizationContext.Current;
        context.OnNotificationsPublished = () => publishedOn = SynchronizationContext.Current;

        var load = caller.Start(() => context.LoadAsync());
        await context.DisplayFile.EnteredRead.WaitAsync(SettingsTestContext.Timeout);
        context.DisplayFile.ReleaseRead();
        await load;

        Assert.Same(caller, orderedOn);
        Assert.Same(caller, publishedOn);
    }

    [Fact]
    public async Task ACanceledLoadIsTriedAgain()
    {
        await using var context = await SettingsTestContext.CreateAsync(new SettingsTestOptions
        {
            HoldDisplayRead = true,
            DisplayReadObservesCancellation = true,
        });
        using var cancellation = new CancellationTokenSource();

        var load = context.LoadAsync(cancellation.Token);
        await context.DisplayFile.EnteredRead.WaitAsync(SettingsTestContext.Timeout);
        await cancellation.CancelAsync();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => load);
        Assert.Empty(context.PublishedNotifications);

        context.DisplayFile.ReleaseRead();
        await context.LoadAsync();
        Assert.Equal([SettingsTestContext.Second, SettingsTestContext.First], context.PopupOrder);
        _ = Assert.Single(context.PublishedNotifications);
    }

    [Fact]
    public async Task AFailedLoadPropagatesAndIsTriedAgain()
    {
        await using var context = await SettingsTestContext.CreateAsync();
        var failure = new TimeoutException("Injected publication failure.");
        context.OnNotificationsPublished = () => throw failure;

        var thrown = await Assert.ThrowsAsync<TimeoutException>(
            () => context.LoadAsync());
        Assert.Same(failure, thrown);

        context.OnNotificationsPublished = null;
        await context.LoadAsync();
        Assert.Equal(2, context.PublishedNotifications.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AStopDuringTheLoadPublishesNothingMore(bool afterDisplay)
    {
        await using var context = await SettingsTestContext.CreateAsync(new SettingsTestOptions
        {
            HoldDisplayRead = !afterDisplay,
            HoldNotificationRead = afterDisplay,
        });
        var held = afterDisplay ? context.NotificationFile : context.DisplayFile;
        var load = context.LoadAsync();
        await held.EnteredRead.WaitAsync(SettingsTestContext.Timeout);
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
        await using var context = await SettingsTestContext.CreateAsync();
        await context.LoadAsync();

        Assert.False(await context.Coordinator.StopAsync(SettingsTestContext.Timeout));

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => context.LoadAsync());
    }

    [Fact]
    public async Task UnreadablePreferencesWarnUntilTheirSectionIsSaved()
    {
        await using var context = await SettingsTestContext.CreateAsync(
            new SettingsTestOptions { RawPreferences = "{ not json" });
        await context.LoadAsync();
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
