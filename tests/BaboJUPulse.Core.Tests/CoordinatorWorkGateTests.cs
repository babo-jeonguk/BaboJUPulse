using BaboJUPulse.Core.Presentation.Settings;

namespace BaboJUPulse.Core.Tests;

public sealed class CoordinatorWorkGateTests
{
    [Fact]
    public async Task ZeroWorkStopCompletesWithoutExitOrDisposeWhileCancellationRuns()
    {
        using var gate = new CoordinatorWorkGate();
        using var callbackEntered = new ManualResetEventSlim(initialState: false);
        using var releaseCallback = new ManualResetEventSlim(initialState: false);
        using var registration = gate.Token.Register(() =>
        {
            callbackEntered.Set();
            _ = releaseCallback.Wait(TimeSpan.FromSeconds(5));
        });
        var closeRequested = false;

        var stop = Task.Run(() => gate.StopAsync(
            TimeSpan.FromSeconds(5),
            () => closeRequested = true));
        Assert.True(await Task.Run(() => callbackEntered.Wait(TimeSpan.FromSeconds(5))));
        Assert.False(gate.Completion.IsCompleted);
        releaseCallback.Set();
        var timedOut = await stop.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.False(timedOut);
        Assert.True(closeRequested);
        await gate.Completion.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task DisposeFirstKeepsDrainageIncompleteUntilGatedCancellationCallbackReleases()
    {
        using var gate = new CoordinatorWorkGate();
        using var callbackEntered = new ManualResetEventSlim(initialState: false);
        using var releaseCallback = new ManualResetEventSlim(initialState: false);
        using var registration = gate.Token.Register(() =>
        {
            callbackEntered.Set();
            _ = releaseCallback.Wait(TimeSpan.FromSeconds(5));
        });

        var dispose = Task.Run(gate.Dispose);
        Assert.True(await Task.Run(() => callbackEntered.Wait(TimeSpan.FromSeconds(5))));
        Assert.False(gate.Completion.IsCompleted);
        releaseCallback.Set();
        await dispose.WaitAsync(TimeSpan.FromSeconds(5));
        await gate.Completion.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task StopDisposeOverlapBeforeCancellationPublicationStaysIncompleteUntilReleased()
    {
        using var gate = new CoordinatorWorkGate();
        using var closeEntered = new ManualResetEventSlim(initialState: false);
        using var releaseClose = new ManualResetEventSlim(initialState: false);
        using var callbackEntered = new ManualResetEventSlim(initialState: false);
        using var releaseCallback = new ManualResetEventSlim(initialState: false);
        using var registration = gate.Token.Register(() =>
        {
            callbackEntered.Set();
            _ = releaseCallback.Wait(TimeSpan.FromSeconds(5));
        });

        var stop = Task.Run(() => gate.StopAsync(
            TimeSpan.FromSeconds(5),
            () =>
            {
                closeEntered.Set();
                _ = releaseClose.Wait(TimeSpan.FromSeconds(5));
            }));
        Assert.True(await Task.Run(() => closeEntered.Wait(TimeSpan.FromSeconds(5))));
        gate.Dispose();
        Assert.False(gate.Completion.IsCompleted);
        Assert.False(callbackEntered.IsSet);

        releaseClose.Set();
        Assert.True(await Task.Run(() => callbackEntered.Wait(TimeSpan.FromSeconds(5))));
        Assert.False(gate.Completion.IsCompleted);
        releaseCallback.Set();
        var timedOut = await stop.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.False(timedOut);
        await gate.Completion.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task RequestCloseFailureStillStartsCancellationAndSecondStopCompletes()
    {
        using var gate = new CoordinatorWorkGate();
        var callbackRan = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = gate.Token.Register(() => callbackRan.TrySetResult());

        _ = await Assert.ThrowsAsync<InvalidOperationException>(
            () => gate.StopAsync(
                TimeSpan.FromSeconds(1),
                () => throw new InvalidOperationException("close failed")));
        await callbackRan.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var timedOut = await gate.StopAsync(TimeSpan.FromSeconds(1), () => { });
        Assert.False(timedOut);
        await gate.Completion.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task CancellationCallbackFailureStillCompletesDrainageAndCleanup()
    {
        using var gate = new CoordinatorWorkGate();
        using var registration = gate.Token.Register(
            () => throw new InvalidOperationException("callback failed"));

        var exception = await Record.ExceptionAsync(async () =>
            await Task.Run(gate.Dispose).WaitAsync(TimeSpan.FromSeconds(5)));

        Assert.Null(exception);
        await gate.Completion.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task TheGracePeriodIncludesTheTimeToRequestTheClose()
    {
        var clock = new ManualTimeProvider(DateTimeOffset.UnixEpoch);
        var grace = TimeSpan.FromHours(1);
        using var gate = new CoordinatorWorkGate(clock);
        Assert.True(gate.TryEnter());

        var stop = gate.StopAsync(grace, () => clock.Advance(grace));

        Assert.True(await stop.WaitAsync(TimeSpan.FromSeconds(5)));
        gate.Exit();
    }

    [Fact]
    public async Task TheLifetimeSourceIsReleasedOnlyAfterTheLastWorkEnds()
    {
        var gate = new CoordinatorWorkGate();
        Assert.True(gate.TryEnter());
        gate.Dispose();
        Assert.True(gate.Token.CanBeCanceled);

        gate.Exit();

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (Record.Exception(() => gate.Token) is null)
        {
            timeout.Token.ThrowIfCancellationRequested();
            await Task.Yield();
        }

        _ = Assert.Throws<ObjectDisposedException>(() => gate.Token);
    }

    [Fact]
    public async Task ActiveWorkKeepsCompletionPendingUntilExitAfterStop()
    {
        using var gate = new CoordinatorWorkGate();
        Assert.True(gate.TryEnter());

        var timedOut = await gate.StopAsync(TimeSpan.FromSeconds(1), () => { })
            .WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(timedOut);
        Assert.False(gate.Completion.IsCompleted);

        gate.Exit();
        await gate.Completion.WaitAsync(TimeSpan.FromSeconds(5));
    }
}
