using BaboJUPulse.Core.Presentation.Settings;
using BaboJUPulse.Core.SharedDomain.Notifications;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;
using BaboJUPulse.Core.SharedDomain.Startup;

namespace BaboJUPulse.Core.Tests;

public sealed class SettingsWindowSessionsTests
{
    private static readonly Func<bool> NotStopping = () => false;

    [Theory]
    [InlineData("display")]
    [InlineData("notifications")]
    [InlineData("startup")]
    public async Task HeldIndividualSessionSkipsTheTurnAndReleasesOnlyItsOwnPrefix(string held)
    {
        using var context = new WindowSessionsContext();
        Assert.True(await context.TryBeginAsync(held));

        Assert.False(await context.RunTurnAsync());

        foreach (var session in WindowSessionsContext.Names)
        {
            Assert.Equal(session != held, await context.TryBeginAsync(session));
        }

        context.EndAll();
        Assert.True(await context.RunTurnAsync());
    }

    [Fact]
    public async Task AnAdmittedTurnExcludesEveryOtherEntryUntilItEnds()
    {
        using var context = new WindowSessionsContext();
        using var cancellation = new CancellationTokenSource();
        var release = NewSignal();
        var token = CancellationToken.None;

        var turn = context.Sessions.RunIfAdmittedAsync(
            NotStopping,
            async received =>
            {
                token = received;
                await release.Task;
            },
            cancellation.Token);

        Assert.Equal(cancellation.Token, token);
        Assert.False(await context.RunTurnAsync());
        await context.AssertAllBusyAsync();
        Assert.False(turn.IsCompleted);

        release.SetResult();
        await turn;
        await context.AssertAllAvailableAsync();
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    public async Task AStopOrCancellationSeenBeforeAnyAdmissionSkipsTheTurn(int checkpoint, bool cancels)
    {
        using var context = new WindowSessionsContext();
        using var cancellation = new CancellationTokenSource();
        var checks = 0;
        var ran = false;

        await context.Sessions.RunIfAdmittedAsync(
            () =>
            {
                if (++checks != checkpoint)
                {
                    return false;
                }

                if (cancels)
                {
                    cancellation.Cancel();
                }

                return !cancels;
            },
            _ =>
            {
                ran = true;
                return Task.CompletedTask;
            },
            cancellation.Token);

        Assert.False(ran);
        Assert.Equal(checkpoint, checks);
        await context.AssertAllAvailableAsync();
    }

    [Fact]
    public async Task CancelingTheNotificationLoadReleasesTheDisplaySession()
    {
        using var fileSystem = new DisplayPreferencesGatedFileSystem(new TestPreferenceFileSystem())
        {
            BlockReads = true,
            ObserveCancellation = true,
        };
        using var context = new WindowSessionsContext(fileSystem);
        using var cancellation = new CancellationTokenSource();

        var turn = context.RunTurnAsync(cancellation.Token);
        await fileSystem.EnteredRead;
        Assert.False(await context.TryBeginAsync("display"));

        await cancellation.CancelAsync();
        Assert.False(await turn);

        fileSystem.ReleaseRead();
        await context.AssertAllAvailableAsync();
    }

    [Fact]
    public async Task TheTurnRunsInTheContextOfTheCallerAfterAPendingLoad()
    {
        using var fileSystem = new DisplayPreferencesGatedFileSystem(new TestPreferenceFileSystem())
        {
            BlockReads = true,
        };
        using var context = new WindowSessionsContext(fileSystem);
        var caller = new MarkedSynchronizationContext();
        SynchronizationContext? ranIn = null;

        var turn = caller.Start(() => context.Sessions.RunIfAdmittedAsync(
            NotStopping,
            _ =>
            {
                ranIn = SynchronizationContext.Current;
                return Task.CompletedTask;
            },
            CancellationToken.None));
        await fileSystem.EnteredRead;
        Assert.False(turn.IsCompleted);
        fileSystem.ReleaseRead();
        await turn;

        Assert.Same(caller, ranIn);
    }

    [Fact]
    public async Task AnUnexpectedNotificationLoadFailureReleasesTheDisplaySessionAndPropagates()
    {
        var failure = new TimeoutException("Injected unexpected read failure.");
        using var context = new WindowSessionsContext(new ThrowingReadFileSystem(failure));

        var thrown = await Assert.ThrowsAsync<TimeoutException>(() => context.RunTurnAsync());

        Assert.Same(failure, thrown);
        Assert.True(await context.TryBeginAsync("display"));
        Assert.True(await context.TryBeginAsync("startup"));
    }

    [Fact]
    public async Task AThrowingCheckpointAfterTwoAdmissionsReleasesBoth()
    {
        using var context = new WindowSessionsContext();
        var failure = new TimeoutException("Injected checkpoint failure.");
        var checks = 0;

        var thrown = await Assert.ThrowsAsync<TimeoutException>(() =>
            context.Sessions.RunIfAdmittedAsync(
                () => ++checks == 3 ? throw failure : false,
                _ => Task.CompletedTask,
                CancellationToken.None));

        Assert.Same(failure, thrown);
        await context.AssertAllAvailableAsync();
    }

    [Theory]
    [InlineData("throws")]
    [InlineData("faults")]
    [InlineData("cancels")]
    public async Task ATurnThatFailsReleasesEveryAdmission(string ending)
    {
        using var context = new WindowSessionsContext();
        var failure = new TimeoutException("Injected turn failure.");
        var canceled = new OperationCanceledException("Injected turn cancellation.");

        var thrown = await Record.ExceptionAsync(() => context.Sessions.RunIfAdmittedAsync(
            NotStopping,
            _ => ending switch
            {
                "throws" => throw failure,
                "faults" => FailAsync(failure),
                _ => FailAsync(canceled),
            },
            CancellationToken.None));

        Assert.Same(ending == "cancels" ? canceled : failure, thrown);
        await context.AssertAllAvailableAsync();
    }

    [Fact]
    public async Task StoppingDuringATurnRefusesLaterTurnsWithoutEndingTheActiveOne()
    {
        using var context = new WindowSessionsContext();
        var release = NewSignal();
        var turn = context.Sessions.RunIfAdmittedAsync(
            NotStopping,
            _ => release.Task,
            CancellationToken.None);
        Assert.True(context.Sessions.CanContinue(isStopping: false, CancellationToken.None));

        context.Sessions.StopAdmission();

        Assert.False(turn.IsCompleted);
        Assert.False(context.Sessions.CanContinue(isStopping: false, CancellationToken.None));
        Assert.False(context.Sessions.Display.IsAccepting);
        Assert.False(context.Sessions.Notifications.IsAccepting);
        Assert.False(context.Sessions.Startup.IsAccepting);

        release.SetResult();
        await turn;
        Assert.False(await context.RunTurnAsync());
    }

    private static TaskCompletionSource NewSignal() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static async Task FailAsync(Exception exception)
    {
        await Task.Yield();
        throw exception;
    }

    private sealed class WindowSessionsContext : IDisposable
    {
        internal static readonly string[] Names = ["display", "notifications", "startup"];

        private readonly DisplayPreferencesOperationHost _display;
        private readonly NotificationPreferencesOperationHost _notifications;
        private readonly StartupRegistrationOperationHost _startup;

        internal WindowSessionsContext(IPreferenceFileSystem? notificationFileSystem = null)
        {
            _display = new DisplayPreferencesOperationHost(
                new DisplayPreferencesStore("display-preferences.json", new TestPreferenceFileSystem()));
            _notifications = new NotificationPreferencesOperationHost(
                new NotificationPreferencesStore(
                    "notification-preferences.json",
                    notificationFileSystem ?? new TestPreferenceFileSystem()));
            _startup = new StartupRegistrationOperationHost(
                new FakeStartupRegistrationStore(),
                StartupRegistrationCommand.Create(CoordinatorEnvironment.CurrentExecutable));
            Sessions = new SettingsWindowSessions(
                new DisplayPreferencesSessionController(_display),
                new NotificationPreferencesSession(_notifications),
                new StartupRegistrationSession(_startup));
        }

        internal SettingsWindowSessions Sessions { get; }

        internal async Task<bool> RunTurnAsync(CancellationToken cancellationToken = default)
        {
            var ran = false;
            await Sessions.RunIfAdmittedAsync(
                NotStopping,
                _ =>
                {
                    ran = true;
                    return Task.CompletedTask;
                },
                cancellationToken);
            return ran;
        }

        internal Task<bool> TryBeginAsync(string session) => session switch
        {
            "display" => Sessions.Display.TryBeginSettingsAsync(CancellationToken.None),
            "notifications" => Sessions.Notifications.TryBeginSettingsAsync(CancellationToken.None),
            _ => Task.FromResult(Sessions.Startup.TryBeginSettings()),
        };

        internal void EndAll()
        {
            Sessions.Display.EndSettings();
            Sessions.Notifications.EndSettings();
            Sessions.Startup.EndSettings();
        }

        internal async Task AssertAllBusyAsync()
        {
            foreach (var session in Names)
            {
                Assert.False(await TryBeginAsync(session));
            }
        }

        internal async Task AssertAllAvailableAsync()
        {
            foreach (var session in Names)
            {
                Assert.True(await TryBeginAsync(session));
            }

            EndAll();
        }

        public void Dispose()
        {
            _startup.Dispose();
            _notifications.Dispose();
            _display.Dispose();
        }
    }

    private sealed class ThrowingReadFileSystem(Exception failure) : IPreferenceFileSystem
    {
        public Task<PreferenceFileReadResult> ReadAllTextAsync(
            string path,
            int maximumBytes,
            CancellationToken cancellationToken) =>
            Task.FromException<PreferenceFileReadResult>(failure);

        public Task WriteAllTextAsync(string path, string text, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public void MoveReplace(string sourcePath, string destinationPath)
        {
        }

        public void Delete(string path)
        {
        }

        public void CreateDirectory(string path)
        {
        }
    }
}
