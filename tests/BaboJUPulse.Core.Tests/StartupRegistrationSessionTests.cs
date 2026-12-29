using BaboJUPulse.Core.SharedDomain.Startup;

namespace BaboJUPulse.Core.Tests;

public sealed class StartupRegistrationSessionTests
{
    private const string CurrentExecutable = @"C:\Apps\BaboJUPulse\BaboJUPulse.exe";
    private const string CurrentCommand = "\"C:\\Apps\\BaboJUPulse\\BaboJUPulse.exe\"";

    [Fact]
    public async Task ConcurrentSettingsRequestsAdmitOneSessionAndStopRejectsMore()
    {
        var store = new FakeStartupRegistrationStore();
        using var host = CreateHost(store);
        var session = new StartupRegistrationSession(host);

        Assert.True(session.TryBeginSettings());
        Assert.False(session.TryBeginSettings());

        session.EndSettings();
        Assert.True(session.TryBeginSettings());
        session.EndSettings();

        session.Stop();
        Assert.False(session.TryBeginSettings());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => session.ReadAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AResultThatFinishesAfterSettingsTeardownIsNotPresented()
    {
        var store = new FakeStartupRegistrationStore
        {
            BlockVerificationRead = true,
        };
        using var host = CreateHost(store);
        var session = new StartupRegistrationSession(host);
        Assert.True(session.TryBeginSettings());

        var expected = await session.ReadAsync(CancellationToken.None);
        var enable = session.EnableAsync(expected, CancellationToken.None);
        await store.EnteredVerificationRead;
        session.Stop();
        store.ReleaseVerificationRead();
        var result = await enable;

        Assert.Equal(StartupRegistrationOperationOutcome.Canceled, result.Outcome);
        Assert.Equal(CurrentCommand, store.Value);
    }

    [Fact]
    public async Task AStartupReadAndAnEnableShareTheSerializedOperationBoundary()
    {
        var store = new FakeStartupRegistrationStore
        {
            BlockWrites = true,
        };
        using var host = CreateHost(store);
        var session = new StartupRegistrationSession(host);

        var expected = await session.ReadAsync(CancellationToken.None);
        var enable = session.EnableAsync(expected, CancellationToken.None);
        await store.EnteredWrite;
        var read = session.ReadAsync(CancellationToken.None);

        Assert.False(read.IsCompleted);
        store.ReleaseWrite();
        _ = await enable;
        var state = await read;

        Assert.Equal(StartupRegistrationStatus.Registered, state.Status);
        Assert.Equal(1, store.MaximumActiveCalls);
    }

    [Fact]
    public async Task StopPreventsALateCanceledResultFromBeingPublished()
    {
        var store = new FakeStartupRegistrationStore
        {
            BlockWrites = true,
            ObserveCancellation = true,
        };
        using var host = CreateHost(store);
        var session = new StartupRegistrationSession(host);
        Assert.True(session.TryBeginSettings());

        var expected = await session.ReadAsync(CancellationToken.None);
        var enable = Task.Run(() => session.EnableAsync(expected, CancellationToken.None));
        await store.EnteredWrite;
        session.Stop();
        _ = await host.StopAsync(TimeSpan.Zero);
        await store.WriteCancellationObserved;
        store.ReleaseWrite();
        var result = await enable;

        Assert.Equal(StartupRegistrationOperationOutcome.Canceled, result.Outcome);
        Assert.Equal(0, store.WriteCount);
    }

    private static StartupRegistrationOperationHost CreateHost(FakeStartupRegistrationStore store) =>
        new(store, StartupRegistrationCommand.Create(CurrentExecutable));
}
