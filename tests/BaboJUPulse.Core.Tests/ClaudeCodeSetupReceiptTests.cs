using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeSetupReceiptTests : ClaudeCodeCaptureTestBase
{
    [Fact]
    public async Task ReportsWaitingUntilTheFirstPayloadEvenWithoutQuotaWindows()
    {
        var (store, generation, context) = CreateStoreWithEnrollment(Start);
        Assert.Equal(PassiveReceiptStatus.Waiting, Read(generation, context));

        await ForwardAsync(store, generation, context, """{ "session_id": "session-a" }""");

        Assert.Equal(PassiveReceiptStatus.Received, Read(generation, context));
    }

    [Fact]
    public void ReportsConflictingSessions()
    {
        var (store, generation, context) = CreateStoreWithEnrollment(Start);
        Assert.True(store.Write(generation, context, Payload(10, 20), Start));
        Assert.True(store.Write(generation, context, Payload(30, 40, "session-b"), Start.AddMinutes(1)));

        Assert.Equal(PassiveReceiptStatus.Conflict, Read(generation, context));
    }

    [Fact]
    public void AnotherContextOrInvalidMetadataIsNeverReceived()
    {
        var (store, generation, context) = CreateStoreWithEnrollment(Start);
        Assert.True(store.Write(generation, context, Payload(10, 20), Start));
        var reader = new ClaudeCodeSetupReceiptReader(new ManualTimeProvider(Start), Root);

        Assert.Equal(PassiveReceiptStatus.Unavailable, Read(generation, Guid.NewGuid()));
        Assert.Equal(PassiveReceiptStatus.Unavailable, reader.Read("generation-1", context.ToString("D")));
        Assert.Equal(PassiveReceiptStatus.Waiting, Read(Guid.NewGuid(), context));
    }

    [Fact]
    public async Task WatchRepeatsAfterEachIntervalAndStopsAtTheFirstReceipt()
    {
        var clock = new ManualTimeProvider(Start);
        var reports = new ReportQueue();
        var statuses = new Queue<PassiveReceiptStatus>(
            [PassiveReceiptStatus.Waiting, PassiveReceiptStatus.Conflict, PassiveReceiptStatus.Received]);
        var inspections = 0;

        var watcher = new ClaudeCodeSetupWatch();
        var watch = watcher.StartAsync(
            statuses.Dequeue,
            () =>
            {
                inspections++;
                return ClaudeCodeSettingsState.NoStatusLine;
            },
            reports.Add,
            clock);

        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, ClaudeCodeSettingsState.NoStatusLine),
            await reports.NextAsync());
        await AdvanceToNextReadAsync(clock);
        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Conflict, ClaudeCodeSettingsState.NoStatusLine),
            await reports.NextAsync());
        await AdvanceToNextReadAsync(clock);
        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Received, SettingsState: null),
            await reports.NextAsync());
        await watch.WaitAsync(Timeout);
        Assert.Empty(statuses);
        Assert.Equal(2, inspections);
        watcher.Stop();
    }

    [Fact]
    public async Task AReceiptEndsTheWatchWithoutInspectingTheFile()
    {
        var reports = new ReportQueue();
        var inspections = 0;
        var watcher = new ClaudeCodeSetupWatch();

        await watcher.StartAsync(
            () => PassiveReceiptStatus.Received,
            () =>
            {
                inspections++;
                return ClaudeCodeSettingsState.CurrentCommand;
            },
            reports.Add,
            new ManualTimeProvider(Start));

        Assert.Equal(0, inspections);
        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Received, SettingsState: null),
            await reports.NextAsync());
    }

    [Fact]
    public async Task WithoutADeclaredFolderTheSampleCarriesNoSettingsState()
    {
        var clock = new ManualTimeProvider(Start);
        var reports = new ReportQueue();
        var watcher = new ClaudeCodeSetupWatch();
        var watch = watcher.StartAsync(
            () => PassiveReceiptStatus.Waiting,
            inspectSettings: null,
            reports.Add,
            clock);

        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, SettingsState: null),
            await reports.NextAsync());
        watcher.Stop();
        await watch.WaitAsync(Timeout);
    }

    [Fact]
    public async Task TwoConsecutiveEqualSamplesAreNotAnnouncedAgain()
    {
        var clock = new ManualTimeProvider(Start);
        var reports = new ReportQueue();
        var state = ClaudeCodeSettingsState.NoStatusLine;
        var reads = 0;
        var watcher = new ClaudeCodeSetupWatch();
        var watch = watcher.StartAsync(
            () => PassiveReceiptStatus.Waiting,
            () =>
            {
                reads++;
                return state;
            },
            reports.Add,
            clock);

        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, ClaudeCodeSettingsState.NoStatusLine),
            await reports.NextAsync());
        await AdvanceToNextReadAsync(clock);
        await WaitUntilAsync(() => reads >= 2);
        await WaitUntilAsync(() => clock.HasPendingTimer(ClaudeCodeSetupWatch.Interval));
        Assert.False(reports.HasPending);

        state = ClaudeCodeSettingsState.OldCommand;
        await AdvanceToNextReadAsync(clock);
        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, ClaudeCodeSettingsState.OldCommand),
            await reports.NextAsync());
        watcher.Stop();
        await watch.WaitAsync(Timeout);
    }

    [Theory]
    [InlineData(ClaudeCodeSettingsState.Invalid)]
    [InlineData(ClaudeCodeSettingsState.NoFile)]
    [InlineData(ClaudeCodeSettingsState.Unreadable)]
    public async Task AValidStateTurningIntoAFailureIsShownOnlyAfterTheNextTick(ClaudeCodeSettingsState failure)
    {
        var clock = new ManualTimeProvider(Start);
        var reports = new ReportQueue();
        var state = ClaudeCodeSettingsState.CurrentCommand;
        var reads = 0;
        var watcher = new ClaudeCodeSetupWatch();
        var watch = watcher.StartAsync(
            () => PassiveReceiptStatus.Waiting,
            () =>
            {
                reads++;
                return state;
            },
            reports.Add,
            clock);

        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, ClaudeCodeSettingsState.CurrentCommand),
            await reports.NextAsync());
        state = failure;
        await AdvanceToNextReadAsync(clock);
        await WaitUntilAsync(() => reads >= 2);
        await WaitUntilAsync(() => clock.HasPendingTimer(ClaudeCodeSetupWatch.Interval));
        Assert.False(reports.HasPending);

        await AdvanceToNextReadAsync(clock);
        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, failure),
            await reports.NextAsync());
        watcher.Stop();
        await watch.WaitAsync(Timeout);
    }

    [Fact]
    public async Task ATransientFailureThatReturnsToTheShownStateIsNotShown()
    {
        var clock = new ManualTimeProvider(Start);
        var reports = new ReportQueue();
        var state = ClaudeCodeSettingsState.CurrentCommand;
        var reads = 0;
        var watcher = new ClaudeCodeSetupWatch();
        var watch = watcher.StartAsync(
            () => PassiveReceiptStatus.Waiting,
            () =>
            {
                reads++;
                return state;
            },
            reports.Add,
            clock);

        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, ClaudeCodeSettingsState.CurrentCommand),
            await reports.NextAsync());
        state = ClaudeCodeSettingsState.Invalid;
        await AdvanceToNextReadAsync(clock);
        await WaitUntilAsync(() => reads >= 2);
        await WaitUntilAsync(() => clock.HasPendingTimer(ClaudeCodeSetupWatch.Interval));
        Assert.False(reports.HasPending);

        state = ClaudeCodeSettingsState.CurrentCommand;
        await AdvanceToNextReadAsync(clock);
        await WaitUntilAsync(() => reads >= 3);
        await WaitUntilAsync(() => clock.HasPendingTimer(ClaudeCodeSetupWatch.Interval));
        Assert.False(reports.HasPending);

        state = ClaudeCodeSettingsState.OldCommand;
        await AdvanceToNextReadAsync(clock);
        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, ClaudeCodeSettingsState.OldCommand),
            await reports.NextAsync());
        watcher.Stop();
        await watch.WaitAsync(Timeout);
    }

    [Fact]
    public async Task ClosingAfterAnImmediateReceiptIsHarmlessAndTheWatchCanStartAgain()
    {
        var reports = new ReportQueue();
        var watcher = new ClaudeCodeSetupWatch();
        for (var round = 0; round < 2; round++)
        {
            await watcher.StartAsync(
                () => PassiveReceiptStatus.Received,
                inspectSettings: null,
                reports.Add,
                new ManualTimeProvider(Start)).WaitAsync(Timeout);
            watcher.Stop();
            watcher.Stop();
            Assert.Equal(
                new ClaudeCodeSetupSample(PassiveReceiptStatus.Received, SettingsState: null),
                await reports.NextAsync());
        }
    }

    [Fact]
    public async Task StoppingEndsTheWatchWithoutAnotherReport()
    {
        var reports = new ReportQueue();
        var watcher = new ClaudeCodeSetupWatch();
        var watch = watcher.StartAsync(
            () => PassiveReceiptStatus.Waiting,
            inspectSettings: null,
            reports.Add,
            new ManualTimeProvider(Start));
        _ = await reports.NextAsync();

        watcher.Stop();

        await watch.WaitAsync(Timeout);
        Assert.False(reports.HasPending);
    }

    [Fact]
    public async Task StartingAnotherWatchEndsTheFirst()
    {
        var clock = new ManualTimeProvider(Start);
        var first = new ReportQueue();
        var second = new ReportQueue();
        var watcher = new ClaudeCodeSetupWatch();
        var firstWatch = watcher.StartAsync(
            () => PassiveReceiptStatus.Waiting,
            inspectSettings: null,
            first.Add,
            clock);
        _ = await first.NextAsync();

        var secondWatch = watcher.StartAsync(
            () => PassiveReceiptStatus.Conflict,
            inspectSettings: null,
            second.Add,
            clock);

        await firstWatch.WaitAsync(Timeout);
        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Conflict, SettingsState: null),
            await second.NextAsync());
        Assert.False(secondWatch.IsCompleted);
        watcher.Stop();
        await secondWatch.WaitAsync(Timeout);
        Assert.False(first.HasPending);
    }

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private static async Task AdvanceToNextReadAsync(ManualTimeProvider clock)
    {
        using var limit = new CancellationTokenSource(Timeout);
        while (!clock.HasPendingTimer(ClaudeCodeSetupWatch.Interval))
        {
            limit.Token.ThrowIfCancellationRequested();
            await Task.Yield();
        }

        clock.Advance(ClaudeCodeSetupWatch.Interval);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var limit = new CancellationTokenSource(Timeout);
        while (!condition())
        {
            limit.Token.ThrowIfCancellationRequested();
            await Task.Yield();
        }
    }

    private PassiveReceiptStatus Read(Guid generation, Guid context) =>
        new ClaudeCodeSetupReceiptReader(new ManualTimeProvider(Start), Root)
            .Read(generation.ToString("D"), context.ToString("D"));

    private sealed class ReportQueue
    {
        private readonly System.Threading.Channels.Channel<ClaudeCodeSetupSample> _reports =
            System.Threading.Channels.Channel.CreateUnbounded<ClaudeCodeSetupSample>();

        internal bool HasPending => _reports.Reader.TryPeek(out _);

        internal void Add(ClaudeCodeSetupSample value) => _ = _reports.Writer.TryWrite(value);

        internal async Task<ClaudeCodeSetupSample> NextAsync() =>
            await _reports.Reader.ReadAsync().AsTask().WaitAsync(Timeout).ConfigureAwait(false);
    }
}
