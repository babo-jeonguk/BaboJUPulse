using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Startup;

namespace BaboJUPulse.Core.Tests;

public sealed class SettingsWindowTests
{
    [Fact]
    public async Task ARepeatedRequestFocusesTheOpenWindowUntilItCloses()
    {
        await using var context = await SettingsTestContext.CreateAsync();
        var (first, turn) = await context.OpenWindowAsync();

        await context.OpenAsync();
        Assert.Equal(["focus"], first.Calls);
        Assert.Equal(1, context.Windows.Offered);

        first.Close();
        await turn;
        var (second, secondTurn) = await context.OpenWindowAsync();
        await context.OpenAsync();
        Assert.Equal(["focus"], first.Calls);
        Assert.Equal(["focus"], second.Calls);
        second.Close();
        await secondTurn;
    }

    [Fact]
    public async Task ARequestWhileTheWindowIsPreparedOpensNoSecondOne()
    {
        await using var context = await SettingsTestContext.CreateAsync();
        context.Accounts.Hold();
        var turn = context.OpenAsync();
        await context.Accounts.Entered;

        await context.OpenAsync();
        Assert.False(turn.IsCompleted);
        context.Accounts.Release();
        var window = await context.Windows.NextShownAsync();
        window.Close();
        await turn;

        Assert.Equal(1, context.Windows.Offered);
        Assert.Empty(window.Calls);
    }

    [Fact]
    public async Task FocusingTheWindowDoesNotBlockAStop()
    {
        await using var context = await SettingsTestContext.CreateAsync();
        var (window, turn) = await context.OpenWindowAsync();
        using var closing = new ManualResetEventSlim(initialState: false);
        var closedDuringFocus = false;
        context.Windows.BeforeWindowThread = closing.Set;
        Task<bool>? stop = null;
        window.OnFocus = () =>
        {
            stop = Task.Run(() => context.Coordinator.StopAsync(SettingsTestContext.Timeout));
            closedDuringFocus = closing.Wait(SettingsTestContext.Timeout);
        };

        await context.OpenAsync();

        Assert.True(closedDuringFocus);
        Assert.NotNull(stop);
        Assert.False(await stop);
        await turn;
    }

    [Fact]
    public async Task UnreadableAccountsShowANoticeAndDisableOnlyTheirSection()
    {
        await using var context = await SettingsTestContext.CreateAsync();
        context.Accounts.Failure = new IOException("Injected account read failure.");

        var (window, turn) = await context.OpenWindowAsync();
        window.Close();
        await turn;

        Assert.False(window.Draft.AccountSectionAvailable);
        Assert.Equal(StartupRegistrationStatus.Absent, window.Draft.Startup.Status);
        Assert.Equal(
            "Configured accounts could not be read for the settings order list.",
            context.ViewModel.QuotaNoticeText);
    }

    [Fact]
    public async Task AnUnexpectedAccountFailurePropagatesAndTheNextRequestOpens()
    {
        await using var context = await SettingsTestContext.CreateAsync();
        var failure = new TimeoutException("Injected unexpected failure.");
        context.Accounts.Failure = failure;

        Assert.Same(failure, await Assert.ThrowsAsync<TimeoutException>(() => context.OpenAsync()));
        Assert.Equal(0, context.Windows.Offered);

        context.Accounts.Failure = null;
        var (window, turn) = await context.OpenWindowAsync();
        window.Close();
        await turn;
    }

    [Fact]
    public async Task AnUnreadableStartupStateOpensTheWindowWithThatStateUnavailable()
    {
        await using var context = await SettingsTestContext.CreateAsync(new SettingsTestOptions
        {
            Startup = new FakeStartupRegistrationStore
            {
                ReadFailure = StartupRegistrationFailure.StorageFailure,
            },
        });

        var (window, turn) = await context.OpenWindowAsync();
        window.Close();
        await turn;

        Assert.Equal(StartupRegistrationStatus.Unavailable, window.Draft.Startup.Status);
        Assert.True(window.Draft.AccountSectionAvailable);
        Assert.False(context.ViewModel.HasQuotaNotice);
    }

    [Theory]
    [InlineData(CoordinatorEnvironment.CurrentExecutable, true)]
    [InlineData("relative.exe", false)]
    public async Task TheWindowKnowsWhetherThisExecutableCanBeRegistered(string executable, bool canEnable)
    {
        await using var context = await SettingsTestContext.CreateAsync(
            new SettingsTestOptions { Executable = executable });

        var (window, turn) = await context.OpenWindowAsync();
        window.Close();
        await turn;

        Assert.Equal(canEnable, window.Draft.Startup.SetEnabled(true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ACancellationOrStopWhilePreparingShowsNoWindow(bool stops)
    {
        await using var context = await SettingsTestContext.CreateAsync();
        using var cancellation = new CancellationTokenSource();
        context.Accounts.Hold();
        var turn = context.OpenAsync(cancellation.Token);
        await context.Accounts.Entered;

        if (stops)
        {
            Assert.True(await context.Coordinator.StopAsync(TimeSpan.Zero));
        }
        else
        {
            await cancellation.CancelAsync();
        }

        context.Accounts.Release();
        await turn;
        Assert.Equal(0, context.Windows.Offered);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AStopWhileTheWindowIsCreatedKeepsItHidden(bool stopsOnlySessions)
    {
        await using var context = await SettingsTestContext.CreateAsync();
        context.Windows.BeforeOffer = stopsOnlySessions
            ? context.StopSessions
            : () => _ = context.Coordinator.StopAsync(TimeSpan.Zero);

        await context.OpenAsync();

        Assert.Equal(1, context.Windows.Offered);
        Assert.Equal(0, context.Windows.Shown);
        await context.OpenAsync();
        Assert.Equal(1, context.Windows.Offered);
    }

    [Fact]
    public async Task TheWindowOpensOnTheCallersContext()
    {
        await using var context = await SettingsTestContext.CreateAsync(
            new SettingsTestOptions { HoldDisplayRead = true });
        context.Accounts.Hold();
        var caller = new MarkedSynchronizationContext();

        var turn = caller.Start(() => context.Coordinator.OpenSettingsAsync(CancellationToken.None));
        await context.DisplayFile.EnteredRead.WaitAsync(SettingsTestContext.Timeout);
        context.DisplayFile.ReleaseRead();
        await context.Accounts.Entered;
        context.Accounts.Release();
        var window = await context.Windows.NextShownAsync();
        window.Close();
        await turn.WaitAsync(SettingsTestContext.Timeout);

        Assert.Same(caller, context.Windows.ShowContext);
    }
}
