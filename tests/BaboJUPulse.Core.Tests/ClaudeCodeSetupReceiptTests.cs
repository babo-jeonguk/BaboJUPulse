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
    public void AnotherContextInvalidMetadataOrMissingMarkerIsNeverReceived()
    {
        var (store, generation, context) = CreateStoreWithEnrollment(Start);
        Assert.True(store.Write(generation, context, Payload(10, 20), Start));
        var reader = new ClaudeCodeSetupReceiptReader(new ManualTimeProvider(Start), Root);

        Assert.Equal(PassiveReceiptStatus.Unavailable, Read(generation, Guid.NewGuid()));
        Assert.Equal(PassiveReceiptStatus.Unavailable, reader.Read("generation-1", context.ToString("D")));
        Assert.Equal(PassiveReceiptStatus.Unavailable, Read(Guid.NewGuid(), context));
    }

    [Fact]
    public async Task WatchRepeatsAfterEachIntervalAndStopsAtTheFirstReceipt()
    {
        var clock = new ManualTimeProvider(Start);
        var reports = new ReportQueue();
        var statuses = new[]
        {
            PassiveReceiptStatus.Waiting,
            PassiveReceiptStatus.Conflict,
            PassiveReceiptStatus.Received,
        };
        var index = 0;
        var inspections = 0;
        long start = 0;

        var watcher = new ClaudeCodeSetupWatch();
        var watch = watcher.StartAsync(
            () => ++start,
            () => statuses[index++],
            () =>
            {
                inspections++;
                return ClaudeCodeSettingsState.NoStatusLine;
            },
            reports.Add,
            clock);

        var first = await reports.NextAsync();
        Assert.Equal(1, first.Start);
        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, ClaudeCodeSettingsState.NoStatusLine),
            first.Sample);
        await AdvanceToNextReadAsync(clock);
        var second = await reports.NextAsync();
        Assert.Equal(2, second.Start);
        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Conflict, ClaudeCodeSettingsState.NoStatusLine),
            second.Sample);
        await AdvanceToNextReadAsync(clock);
        var third = await reports.NextAsync();
        Assert.Equal(3, third.Start);
        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Received, SettingsState: null),
            third.Sample);
        await watch.WaitAsync(Timeout);
        Assert.Equal(statuses.Length, index);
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
            () => 1,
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
            (await reports.NextAsync()).Sample);
    }

    [Fact]
    public async Task WithoutADeclaredFolderTheSampleCarriesNoSettingsState()
    {
        var clock = new ManualTimeProvider(Start);
        var reports = new ReportQueue();
        var watcher = new ClaudeCodeSetupWatch();
        var watch = watcher.StartAsync(
            () => 1,
            () => PassiveReceiptStatus.Waiting,
            inspectSettings: null,
            reports.Add,
            clock);

        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, SettingsState: null),
            (await reports.NextAsync()).Sample);
        watcher.Stop();
        await watch.WaitAsync(Timeout);
    }

    [Fact]
    public async Task RepeatedEqualSamplesAreReportedForTheViewToSkip()
    {
        var clock = new ManualTimeProvider(Start);
        var reports = new ReportQueue();
        var state = ClaudeCodeSettingsState.NoStatusLine;
        var reads = 0;
        long start = 0;
        var watcher = new ClaudeCodeSetupWatch();
        var watch = watcher.StartAsync(
            () => ++start,
            () => PassiveReceiptStatus.Waiting,
            () =>
            {
                reads++;
                return state;
            },
            reports.Add,
            clock);

        var first = await reports.NextAsync();
        Assert.Equal(1, first.Start);
        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, first.Sample.SettingsState);
        await AdvanceToNextReadAsync(clock);
        var second = await reports.NextAsync();
        Assert.Equal(2, second.Start);
        Assert.Equal(first.Sample, second.Sample);
        await WaitUntilAsync(() => reads >= 2);

        state = ClaudeCodeSettingsState.OldCommand;
        await AdvanceToNextReadAsync(clock);
        var third = await reports.NextAsync();
        Assert.Equal(3, third.Start);
        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, ClaudeCodeSettingsState.OldCommand),
            third.Sample);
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
        long start = 0;
        var watcher = new ClaudeCodeSetupWatch();
        var watch = watcher.StartAsync(
            () => ++start,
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
            (await reports.NextAsync()).Sample);
        state = failure;
        await AdvanceToNextReadAsync(clock);
        await WaitUntilAsync(() => reads >= 2);
        await WaitUntilAsync(() => clock.HasPendingTimer(ClaudeCodeSetupWatch.Interval));
        Assert.False(reports.HasPending);

        await AdvanceToNextReadAsync(clock);
        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, failure),
            (await reports.NextAsync()).Sample);
        watcher.Stop();
        await watch.WaitAsync(Timeout);
    }

    [Fact]
    public async Task ConflictReceiptIsReportedWhileAlternatingFileFailuresWaitForConfirmation()
    {
        var clock = new ManualTimeProvider(Start);
        var reports = new ReportQueue();
        var failures = new[] { ClaudeCodeSettingsState.Invalid, ClaudeCodeSettingsState.Unreadable };
        var failureIndex = 0;
        long start = 0;
        var watcher = new ClaudeCodeSetupWatch();
        var watch = watcher.StartAsync(
            () => ++start,
            () => start >= 3 ? PassiveReceiptStatus.Received : PassiveReceiptStatus.Conflict,
            () => failures[failureIndex++],
            reports.Add,
            clock);

        var first = await reports.NextAsync();
        Assert.Equal(1, first.Start);
        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Conflict, SettingsState: null),
            first.Sample);

        await AdvanceToNextReadAsync(clock);
        var second = await reports.NextAsync();
        Assert.Equal(2, second.Start);
        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Conflict, ClaudeCodeSettingsState.Unreadable),
            second.Sample);

        await AdvanceToNextReadAsync(clock);
        var third = await reports.NextAsync();
        Assert.Equal(3, third.Start);
        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Received, SettingsState: null),
            third.Sample);
        await watch.WaitAsync(Timeout);
        watcher.Stop();
    }

    [Fact]
    public async Task ConflictReceiptWithAnUnconfirmedFailureKeepsTheLastConfirmedFileState()
    {
        var clock = new ManualTimeProvider(Start);
        var reports = new ReportQueue();
        var state = ClaudeCodeSettingsState.CurrentCommand;
        var reads = 0;
        long start = 0;
        var watcher = new ClaudeCodeSetupWatch();
        var watch = watcher.StartAsync(
            () => ++start,
            () => start == 1 ? PassiveReceiptStatus.Waiting : PassiveReceiptStatus.Conflict,
            () =>
            {
                reads++;
                return state;
            },
            reports.Add,
            clock);

        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, ClaudeCodeSettingsState.CurrentCommand),
            (await reports.NextAsync()).Sample);

        state = ClaudeCodeSettingsState.Invalid;
        await AdvanceToNextReadAsync(clock);
        var second = await reports.NextAsync();
        Assert.Equal(2, second.Start);
        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Conflict, ClaudeCodeSettingsState.CurrentCommand),
            second.Sample);

        await AdvanceToNextReadAsync(clock);
        var third = await reports.NextAsync();
        Assert.Equal(3, third.Start);
        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Conflict, ClaudeCodeSettingsState.Invalid),
            third.Sample);
        Assert.True(reads >= 3);
        watcher.Stop();
        await watch.WaitAsync(Timeout);
    }

    [Fact]
    public async Task ATransientFailureThatReturnsToTheShownStateIsReportedForTheView()
    {
        var clock = new ManualTimeProvider(Start);
        var reports = new ReportQueue();
        var state = ClaudeCodeSettingsState.CurrentCommand;
        var reads = 0;
        long start = 0;
        var watcher = new ClaudeCodeSetupWatch();
        var watch = watcher.StartAsync(
            () => ++start,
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
            (await reports.NextAsync()).Sample);
        state = ClaudeCodeSettingsState.Invalid;
        await AdvanceToNextReadAsync(clock);
        await WaitUntilAsync(() => reads >= 2);
        await WaitUntilAsync(() => clock.HasPendingTimer(ClaudeCodeSetupWatch.Interval));
        Assert.False(reports.HasPending);

        state = ClaudeCodeSettingsState.CurrentCommand;
        await AdvanceToNextReadAsync(clock);
        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, ClaudeCodeSettingsState.CurrentCommand),
            (await reports.NextAsync()).Sample);

        state = ClaudeCodeSettingsState.OldCommand;
        await AdvanceToNextReadAsync(clock);
        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, ClaudeCodeSettingsState.OldCommand),
            (await reports.NextAsync()).Sample);
        watcher.Stop();
        await watch.WaitAsync(Timeout);
    }

    [Fact]
    public async Task StoppingDuringABlockedReceiptReadPreventsASettingsRead()
    {
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var reports = new ReportQueue();
        var inspections = 0;
        var watcher = new ClaudeCodeSetupWatch();
        var watch = watcher.StartAsync(
            () => 1,
            () =>
            {
                started.Set();
                _ = release.Wait(TimeSpan.FromSeconds(10));
                return PassiveReceiptStatus.Waiting;
            },
            () =>
            {
                inspections++;
                return ClaudeCodeSettingsState.NoStatusLine;
            },
            reports.Add,
            new ManualTimeProvider(Start));

        Assert.True(started.Wait(TimeSpan.FromSeconds(5)));
        watcher.Stop();
        release.Set();
        await watch.WaitAsync(Timeout);

        Assert.Equal(0, inspections);
        Assert.False(reports.HasPending);
    }

    [Fact]
    public async Task AThrowingReceiptReaderKeepsTheLastStateAndRetries()
    {
        var clock = new ManualTimeProvider(Start);
        var reports = new ReportQueue();
        var reads = 0;
        long start = 0;
        var watcher = new ClaudeCodeSetupWatch();
        var watch = watcher.StartAsync(
            () => ++start,
            () =>
            {
                reads++;
                return reads == 1
                    ? throw new InvalidOperationException("synthetic failure")
                    : PassiveReceiptStatus.Waiting;
            },
            () => ClaudeCodeSettingsState.NoStatusLine,
            reports.Add,
            clock);

        await WaitUntilAsync(() => reads >= 1);
        await WaitUntilAsync(() => clock.HasPendingTimer(ClaudeCodeSetupWatch.Interval));
        Assert.False(reports.HasPending);

        await AdvanceToNextReadAsync(clock);
        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, ClaudeCodeSettingsState.NoStatusLine),
            (await reports.NextAsync()).Sample);
        watcher.Stop();
        await watch.WaitAsync(Timeout);
    }

    [Fact]
    public async Task AThrowingSettingsReaderReportsUnreadableAndRetries()
    {
        var clock = new ManualTimeProvider(Start);
        var reports = new ReportQueue();
        var reads = 0;
        long start = 0;
        var watcher = new ClaudeCodeSetupWatch();
        var watch = watcher.StartAsync(
            () => ++start,
            () => PassiveReceiptStatus.Waiting,
            () =>
            {
                reads++;
                return reads == 1
                    ? throw new InvalidOperationException("synthetic failure")
                    : ClaudeCodeSettingsState.CurrentCommand;
            },
            reports.Add,
            clock);

        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, ClaudeCodeSettingsState.Unreadable),
            (await reports.NextAsync()).Sample);
        await AdvanceToNextReadAsync(clock);
        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, ClaudeCodeSettingsState.CurrentCommand),
            (await reports.NextAsync()).Sample);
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
                () => 1,
                () => PassiveReceiptStatus.Received,
                inspectSettings: null,
                reports.Add,
                new ManualTimeProvider(Start)).WaitAsync(Timeout);
            watcher.Stop();
            watcher.Stop();
            Assert.Equal(
                new ClaudeCodeSetupSample(PassiveReceiptStatus.Received, SettingsState: null),
                (await reports.NextAsync()).Sample);
        }
    }

    [Fact]
    public async Task StoppingEndsTheWatchWithoutAnotherReport()
    {
        var reports = new ReportQueue();
        var watcher = new ClaudeCodeSetupWatch();
        var watch = watcher.StartAsync(
            () => 1,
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
            () => 1,
            () => PassiveReceiptStatus.Waiting,
            inspectSettings: null,
            first.Add,
            clock);
        _ = await first.NextAsync();

        var secondWatch = watcher.StartAsync(
            () => 1,
            () => PassiveReceiptStatus.Conflict,
            inspectSettings: null,
            second.Add,
            clock);

        await firstWatch.WaitAsync(Timeout);
        Assert.Equal(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Conflict, SettingsState: null),
            (await second.NextAsync()).Sample);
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

    private sealed record WatchReport(long Start, ClaudeCodeSetupSample Sample);

    private sealed class ReportQueue
    {
        private readonly System.Threading.Channels.Channel<WatchReport> _reports =
            System.Threading.Channels.Channel.CreateUnbounded<WatchReport>();

        internal bool HasPending => _reports.Reader.TryPeek(out _);

        internal void Add(long start, ClaudeCodeSetupSample value) =>
            _ = _reports.Writer.TryWrite(new WatchReport(start, value));

        internal async Task<WatchReport> NextAsync() =>
            await _reports.Reader.ReadAsync().AsTask().WaitAsync(Timeout).ConfigureAwait(false);
    }
}
