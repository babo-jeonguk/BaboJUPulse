using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeSetupSessionTests
{
    private const string Command =
        "C:/App/helpers/claude-code/BaboJUPulse.ClaudeCode.StatusLine.exe " +
        "--capture 11111111-1111-4111-8111-111111111111 " +
        "--context 22222222-2222-4222-8222-222222222222";

    [Fact]
    public void WatchSampleArrivingDuringAPendingClickStopsUseOfStaleText()
    {
        var session = CreateSession();
        var click = session.BeginClick(ClaudeCodeSetupButton.Copy);
        Assert.NotNull(click);
        var clickRead = session.InspectForClick(click, () => ClaudeCodeSettingsState.NoStatusLine);

        session.ObserveWatchSettings(1, session.ReadSettings(() => ClaudeCodeSettingsState.OldCommand));
        var effect = session.FinishClick(clickRead);

        Assert.Equal(ClaudeCodeSetupEffect.ShowChangedText, effect);
        Assert.Equal(ClaudeCodeSettingsState.OldCommand, session.Guide.SettingsState);
    }

    [Fact]
    public void ReceiptOnlyCannotAdvanceSettingsOrderAndReceivedCannotBeCleared()
    {
        var session = CreateSession();
        session.ObserveWatchSettings(1, session.ReadSettings(() => ClaudeCodeSettingsState.OldCommand));
        var clickGuide = session.Guide;
        var click = session.BeginClick(ClaudeCodeSetupButton.Copy);
        Assert.NotNull(click);

        session.ObserveReceipt(2, PassiveReceiptStatus.Received);
        var effect = session.FinishClick(session.InspectForClick(click, () => ClaudeCodeSettingsState.NoStatusLine));

        Assert.Equal(ClaudeCodeSetupEffect.ShowChangedText, effect);
        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, session.Guide.SettingsState);
        Assert.True(session.Guide.IsConnected);
        Assert.Equal("Connected", session.Guide.ReceiptText);
        session.ObserveReceipt(3, PassiveReceiptStatus.Waiting);
        Assert.True(session.Guide.IsConnected);
        Assert.Equal("Connected", session.Guide.ReceiptText);

        var unchanged = CreateSession();
        unchanged.ObserveWatchSettings(1, unchanged.ReadSettings(() => ClaudeCodeSettingsState.OldCommand));
        var unchangedClick = unchanged.BeginClick(ClaudeCodeSetupButton.Copy);
        Assert.NotNull(unchangedClick);
        unchanged.ObserveReceipt(2, PassiveReceiptStatus.Received);
        var unchangedEffect = unchanged.FinishClick(unchanged.InspectForClick(unchangedClick, () => ClaudeCodeSettingsState.OldCommand));
        Assert.Equal(ClaudeCodeSetupEffect.CopyShownText, unchangedEffect);
        Assert.Equal(clickGuide.CopyText, unchanged.Guide.CopyText);
    }

    [Fact]
    public void OlderClickAfterNewerSampleContinuesWithProceedOutcome()
    {
        var session = CreateSession();
        session.ObserveWatchSettings(1, session.ReadSettings(() => ClaudeCodeSettingsState.NoStatusLine));
        var click = session.BeginClick(ClaudeCodeSetupButton.Copy);
        Assert.NotNull(click);
        session.ObserveReceipt(2, PassiveReceiptStatus.Received);

        var effect = session.FinishClick(session.InspectForClick(click, () => ClaudeCodeSettingsState.NoStatusLine));

        Assert.Equal(ClaudeCodeSetupEffect.CopyShownText, effect);
        Assert.True(session.Guide.IsConnected);
    }

    [Fact]
    public void OlderClickAfterNewerSampleContinuesWithShowUpdatedStateOutcome()
    {
        var session = CreateSession();
        var click = session.BeginClick(ClaudeCodeSetupButton.Copy);
        Assert.NotNull(click);
        var clickRead = session.InspectForClick(click, () => ClaudeCodeSettingsState.Unreadable);
        session.ObserveWatchSettings(1, session.ReadSettings(() => ClaudeCodeSettingsState.Invalid));

        var effect = session.FinishClick(clickRead);

        Assert.Equal(ClaudeCodeSetupEffect.NoAction, effect);
        Assert.Equal(ClaudeCodeSettingsState.Invalid, session.Guide.SettingsState);
    }

    [Fact]
    public void ReceivedSampleAfterAnOlderAppliedClickStillShowsConnected()
    {
        var session = CreateSession();
        var click = session.BeginClick(ClaudeCodeSetupButton.Copy);
        Assert.NotNull(click);
        Assert.Equal(
            ClaudeCodeSetupEffect.ShowChangedText,
            session.FinishClick(session.InspectForClick(click, () => ClaudeCodeSettingsState.NoStatusLine)));

        session.ObserveReceipt(1, PassiveReceiptStatus.Received);

        Assert.True(session.Guide.IsConnected);
        Assert.Equal("Connected", session.Guide.ReceiptText);
        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, session.Guide.SettingsState);
    }

    [Fact]
    public void ConflictSampleAfterAnOlderAppliedClickStillShowsConflict()
    {
        var session = CreateSession();
        var click = session.BeginClick(ClaudeCodeSetupButton.Copy);
        Assert.NotNull(click);
        _ = session.FinishClick(session.InspectForClick(click, () => ClaudeCodeSettingsState.NoStatusLine));

        session.ObserveReceipt(1, PassiveReceiptStatus.Conflict);

        Assert.Equal(PassiveReceiptStatus.Conflict, session.Guide.Receipt);
        Assert.Equal("Two sessions disagree. Use one at a time.", session.Guide.ReceiptText);
        Assert.Equal(ClaudeCodeSetupPillTone.Critical, session.Guide.PillTone);
        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, session.Guide.SettingsState);
    }

    [Fact]
    public void OlderWatchReceiptDoesNotReplaceANewerWatchReceipt()
    {
        var session = CreateSession();
        session.ObserveWatchSettings(1, session.ReadSettings(() => ClaudeCodeSettingsState.NoStatusLine));
        session.ObserveReceipt(2, PassiveReceiptStatus.Conflict);

        session.ObserveReceipt(1, PassiveReceiptStatus.Unavailable);

        Assert.Equal(PassiveReceiptStatus.Conflict, session.Guide.Receipt);
        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, session.Guide.SettingsState);
    }

    [Fact]
    public void OlderReceivedWinsAfterNewerProblemButOlderProblemDoesNotWin()
    {
        var receivedSession = CreateSession();
        receivedSession.ObserveReceipt(5, PassiveReceiptStatus.Conflict);
        receivedSession.ObserveReceipt(2, PassiveReceiptStatus.Received);

        Assert.True(receivedSession.Guide.IsConnected);
        receivedSession.ObserveReceipt(9, PassiveReceiptStatus.Waiting);
        Assert.True(receivedSession.Guide.IsConnected);

        var problemSession = CreateSession();
        problemSession.ObserveReceipt(5, PassiveReceiptStatus.Conflict);
        problemSession.ObserveReceipt(2, PassiveReceiptStatus.Unavailable);

        Assert.Equal(PassiveReceiptStatus.Conflict, problemSession.Guide.Receipt);
    }

    [Fact]
    public void DoubleClickKeepsTheNewerStateAndClassifiesAgainstTheNewerState()
    {
        var session = CreateSession();
        var first = session.BeginClick(ClaudeCodeSetupButton.Copy);
        var second = session.BeginClick(ClaudeCodeSetupButton.Copy);
        Assert.NotNull(first);
        Assert.NotNull(second);

        var firstRead = session.InspectForClick(first, () => ClaudeCodeSettingsState.Unreadable);
        var secondRead = session.InspectForClick(second, () => ClaudeCodeSettingsState.OldCommand);
        var secondEffect = session.FinishClick(secondRead);
        var firstEffect = session.FinishClick(firstRead);

        Assert.Equal(ClaudeCodeSetupEffect.ShowChangedText, secondEffect);
        Assert.Equal(ClaudeCodeSetupEffect.ShowChangedText, firstEffect);
        Assert.Equal(ClaudeCodeSettingsState.OldCommand, session.Guide.SettingsState);
    }

    [Fact]
    public void ClosedSessionDropsResultsStartsNothingAndIgnoresMutations()
    {
        var session = CreateSession();
        var posted = session.ReadSettings(() => ClaudeCodeSettingsState.OldCommand);
        var click = session.BeginClick(ClaudeCodeSetupButton.OpenFile);
        Assert.NotNull(click);
        var inspectedClick = session.InspectForClick(click, () => ClaudeCodeSettingsState.Invalid);
        var before = session.Guide;
        session.Close();

        session.ObserveReceipt(1, PassiveReceiptStatus.Received);
        session.ObserveWatchSettings(1, posted);

        Assert.Null(session.ReadSettings(
            () => throw new InvalidOperationException("A closed session must not read.")));
        Assert.Null(session.BeginClick(ClaudeCodeSetupButton.Copy));
        Assert.Equal(
            ClaudeCodeSetupEffect.NoAction,
            session.FinishClick(inspectedClick));
        Assert.Same(before, session.MarkCopied());
        Assert.Same(before, session.MarkOpened());
        Assert.Same(before, session.ChooseLayout(ClaudeCodeSetupLayout.EmptyFile));
        Assert.Equal(ClaudeCodeSetupPillTone.Neutral, session.Guide.PillTone);
    }

    [Fact]
    public void ClosedOrReopenedSessionDropsPostedReceiptFileAndClickEffects()
    {
        var setup = CreateSetup();
        foreach (var reopenedSetup in new[] { setup, CreateSetup(commandSuffix: "other") })
        {
            var oldSession = new ClaudeCodeSetupSession(setup);
            var posted = oldSession.ReadSettings(() => ClaudeCodeSettingsState.OldCommand);
            var oldClick = oldSession.BeginClick(ClaudeCodeSetupButton.OpenFile);
            Assert.NotNull(oldClick);
            var inspectedClick = oldSession.InspectForClick(oldClick, () => ClaudeCodeSettingsState.NoStatusLine);
            oldSession.Close();
            var newSession = new ClaudeCodeSetupSession(reopenedSetup);

            oldSession.ObserveReceipt(1, PassiveReceiptStatus.Received);
            oldSession.ObserveWatchSettings(1, posted);
            Assert.Equal(
                ClaudeCodeSetupEffect.NoAction,
                oldSession.FinishClick(inspectedClick));
            Assert.Equal(
                ClaudeCodeSetupEffect.NoAction,
                newSession.FinishClick(inspectedClick));
            newSession.ObserveWatchSettings(1, newSession.ReadSettings(() => ClaudeCodeSettingsState.NoStatusLine));

            Assert.Null(oldSession.Guide.SettingsState);
            Assert.False(oldSession.Guide.IsConnected);
            Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, newSession.Guide.SettingsState);
            Assert.False(newSession.Guide.IsConnected);
        }
    }

    [Fact]
    public void ClickDecisionUsesClickTimeTextEvenWhenWatchAlreadyPaintedTheNewState()
    {
        var session = CreateSession();
        var click = session.BeginClick(ClaudeCodeSetupButton.Copy);
        Assert.NotNull(click);
        session.ObserveWatchSettings(1, session.ReadSettings(() => ClaudeCodeSettingsState.OldCommand));

        var effect = session.FinishClick(session.InspectForClick(click, () => ClaudeCodeSettingsState.OldCommand));

        Assert.Equal(ClaudeCodeSetupEffect.ShowChangedText, effect);
        Assert.Equal(ClaudeCodeSettingsState.OldCommand, session.Guide.SettingsState);
    }

    [Theory]
    [InlineData(ClaudeCodeSetupButton.Copy, ClaudeCodeSetupEffect.CopyShownText)]
    [InlineData(ClaudeCodeSetupButton.OpenFile, ClaudeCodeSetupEffect.OpenDeclaredFile)]
    public void AnUnchangedLaterWatchReadWinsOverAnEarlierClickReadThatFinishesLate(
        ClaudeCodeSetupButton button,
        ClaudeCodeSetupEffect expected)
    {
        var session = CreateSession();
        session.ObserveWatchSettings(1, session.ReadSettings(() => ClaudeCodeSettingsState.EmptyObject));
        var click = session.BeginClick(button);
        Assert.NotNull(click);
        var before = session.Guide;
        var clickRead = session.InspectForClick(click, () => ClaudeCodeSettingsState.NoStatusLine);
        session.ObserveWatchSettings(2, session.ReadSettings(() => ClaudeCodeSettingsState.EmptyObject));

        Assert.Equal(before, session.Guide);
        Assert.Equal(expected, session.FinishClick(clickRead));
        Assert.Equal(ClaudeCodeSettingsState.EmptyObject, session.Guide.SettingsState);
    }

    [Theory]
    [InlineData(ClaudeCodeSetupButton.Copy)]
    [InlineData(ClaudeCodeSetupButton.OpenFile)]
    public void AClickReadThatRunsAfterAWatchReadStopsTheStaleTextHoweverEarlyTheClickWas(
        ClaudeCodeSetupButton button)
    {
        var session = CreateSession();
        session.ObserveWatchSettings(1, session.ReadSettings(() => ClaudeCodeSettingsState.EmptyObject));
        var click = session.BeginClick(button);
        Assert.NotNull(click);
        session.ObserveWatchSettings(2, session.ReadSettings(() => ClaudeCodeSettingsState.EmptyObject));

        var effect = session.FinishClick(session.InspectForClick(click, () => ClaudeCodeSettingsState.NoStatusLine));

        Assert.Equal(ClaudeCodeSetupEffect.ShowChangedText, effect);
        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, session.Guide.SettingsState);
        Assert.False(session.Guide.IsCopied);
        Assert.False(session.Guide.IsOpened);
    }

    [Theory]
    [InlineData(ClaudeCodeSetupButton.Copy)]
    [InlineData(ClaudeCodeSetupButton.OpenFile)]
    public async Task OverlappingWatchAndClickReadsAreOrderedAsTheyRun(ClaudeCodeSetupButton button)
    {
        var limit = TimeSpan.FromSeconds(30);
        using var watchReading = new ManualResetEventSlim();
        using var releaseWatch = new ManualResetEventSlim();
        using var clickRequested = new ManualResetEventSlim();
        var session = CreateSession();
        session.ObserveWatchSettings(1, session.ReadSettings(() => ClaudeCodeSettingsState.EmptyObject));
        var click = session.BeginClick(button);
        Assert.NotNull(click);
        var saved = ClaudeCodeSettingsState.EmptyObject;
        var watch = Task.Run(() => session.ReadSettings(() =>
        {
            watchReading.Set();
            Assert.True(releaseWatch.Wait(limit), "The watch read was never released.");
            return saved;
        }));
        Assert.True(watchReading.Wait(limit), "The watch read never started.");
        var clickRead = Task.Run(() =>
        {
            clickRequested.Set();
            return session.InspectForClick(click, () =>
            {
                Assert.True(releaseWatch.IsSet, "The click read overlapped the watch read.");
                return ClaudeCodeSettingsState.NoStatusLine;
            });
        });
        Assert.True(clickRequested.Wait(limit), "The click read was never requested.");
        releaseWatch.Set();
        var watchObservation = await watch.WaitAsync(limit);
        var inspectedClick = await clickRead.WaitAsync(limit);

        // The click finishes before the watch result is delivered to the owner.
        Assert.Equal(ClaudeCodeSetupEffect.ShowChangedText, session.FinishClick(inspectedClick));
        session.ObserveWatchSettings(2, watchObservation);

        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, session.Guide.SettingsState);
    }

    [Fact]
    public async Task AReadWaitingBehindAnotherDoesNotRunAfterTheSessionCloses()
    {
        var limit = TimeSpan.FromSeconds(30);
        using var firstReading = new ManualResetEventSlim();
        using var releaseFirst = new ManualResetEventSlim();
        using var secondRequested = new ManualResetEventSlim();
        var session = CreateSession();
        var secondRan = false;
        var first = Task.Run(() => session.ReadSettings(() =>
        {
            firstReading.Set();
            Assert.True(releaseFirst.Wait(limit), "The first read was never released.");
            return ClaudeCodeSettingsState.EmptyObject;
        }));
        Assert.True(firstReading.Wait(limit), "The first read never started.");
        var second = Task.Run(() =>
        {
            secondRequested.Set();
            return session.ReadSettings(() =>
            {
                secondRan = true;
                return ClaudeCodeSettingsState.NoStatusLine;
            });
        });
        Assert.True(secondRequested.Wait(limit), "The second read was never requested.");

        session.Close();
        releaseFirst.Set();

        _ = await first.WaitAsync(limit);
        Assert.Null(await second.WaitAsync(limit));
        Assert.False(secondRan);
    }

    [Fact]
    public void AClickWithoutNewTextNeverSaysThatTheFileChanged()
    {
        foreach (var button in Enum.GetValues<ClaudeCodeSetupButton>())
        {
            var expected = button == ClaudeCodeSetupButton.Copy
                ? ClaudeCodeSetupEffect.NoAction
                : ClaudeCodeSetupEffect.OpenDeclaredFile;

            var unreadable = CreateSession();
            unreadable.ObserveWatchSettings(1, unreadable.ReadSettings(() => ClaudeCodeSettingsState.NoStatusLine));
            var unreadableClick = unreadable.BeginClick(button);
            Assert.NotNull(unreadableClick);
            Assert.Equal(
                expected,
                unreadable.FinishClick(unreadable.InspectForClick(unreadableClick, () => ClaudeCodeSettingsState.Unreadable)));
            Assert.Equal(ClaudeCodeSetupStage.OpenFile, unreadable.Guide.Stage);

            var received = CreateManualChoiceSession();
            var receivedClick = received.BeginClick(button);
            Assert.NotNull(receivedClick);
            received.ObserveReceipt(2, PassiveReceiptStatus.Received);
            Assert.Equal(
                expected,
                received.FinishClick(received.InspectForClick(receivedClick, () => ClaudeCodeSettingsState.Unreadable)));

            var rechosen = CreateManualChoiceSession();
            var rechosenClick = rechosen.BeginClick(button);
            Assert.NotNull(rechosenClick);
            _ = rechosen.ChooseLayout(ClaudeCodeSetupLayout.EmptyFile);
            Assert.Equal(
                expected,
                rechosen.FinishClick(rechosen.InspectForClick(rechosenClick, () => ClaudeCodeSettingsState.Unreadable)));
        }
    }

    [Theory]
    [InlineData(ClaudeCodeSettingsState.Invalid, ClaudeCodeSettingsState.Unreadable)]
    [InlineData(ClaudeCodeSettingsState.NoFile, ClaudeCodeSettingsState.NoFile)]
    [InlineData(ClaudeCodeSettingsState.Unreadable, ClaudeCodeSettingsState.Invalid)]
    public void TwoConsecutiveFailuresPublishTheSecondKindButNotItsPredecessor(
        ClaudeCodeSettingsState first,
        ClaudeCodeSettingsState second)
    {
        var session = CreateSession();
        session.ObserveWatchSettings(1, session.ReadSettings(() => ClaudeCodeSettingsState.CurrentCommand));

        session.ObserveWatchSettings(2, session.ReadSettings(() => first));
        Assert.Equal(ClaudeCodeSettingsState.CurrentCommand, session.Guide.SettingsState);

        session.ObserveWatchSettings(3, session.ReadSettings(() => second));
        Assert.Equal(second, session.Guide.SettingsState);
    }

    [Fact]
    public void ReceiptReadGapAndValidRecoveryBreakTheFailureStreak()
    {
        var gapSession = CreateSession();
        gapSession.ObserveWatchSettings(1, gapSession.ReadSettings(() => ClaudeCodeSettingsState.CurrentCommand));
        gapSession.ObserveWatchSettings(2, gapSession.ReadSettings(() => ClaudeCodeSettingsState.Invalid));
        gapSession.ObserveWatchSettings(4, gapSession.ReadSettings(() => ClaudeCodeSettingsState.Unreadable));
        Assert.Equal(ClaudeCodeSettingsState.CurrentCommand, gapSession.Guide.SettingsState);
        gapSession.ObserveWatchSettings(5, gapSession.ReadSettings(() => ClaudeCodeSettingsState.Invalid));
        Assert.Equal(ClaudeCodeSettingsState.Invalid, gapSession.Guide.SettingsState);

        var recoverySession = CreateSession();
        recoverySession.ObserveWatchSettings(1, recoverySession.ReadSettings(() => ClaudeCodeSettingsState.CurrentCommand));
        recoverySession.ObserveWatchSettings(2, recoverySession.ReadSettings(() => ClaudeCodeSettingsState.Invalid));
        recoverySession.ObserveWatchSettings(3, recoverySession.ReadSettings(() => ClaudeCodeSettingsState.OldCommand));
        recoverySession.ObserveWatchSettings(4, recoverySession.ReadSettings(() => ClaudeCodeSettingsState.Invalid));
        Assert.Equal(ClaudeCodeSettingsState.OldCommand, recoverySession.Guide.SettingsState);
        recoverySession.ObserveWatchSettings(5, recoverySession.ReadSettings(() => ClaudeCodeSettingsState.Unreadable));
        Assert.Equal(ClaudeCodeSettingsState.Unreadable, recoverySession.Guide.SettingsState);
    }

    [Fact]
    public void FirstUnreadableWithWaitingShowsImmediatelyAndFirstProblemReceiptDoesNotWaitForFile()
    {
        var waiting = CreateSession();
        waiting.ObserveReceipt(1, PassiveReceiptStatus.Waiting);
        waiting.ObserveWatchSettings(1, waiting.ReadSettings(() => ClaudeCodeSettingsState.Unreadable));
        Assert.Equal(ClaudeCodeSettingsState.Unreadable, waiting.Guide.SettingsState);

        var problem = CreateSession();
        problem.ObserveReceipt(1, PassiveReceiptStatus.Conflict);
        problem.ObserveWatchSettings(1, problem.ReadSettings(() => ClaudeCodeSettingsState.Unreadable));
        Assert.Null(problem.Guide.SettingsState);
        Assert.Equal(PassiveReceiptStatus.Conflict, problem.Guide.Receipt);
        problem.ObserveWatchSettings(2, problem.ReadSettings(() => ClaudeCodeSettingsState.NoFile));
        Assert.Equal(ClaudeCodeSettingsState.NoFile, problem.Guide.SettingsState);

        var healthy = CreateSession();
        healthy.ObserveReceipt(1, PassiveReceiptStatus.Unavailable);
        healthy.ObserveWatchSettings(1, healthy.ReadSettings(() => ClaudeCodeSettingsState.CurrentCommand));
        Assert.Equal(ClaudeCodeSettingsState.CurrentCommand, healthy.Guide.SettingsState);
        Assert.Equal(PassiveReceiptStatus.Unavailable, healthy.Guide.Receipt);
    }

    [Theory]
    [InlineData(ClaudeCodeSettingsState.Invalid, ClaudeCodeSetupEffect.OpenDeclaredFile)]
    [InlineData(ClaudeCodeSettingsState.NoFile, ClaudeCodeSetupEffect.ShowChangedText)]
    [InlineData(ClaudeCodeSettingsState.Unreadable, ClaudeCodeSetupEffect.OpenDeclaredFile)]
    public void ClickAfterPendingFailureReadsRealFileImmediately(
        ClaudeCodeSettingsState clicked,
        ClaudeCodeSetupEffect expected)
    {
        var session = CreateSession();
        session.ObserveWatchSettings(1, session.ReadSettings(() => ClaudeCodeSettingsState.CurrentCommand));
        session.ObserveWatchSettings(2, session.ReadSettings(() => ClaudeCodeSettingsState.Invalid));
        var click = session.BeginClick(ClaudeCodeSetupButton.OpenFile);
        Assert.NotNull(click);

        var effect = session.FinishClick(session.InspectForClick(click, () => clicked));

        Assert.Equal(expected, effect);
        Assert.Equal(clicked, session.Guide.SettingsState);
    }

    [Fact]
    public void ClickValidBreaksOlderPendingAndNextFailureNeedsConfirmationAgain()
    {
        var session = CreateSession();
        session.ObserveWatchSettings(1, session.ReadSettings(() => ClaudeCodeSettingsState.CurrentCommand));
        session.ObserveWatchSettings(2, session.ReadSettings(() => ClaudeCodeSettingsState.Invalid));
        var click = session.BeginClick(ClaudeCodeSetupButton.OpenFile);
        Assert.NotNull(click);
        Assert.Equal(
            ClaudeCodeSetupEffect.ShowChangedText,
            session.FinishClick(session.InspectForClick(click, () => ClaudeCodeSettingsState.NoStatusLine)));
        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, session.Guide.SettingsState);

        session.ObserveWatchSettings(3, session.ReadSettings(() => ClaudeCodeSettingsState.Invalid));
        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, session.Guide.SettingsState);
        session.ObserveWatchSettings(4, session.ReadSettings(() => ClaudeCodeSettingsState.Unreadable));
        Assert.Equal(ClaudeCodeSettingsState.Unreadable, session.Guide.SettingsState);
    }

    [Theory]
    [InlineData(ClaudeCodeSetupButton.Copy)]
    [InlineData(ClaudeCodeSetupButton.OpenFile)]
    public void AnUndeliveredValidClickReadBetweenTwoWatchFailuresBreaksTheStreak(ClaudeCodeSetupButton button)
    {
        var session = CreateSession();
        session.ObserveWatchSettings(1, session.ReadSettings(() => ClaudeCodeSettingsState.EmptyObject));
        session.ObserveWatchSettings(2, session.ReadSettings(() => ClaudeCodeSettingsState.Invalid));
        var click = session.BeginClick(button);
        Assert.NotNull(click);
        var clickRead = session.InspectForClick(click, () => ClaudeCodeSettingsState.EmptyObject);
        session.ObserveWatchSettings(3, session.ReadSettings(() => ClaudeCodeSettingsState.Unreadable));

        Assert.Equal(ClaudeCodeSettingsState.EmptyObject, session.Guide.SettingsState);
        Assert.Equal(
            button == ClaudeCodeSetupButton.Copy
                ? ClaudeCodeSetupEffect.CopyShownText
                : ClaudeCodeSetupEffect.OpenDeclaredFile,
            session.FinishClick(clickRead));
        Assert.Equal(ClaudeCodeSettingsState.EmptyObject, session.Guide.SettingsState);

        session.ObserveWatchSettings(4, session.ReadSettings(() => ClaudeCodeSettingsState.Invalid));
        Assert.Equal(ClaudeCodeSettingsState.Invalid, session.Guide.SettingsState);
    }

    [Fact]
    public void EarlierClickUnderNewerPendingRetainsLaterCandidateAndCannotRevertConfirmedNewerState()
    {
        var pending = CreateSession();
        pending.ObserveWatchSettings(1, pending.ReadSettings(() => ClaudeCodeSettingsState.EmptyObject));
        var pendingClick = pending.BeginClick(ClaudeCodeSetupButton.OpenFile);
        Assert.NotNull(pendingClick);
        var pendingClickRead = pending.InspectForClick(pendingClick, () => ClaudeCodeSettingsState.NoStatusLine);
        pending.ObserveWatchSettings(2, pending.ReadSettings(() => ClaudeCodeSettingsState.Invalid));
        Assert.Equal(
            ClaudeCodeSetupEffect.ShowChangedText,
            pending.FinishClick(pendingClickRead));
        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, pending.Guide.SettingsState);
        pending.ObserveWatchSettings(3, pending.ReadSettings(() => ClaudeCodeSettingsState.Unreadable));
        Assert.Equal(ClaudeCodeSettingsState.Unreadable, pending.Guide.SettingsState);

        var confirmed = CreateSession();
        confirmed.ObserveWatchSettings(1, confirmed.ReadSettings(() => ClaudeCodeSettingsState.EmptyObject));
        var oldClick = confirmed.BeginClick(ClaudeCodeSetupButton.Copy);
        Assert.NotNull(oldClick);
        var oldClickRead = confirmed.InspectForClick(oldClick, () => ClaudeCodeSettingsState.NoStatusLine);
        confirmed.ObserveWatchSettings(2, confirmed.ReadSettings(() => ClaudeCodeSettingsState.Invalid));
        confirmed.ObserveWatchSettings(3, confirmed.ReadSettings(() => ClaudeCodeSettingsState.Unreadable));
        var effect = confirmed.FinishClick(oldClickRead);
        Assert.Equal(ClaudeCodeSetupEffect.NoAction, effect);
        Assert.Equal(ClaudeCodeSettingsState.Unreadable, confirmed.Guide.SettingsState);
    }

    [Fact]
    public void TwoClicksResolvedInReverseUseCurrentTextAndTheirOwnOriginalPlans()
    {
        var session = CreateSession();
        session.ObserveWatchSettings(1, session.ReadSettings(() => ClaudeCodeSettingsState.OldCommand));
        var first = session.BeginClick(ClaudeCodeSetupButton.Copy);
        Assert.NotNull(first);
        var firstRead = session.InspectForClick(first, () => ClaudeCodeSettingsState.OldCommand);
        session.ObserveWatchSettings(2, session.ReadSettings(() => ClaudeCodeSettingsState.NoStatusLine));
        var second = session.BeginClick(ClaudeCodeSetupButton.Copy);
        Assert.NotNull(second);

        var secondEffect = session.FinishClick(session.InspectForClick(second, () => ClaudeCodeSettingsState.NoStatusLine));
        var firstEffect = session.FinishClick(firstRead);

        Assert.Equal(ClaudeCodeSetupEffect.CopyShownText, secondEffect);
        Assert.Equal(ClaudeCodeSetupEffect.ShowChangedText, firstEffect);
        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, session.Guide.SettingsState);
    }

    [Fact]
    public void NoFolderClickIssuesNoSettingsObservation()
    {
        var session = new ClaudeCodeSetupSession(CreateSetup(hasSettingsFolder: false));
        session.ObserveReceipt(1, PassiveReceiptStatus.Waiting);
        Assert.Null(session.BeginClick(ClaudeCodeSetupButton.OpenFile));

        _ = session.ChooseLayout(ClaudeCodeSetupLayout.HasSettings);
        var click = session.BeginClick(ClaudeCodeSetupButton.Copy);
        Assert.NotNull(click);
        Assert.Equal(ClaudeCodeSetupEffect.CopyShownText, session.FinishClick(session.InspectForClick(
            click,
            () => throw new InvalidOperationException("No declared file may be read."))));
        Assert.Null(session.Guide.SettingsState);
    }

    [Fact]
    public void ExplicitSecondaryOpenOnlyTargetsDeclaredSettings()
    {
        var session = CreateSession();
        session.ObserveWatchSettings(1, session.ReadSettings(() => ClaudeCodeSettingsState.Invalid));
        session.ObserveReceipt(2, PassiveReceiptStatus.Received);
        var open = session.BeginClick(ClaudeCodeSetupButton.OpenFile);
        Assert.NotNull(open);
        Assert.Equal(
            ClaudeCodeSetupEffect.OpenDeclaredFile,
            session.FinishClick(session.InspectForClick(open, () => ClaudeCodeSettingsState.Invalid)));

        var connected = CreateSession();
        connected.ObserveWatchSettings(1, connected.ReadSettings(() => ClaudeCodeSettingsState.OldCommand));
        connected.ObserveReceipt(2, PassiveReceiptStatus.Received);
        var connectedOpen = connected.BeginClick(ClaudeCodeSetupButton.OpenFile);
        Assert.NotNull(connectedOpen);
        Assert.Equal(
            ClaudeCodeSetupEffect.OpenDeclaredFile,
            connected.FinishClick(connected.InspectForClick(connectedOpen, () => ClaudeCodeSettingsState.OldCommand)));

        var script = CreateSession();
        script.ObserveWatchSettings(1, script.ReadSettings(() => ClaudeCodeSettingsState.OtherStatusLine));
        var scriptOpen = script.BeginClick(ClaudeCodeSetupButton.OpenFile);
        Assert.NotNull(scriptOpen);
        Assert.Equal(
            ClaudeCodeSetupEffect.OpenDeclaredFile,
            script.FinishClick(script.InspectForClick(scriptOpen, () => ClaudeCodeSettingsState.OtherStatusLine)));

        var noFolder = new ClaudeCodeSetupSession(CreateSetup(hasSettingsFolder: false));
        Assert.Null(noFolder.BeginClick(ClaudeCodeSetupButton.OpenFile));
    }

    [Fact]
    public void ReceiptRecoveryToWaitingIsShownWhileFailureIsHeld()
    {
        var session = CreateSession();
        session.ObserveWatchSettings(1, session.ReadSettings(() => ClaudeCodeSettingsState.EmptyObject));
        session.ObserveReceipt(2, PassiveReceiptStatus.Conflict);
        session.ObserveWatchSettings(2, session.ReadSettings(() => ClaudeCodeSettingsState.Invalid));
        Assert.Equal(ClaudeCodeSettingsState.EmptyObject, session.Guide.SettingsState);

        session.ObserveReceipt(3, PassiveReceiptStatus.Waiting);

        Assert.Equal(PassiveReceiptStatus.Waiting, session.Guide.Receipt);
        Assert.Equal(ClaudeCodeSettingsState.EmptyObject, session.Guide.SettingsState);
        Assert.Equal("Not saved yet", session.Guide.ReceiptText);
    }

    private static ClaudeCodeSetupSession CreateSession() => new(CreateSetup());

    private static ClaudeCodeSetupSession CreateManualChoiceSession()
    {
        var session = CreateSession();
        session.ObserveWatchSettings(1, session.ReadSettings(() => ClaudeCodeSettingsState.Unreadable));
        _ = session.ChooseLayout(ClaudeCodeSetupLayout.HasSettings);
        return session;
    }

    private static ClaudeCodeSetupPresentation CreateSetup(
        bool hasSettingsFolder = true,
        string commandSuffix = "")
    {
        var command = $"{Command}{commandSuffix}";
        return ClaudeCodeSetupPresentation.Unavailable with
        {
            IsAvailable = true,
            Command = command,
            SettingsPath = hasSettingsFolder ? @"C:\Synthetic\settings.json" : "settings.json",
        };
    }
}
