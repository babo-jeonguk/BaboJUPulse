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
        var session = new ClaudeCodeSetupSession(CreateSetup());
        var statuses = new[]
        {
            PassiveReceiptStatus.Waiting,
            PassiveReceiptStatus.Conflict,
            PassiveReceiptStatus.Received,
        };
        var index = 0;
        var inspections = 0;

        var watcher = new ClaudeCodeSetupWatch();
        var watch = watcher.StartAsync(
            session,
            () => statuses[index++],
            () =>
            {
                inspections++;
                return ClaudeCodeSettingsState.NoStatusLine;
            },
            InlineOwner,
            clock);

        await WaitUntilAsync(() =>
            session.Guide.SettingsState == ClaudeCodeSettingsState.NoStatusLine &&
            clock.HasPendingTimer(ClaudeCodeSetupWatch.Interval));
        Assert.Equal(PassiveReceiptStatus.Waiting, session.Guide.Receipt);
        await AdvanceToNextReadAsync(clock);
        await WaitUntilAsync(() =>
            session.Guide.Receipt == PassiveReceiptStatus.Conflict &&
            clock.HasPendingTimer(ClaudeCodeSetupWatch.Interval));
        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, session.Guide.SettingsState);
        await AdvanceToNextReadAsync(clock);
        await watch.WaitAsync(Timeout);
        Assert.Equal(statuses.Length, index);
        Assert.Equal(2, inspections);
        Assert.True(session.Guide.IsConnected);
        Assert.Equal("Connected", session.Guide.ReceiptText);
        watcher.Stop();
    }

    [Fact]
    public async Task ReceivedEndsWatchWithoutFileRead()
    {
        var session = new ClaudeCodeSetupSession(CreateSetup());
        var inspections = 0;
        var watcher = new ClaudeCodeSetupWatch();

        await watcher.StartAsync(
            session,
            () => PassiveReceiptStatus.Received,
            () =>
            {
                inspections++;
                return ClaudeCodeSettingsState.CurrentCommand;
            },
            InlineOwner,
            new ManualTimeProvider(Start));

        Assert.Equal(0, inspections);
        Assert.True(session.Guide.IsConnected);
        Assert.Null(session.Guide.SettingsState);
    }

    [Fact]
    public async Task WithoutADeclaredFolderReceiptOnlyDeliversNoSettingsObservation()
    {
        var clock = new ManualTimeProvider(Start);
        var session = new ClaudeCodeSetupSession(CreateSetup(hasSettingsFolder: false));
        var reads = 0;
        var watcher = new ClaudeCodeSetupWatch();
        var watch = watcher.StartAsync(
            session,
            () =>
            {
                reads++;
                return PassiveReceiptStatus.Waiting;
            },
            inspectSettings: null,
            InlineOwner,
            clock);

        await WaitUntilAsync(() =>
            reads >= 1 && clock.HasPendingTimer(ClaudeCodeSetupWatch.Interval));
        Assert.Equal(PassiveReceiptStatus.Waiting, session.Guide.Receipt);
        Assert.Null(session.Guide.SettingsState);
        watcher.Stop();
        await watch.WaitAsync(Timeout);
    }

    [Fact]
    public async Task StopWhileReceiptReadBlockedAdmitsNoFileRead()
    {
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var session = new ClaudeCodeSetupSession(CreateSetup());
        var inspections = 0;
        var watcher = new ClaudeCodeSetupWatch();
        var watch = watcher.StartAsync(
            session,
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
            InlineOwner,
            new ManualTimeProvider(Start));

        Assert.True(started.Wait(TimeSpan.FromSeconds(5)));
        watcher.Stop();
        release.Set();
        await watch.WaitAsync(Timeout);

        Assert.Equal(0, inspections);
        Assert.Null(session.Guide.SettingsState);
    }

    [Fact]
    public async Task AThrowingReceiptReaderKeepsTheLastStateAndRetries()
    {
        var clock = new ManualTimeProvider(Start);
        var session = new ClaudeCodeSetupSession(CreateSetup());
        var reads = 0;
        var inspections = 0;
        var watcher = new ClaudeCodeSetupWatch();
        var watch = watcher.StartAsync(
            session,
            () =>
            {
                reads++;
                return reads == 1
                    ? throw new InvalidOperationException("synthetic failure")
                    : PassiveReceiptStatus.Waiting;
            },
            () =>
            {
                inspections++;
                return ClaudeCodeSettingsState.NoStatusLine;
            },
            InlineOwner,
            clock);

        await WaitUntilAsync(() =>
            reads >= 1 && clock.HasPendingTimer(ClaudeCodeSetupWatch.Interval));
        Assert.Equal(0, inspections);
        Assert.Null(session.Guide.SettingsState);
        Assert.Equal(PassiveReceiptStatus.Waiting, session.Guide.Receipt);

        await AdvanceToNextReadAsync(clock);
        await WaitUntilAsync(() =>
            session.Guide.SettingsState == ClaudeCodeSettingsState.NoStatusLine &&
            clock.HasPendingTimer(ClaudeCodeSetupWatch.Interval));
        Assert.Equal(1, inspections);
        watcher.Stop();
        await watch.WaitAsync(Timeout);
    }

    [Fact]
    public async Task AThrowingSettingsReaderReportsUnreadableAndRetries()
    {
        var clock = new ManualTimeProvider(Start);
        var session = new ClaudeCodeSetupSession(CreateSetup());
        var reads = 0;
        var watcher = new ClaudeCodeSetupWatch();
        var watch = watcher.StartAsync(
            session,
            () => PassiveReceiptStatus.Waiting,
            () =>
            {
                reads++;
                return reads == 1
                    ? throw new InvalidOperationException("synthetic failure")
                    : ClaudeCodeSettingsState.CurrentCommand;
            },
            InlineOwner,
            clock);

        await WaitUntilAsync(() =>
            session.Guide.SettingsState == ClaudeCodeSettingsState.Unreadable &&
            clock.HasPendingTimer(ClaudeCodeSetupWatch.Interval));
        await AdvanceToNextReadAsync(clock);
        await WaitUntilAsync(() =>
            session.Guide.SettingsState == ClaudeCodeSettingsState.CurrentCommand &&
            clock.HasPendingTimer(ClaudeCodeSetupWatch.Interval));
        watcher.Stop();
        await watch.WaitAsync(Timeout);
    }

    [Fact]
    public async Task ThrowingOwnerDeliveryFaultsWatchWithoutFabricatingFacts()
    {
        var session = new ClaudeCodeSetupSession(CreateSetup());
        var inspections = 0;
        var run = new WatchRun(
            session,
            () => PassiveReceiptStatus.Waiting,
            () =>
            {
                inspections++;
                return ClaudeCodeSettingsState.CurrentCommand;
            },
            _ => throw new InvalidOperationException("synthetic delivery failure"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => run.WaitAsync());
        Assert.Equal(0, inspections);
        Assert.Null(session.Guide.SettingsState);
        Assert.Equal(PassiveReceiptStatus.Waiting, session.Guide.Receipt);
        run.Stop();
    }

    [Fact]
    public async Task ClosingAfterAnImmediateReceiptIsHarmlessAndTheWatchCanStartAgain()
    {
        var watcher = new ClaudeCodeSetupWatch();
        for (var round = 0; round < 2; round++)
        {
            var session = new ClaudeCodeSetupSession(CreateSetup());
            await watcher.StartAsync(
                session,
                () => PassiveReceiptStatus.Received,
                inspectSettings: null,
                InlineOwner,
                new ManualTimeProvider(Start)).WaitAsync(Timeout);
            watcher.Stop();
            watcher.Stop();
            Assert.True(session.Guide.IsConnected);
        }
    }

    [Fact]
    public async Task StoppingEndsTheWatchWithoutAnotherReport()
    {
        var clock = new ManualTimeProvider(Start);
        var session = new ClaudeCodeSetupSession(CreateSetup());
        var reads = 0;
        var watcher = new ClaudeCodeSetupWatch();
        var watch = watcher.StartAsync(
            session,
            () =>
            {
                reads++;
                return PassiveReceiptStatus.Waiting;
            },
            inspectSettings: null,
            InlineOwner,
            clock);
        await WaitUntilAsync(() =>
            reads >= 1 && clock.HasPendingTimer(ClaudeCodeSetupWatch.Interval));

        watcher.Stop();
        await watch.WaitAsync(Timeout);
        clock.Advance(ClaudeCodeSetupWatch.Interval);
        Assert.Equal(1, reads);
    }

    [Fact]
    public async Task StartingAnotherWatchEndsTheFirst()
    {
        var clock = new ManualTimeProvider(Start);
        var firstSession = new ClaudeCodeSetupSession(CreateSetup());
        var secondSession = new ClaudeCodeSetupSession(CreateSetup());
        var watcher = new ClaudeCodeSetupWatch();
        var firstWatch = watcher.StartAsync(
            firstSession,
            () => PassiveReceiptStatus.Waiting,
            inspectSettings: null,
            InlineOwner,
            clock);
        await WaitUntilAsync(() => clock.HasPendingTimer(ClaudeCodeSetupWatch.Interval));

        var secondWatch = watcher.StartAsync(
            secondSession,
            () => PassiveReceiptStatus.Conflict,
            inspectSettings: null,
            InlineOwner,
            clock);

        await firstWatch.WaitAsync(Timeout);
        await WaitUntilAsync(() =>
            secondSession.Guide.Receipt == PassiveReceiptStatus.Conflict &&
            clock.HasPendingTimer(ClaudeCodeSetupWatch.Interval));
        Assert.False(secondWatch.IsCompleted);
        watcher.Stop();
        await secondWatch.WaitAsync(Timeout);
    }

    [Fact]
    public async Task ConflictIsShownBeforeBlockedFileReadAndPendingFailureCannotReplayOldPasteText()
    {
        await ReceiptProblemIsShownBeforeBlockedFileReadAndPendingFailureCannotReplayOldPasteText(
            PassiveReceiptStatus.Conflict);
    }

    [Fact]
    public async Task UnavailableIsShownBeforeBlockedFileReadAndPendingFailureCannotReplayOldPasteText()
    {
        await ReceiptProblemIsShownBeforeBlockedFileReadAndPendingFailureCannotReplayOldPasteText(
            PassiveReceiptStatus.Unavailable);
    }

    [Fact]
    public async Task HeldFailureCannotUndoAnAlreadyAppliedClick()
    {
        var session = new ClaudeCodeSetupSession(CreateSetup());
        var receiptReads = 0;
        var settingsReads = 0;
        var run = new WatchRun(
            session,
            () => ++receiptReads == 1
                ? PassiveReceiptStatus.Waiting
                : PassiveReceiptStatus.Conflict,
            () =>
            {
                settingsReads++;
                return settingsReads == 1
                    ? ClaudeCodeSettingsState.EmptyObject
                    : ClaudeCodeSettingsState.Invalid;
            },
            InlineOwner);
        await run.WaitForTimerAsync(() =>
            session.Guide.SettingsState == ClaudeCodeSettingsState.EmptyObject);

        var click = session.BeginClick(ClaudeCodeSetupButton.OpenFile);
        Assert.NotNull(click);
        Assert.Equal(
            ClaudeCodeSetupEffect.ShowChangedText,
            session.FinishClick(session.InspectForClick(click, () => ClaudeCodeSettingsState.NoStatusLine)));
        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, session.Guide.SettingsState);

        await run.AdvanceAsync();
        await run.WaitForTimerAsync(() =>
            session.Guide.Receipt == PassiveReceiptStatus.Conflict &&
            settingsReads >= 2);

        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, session.Guide.SettingsState);
        run.Stop();
        await run.WaitAsync();
    }

    private static Task InlineOwner(Action apply)
    {
        apply();
        return Task.CompletedTask;
    }

    private static async Task ReceiptProblemIsShownBeforeBlockedFileReadAndPendingFailureCannotReplayOldPasteText(
        PassiveReceiptStatus receiptProblem)
    {
        var session = new ClaudeCodeSetupSession(CreateSetup());
        var receiptReads = 0;
        var settingsReads = 0;
        using var secondSettingsStarted = new ManualResetEventSlim();
        using var releaseSecondSettings = new ManualResetEventSlim();
        var run = new WatchRun(
            session,
            () => ++receiptReads == 1 ? PassiveReceiptStatus.Waiting : receiptProblem,
            () =>
            {
                settingsReads++;
                if (settingsReads == 1)
                {
                    return ClaudeCodeSettingsState.EmptyObject;
                }

                secondSettingsStarted.Set();
                _ = releaseSecondSettings.Wait(TimeSpan.FromSeconds(10));
                return ClaudeCodeSettingsState.Invalid;
            },
            InlineOwner);
        await run.WaitForTimerAsync(() =>
            session.Guide.SettingsState == ClaudeCodeSettingsState.EmptyObject);

        var click = session.BeginClick(ClaudeCodeSetupButton.OpenFile);
        Assert.NotNull(click);
        var clickRead = session.InspectForClick(click, () => ClaudeCodeSettingsState.NoStatusLine);
        await run.AdvanceAsync();
        Assert.True(secondSettingsStarted.Wait(Timeout));
        await WatchRun.WaitUntilAsync(() => session.Guide.Receipt == receiptProblem);
        Assert.Equal(ClaudeCodeSettingsState.EmptyObject, session.Guide.SettingsState);
        releaseSecondSettings.Set();
        await run.WaitForTimerAsync(() => settingsReads >= 2);
        Assert.Equal(ClaudeCodeSettingsState.EmptyObject, session.Guide.SettingsState);

        var effect = session.FinishClick(clickRead);

        Assert.Equal(ClaudeCodeSetupEffect.ShowChangedText, effect);
        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, session.Guide.SettingsState);
        Assert.EndsWith(",", session.Guide.CopyText, StringComparison.Ordinal);

        await run.AdvanceAsync();
        await run.WaitForTimerAsync(() =>
            session.Guide.SettingsState == ClaudeCodeSettingsState.Invalid);
        run.Stop();
        await run.WaitAsync();
    }

    private sealed class WatchRun
    {
        private readonly ManualTimeProvider _clock = new(Start);
        private readonly ClaudeCodeSetupWatch _watcher = new();
        private readonly Task _watch;

        internal WatchRun(
            ClaudeCodeSetupSession session,
            Func<PassiveReceiptStatus> readReceipt,
            Func<ClaudeCodeSettingsState>? inspectSettings,
            Func<Action, Task> onOwner)
        {
            Session = session;
            _watch = _watcher.StartAsync(session, readReceipt, inspectSettings, onOwner, _clock);
        }

        internal ClaudeCodeSetupSession Session { get; }

        internal void Stop() => _watcher.Stop();

        internal Task WaitAsync() => _watch.WaitAsync(Timeout);

        internal Task AdvanceAsync() => AdvanceToNextReadAsync(_clock);

        internal static Task WaitUntilAsync(Func<bool> condition) =>
            ClaudeCodeSetupReceiptTests.WaitUntilAsync(condition);

        internal Task WaitForTimerAsync(Func<bool> condition) =>
            ClaudeCodeSetupReceiptTests.WaitUntilAsync(() =>
                condition() && _clock.HasPendingTimer(ClaudeCodeSetupWatch.Interval));
    }

    private static ClaudeCodeSetupPresentation CreateSetup(bool hasSettingsFolder = true) =>
        ClaudeCodeSetupPresentation.Unavailable with
        {
            IsAvailable = true,
            Command =
                "C:/App/helpers/claude-code/BaboJUPulse.ClaudeCode.StatusLine.exe " +
                "--capture 11111111-1111-4111-8111-111111111111 " +
                "--context 22222222-2222-4222-8222-222222222222",
            SettingsPath = hasSettingsFolder ? @"C:\Synthetic\settings.json" : "settings.json",
        };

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
}
