using BaboJUPulse.Core.Notifications;
using static BaboJUPulse.Core.Tests.NotificationDeliveryHarness;

namespace BaboJUPulse.Core.Tests;

public sealed class NotificationDeliveryStopTests
{
    private static readonly TimeSpan Watchdog = TimeSpan.FromSeconds(30);

    [Fact]
    public void StopIsFinalForEveryOperation()
    {
        var harness = new NotificationDeliveryHarness();
        harness.PublishQuota(First, generation: 1, ("Primary", 95m));

        harness.Delivery.Stop();
        harness.Delivery.Stop();
        harness.PublishQuota(First, generation: 2, ("Primary", 95m));
        harness.PublishCpu(95);
        harness.Delivery.ApplyPreferences(AllAlertsOn());

        Assert.Equal(0, harness.Evaluate());
    }

    [Fact]
    public void StopDuringAdmissionPreventsSubmission()
    {
        var harness = new NotificationDeliveryHarness();
        harness.SustainUntilTheNextEvaluation(() => harness.PublishCpu(95));
        harness.Clock.RunDuringNextAdmission(harness.Delivery.Stop);

        Assert.Equal(0, harness.Evaluate());

        Assert.True(harness.Clock.AdmissionWasRead);
    }

    [Fact]
    public void StopFromInsideTheSinkReturnsAndPreventsTheNextSubmission()
    {
        var harness = new NotificationDeliveryHarness();
        harness.PublishQuota(First, generation: 1, ("Primary", 95m), ("Secondary", 94m));
        harness.Sink.OnPublish = () =>
        {
            harness.Delivery.Stop();
            return NotificationDeliveryResult.Delivered;
        };

        Assert.Equal(1, harness.Evaluate());

        Assert.Equal(0, harness.EvaluateAfter(40));
    }

    [Theory]
    [InlineData("stop")]
    [InlineData("preferences")]
    [InlineData("publication")]
    public async Task AnotherThreadWaitsUntilTheActiveSinkCallReturns(string operation)
    {
        var harness = new NotificationDeliveryHarness();
        harness.PublishQuota(First, generation: 1, ("Primary", 95m), ("Secondary", 94m));
        using var release = new ManualResetEventSlim();
        var entered = NewSignal();
        var calling = NewSignal();
        var sinkReturned = false;
        var sinkThread = 0;
        harness.Sink.OnPublish = () =>
        {
            sinkThread = Environment.CurrentManagedThreadId;
            entered.SetResult();
            Assert.True(release.Wait(Watchdog));
            Volatile.Write(ref sinkReturned, true);
            return NotificationDeliveryResult.Delivered;
        };

        var evaluation = Task.Run(() =>
        {
            harness.Delivery.Evaluate();
            return Environment.CurrentManagedThreadId;
        });
        await entered.Task.WaitAsync(Watchdog);
        var other = Task.Run(() =>
        {
            calling.SetResult();
            Run(harness, operation);
            return Volatile.Read(ref sinkReturned);
        });
        await calling.Task.WaitAsync(Watchdog);
        var finishedEarly = await Task.WhenAny(other, Task.Delay(TimeSpan.FromMilliseconds(200))) == other;
        release.Set();

        Assert.Equal(sinkThread, await evaluation.WaitAsync(Watchdog));
        Assert.True(await other.WaitAsync(Watchdog));
        Assert.False(finishedEarly);
        harness.Sink.OnPublish = () => NotificationDeliveryResult.Delivered;
        Assert.Equal(operation == "stop" ? 0 : 1, harness.EvaluateAfter(30));
    }

    private static void Run(NotificationDeliveryHarness harness, string operation)
    {
        switch (operation)
        {
            case "stop":
                harness.Delivery.Stop();
                break;
            case "preferences":
                harness.Delivery.ApplyPreferences(AllAlertsOn());
                break;
            default:
                harness.PublishCpu(40);
                break;
        }
    }

    private static TaskCompletionSource NewSignal() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);
}
