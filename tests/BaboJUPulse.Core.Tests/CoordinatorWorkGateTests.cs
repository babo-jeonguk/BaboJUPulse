using BaboJUPulse.Core.Presentation;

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
        await Task.Run(() => callbackEntered.Wait(TimeSpan.FromSeconds(5)));
        releaseCallback.Set();
        var timedOut = await stop.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.False(timedOut);
        Assert.True(closeRequested);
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
    public async Task ActiveWorkKeepsCompletionPendingUntilExitAfterStop()
    {
        using var gate = new CoordinatorWorkGate();
        Assert.True(gate.TryEnter());

        var timedOut = await gate.StopAsync(TimeSpan.FromSeconds(1), () => { });
        Assert.True(timedOut);
        Assert.False(gate.Completion.IsCompleted);

        gate.Exit();
        await gate.Completion.WaitAsync(TimeSpan.FromSeconds(5));
    }
}
