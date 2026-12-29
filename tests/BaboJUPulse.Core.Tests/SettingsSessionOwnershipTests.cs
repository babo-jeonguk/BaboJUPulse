using BaboJUPulse.Core.Presentation.Settings;
using BaboJUPulse.Core.SharedDomain.Notifications;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;
using BaboJUPulse.Core.SharedDomain.Startup;

namespace BaboJUPulse.Core.Tests;

public sealed class SettingsSessionOwnershipTests
{
    private static readonly string[] HostNames = ["display", "notifications", "startup"];

    [Theory]
    [InlineData("display")]
    [InlineData("notifications")]
    [InlineData("startup")]
    public async Task AStopReachesEveryHostWhileOneStillWorks(string slow)
    {
        // The grace period is too long to end here, so only the hosts decide the result.
        await using var context = new OwnershipContext(slow, TimeSpan.FromHours(1));
        var reads = await context.StartReadsAsync();

        var stop = context.Owner.StopAsync();

        Assert.False(context.Owner.Sessions.Display.IsAccepting);
        Assert.False(context.Owner.Sessions.Notifications.IsAccepting);
        Assert.False(context.Owner.Sessions.Startup.IsAccepting);
        foreach (var (name, read) in reads)
        {
            if (name != slow)
            {
                _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => read)
                    .WaitAsync(SettingsTestContext.Timeout);
            }
        }

        Assert.False(reads[slow].IsCompleted);
        Assert.False(context.Owner.Completion.IsCompleted);
        Assert.False(stop.IsCompleted);

        context.Release();
        Assert.False(await stop.WaitAsync(SettingsTestContext.Timeout));
        await context.Owner.Completion.WaitAsync(SettingsTestContext.Timeout);
        _ = await Record.ExceptionAsync(() => reads[slow]);
    }

    [Fact]
    public async Task AStopReportsAnyHostThatDoesNotEndInTime()
    {
        var results = await Task.WhenAll(
            HostNames.Select(TimesOutAsync));

        Assert.All(results, Assert.True);

        static async Task<bool> TimesOutAsync(string slow)
        {
            await using var context = new OwnershipContext(slow);
            var reads = await context.StartReadsAsync();
            var timedOut = await context.Owner.StopAsync().WaitAsync(SettingsTestContext.Timeout);
            Assert.False(context.Owner.Completion.IsCompleted);
            context.Release();
            await context.Owner.Completion.WaitAsync(SettingsTestContext.Timeout);
            _ = await Record.ExceptionAsync(() => Task.WhenAll(reads.Values));
            return timedOut;
        }
    }

    [Fact]
    public void OnlyAnExecutableThatCannotBeRegisteredHasAFailureMessage()
    {
        using var valid = Create(CoordinatorEnvironment.CurrentExecutable);
        using var missing = Create(null);

        Assert.Null(valid.CurrentExecutableFailureMessage);
        Assert.Equal(
            "The running executable path is unavailable, so startup cannot be registered.",
            missing.CurrentExecutableFailureMessage);

        static SettingsSessionOwnership Create(string? executable) =>
            new(new FakeStartupRegistrationStore(), StartupRegistrationCommand.Create(executable));
    }

    /// <summary>Three hosts whose reads wait. Only the slow one ignores its cancellation.</summary>
    private sealed class OwnershipContext : IAsyncDisposable
    {
        private readonly DisplayPreferencesGatedFileSystem _display;
        private readonly DisplayPreferencesGatedFileSystem _notifications;
        private readonly FakeStartupRegistrationStore _startup;

        internal OwnershipContext(string slow, TimeSpan? shutdownGrace = null)
        {
            _display = Files(slow != "display");
            _notifications = Files(slow != "notifications");
            _startup = new FakeStartupRegistrationStore
            {
                BlockReads = true,
                ObserveCancellation = slow != "startup",
            };
            Owner = new SettingsSessionOwnership(
                _startup,
                StartupRegistrationCommand.Create(CoordinatorEnvironment.CurrentExecutable),
                new DisplayPreferencesStore(SettingsTestStorage.DisplayPath, _display),
                new NotificationPreferencesStore(SettingsTestStorage.NotificationPath, _notifications),
                shutdownGrace);
        }

        internal SettingsSessionOwnership Owner { get; }

        internal async Task<Dictionary<string, Task>> StartReadsAsync()
        {
            var reads = new Dictionary<string, Task>(StringComparer.Ordinal)
            {
                ["display"] = Owner.Sessions.Display.LoadAsync(CancellationToken.None),
                ["notifications"] = Owner.Sessions.Notifications.LoadAsync(CancellationToken.None),
                ["startup"] = Owner.Sessions.Startup.ReadAsync(CancellationToken.None),
            };
            await Task.WhenAll(_display.EnteredRead, _notifications.EnteredRead, _startup.EnteredRead)
                .WaitAsync(SettingsTestContext.Timeout);
            return reads;
        }

        internal void Release()
        {
            _display.ReleaseRead();
            _notifications.ReleaseRead();
            _startup.ReleaseRead();
        }

        public async ValueTask DisposeAsync()
        {
            Release();
            Owner.Dispose();
            await Owner.Completion.WaitAsync(SettingsTestContext.Timeout)
                .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            _notifications.Dispose();
            _display.Dispose();
        }

        private static DisplayPreferencesGatedFileSystem Files(bool observesCancellation) =>
            new(new TestPreferenceFileSystem())
            {
                BlockReads = true,
                ObserveCancellation = observesCancellation,
            };
    }
}
