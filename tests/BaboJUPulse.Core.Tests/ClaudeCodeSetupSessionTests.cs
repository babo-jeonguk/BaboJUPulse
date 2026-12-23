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
        var watchStart = session.BeginSettingsRead();

        session.ObserveWatchSettings(1, watchStart, ClaudeCodeSettingsState.OldCommand);
        var effect = session.FinishClick(click, ClaudeCodeSettingsState.NoStatusLine);

        Assert.Equal(ClaudeCodeSetupEffect.ShowChangedText, effect);
        Assert.Equal(ClaudeCodeSettingsState.OldCommand, session.Guide.SettingsState);
    }

    [Fact]
    public void ReceiptOnlyCannotAdvanceSettingsOrderAndReceivedCannotBeCleared()
    {
        var session = CreateSession();
        session.ObserveWatchSettings(1, session.BeginSettingsRead(), ClaudeCodeSettingsState.OldCommand);
        var clickGuide = session.Guide;
        var click = session.BeginClick(ClaudeCodeSetupButton.Copy);
        Assert.NotNull(click);

        session.ObserveReceipt(2, PassiveReceiptStatus.Received);
        var effect = session.FinishClick(click, ClaudeCodeSettingsState.NoStatusLine);

        Assert.Equal(ClaudeCodeSetupEffect.ShowChangedText, effect);
        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, session.Guide.SettingsState);
        Assert.True(session.Guide.IsConnected);
        Assert.Equal("Connected", session.Guide.ReceiptText);
        session.ObserveReceipt(3, PassiveReceiptStatus.Waiting);
        Assert.True(session.Guide.IsConnected);
        Assert.Equal("Connected", session.Guide.ReceiptText);

        var unchanged = CreateSession();
        unchanged.ObserveWatchSettings(1, unchanged.BeginSettingsRead(), ClaudeCodeSettingsState.OldCommand);
        var unchangedClick = unchanged.BeginClick(ClaudeCodeSetupButton.Copy);
        Assert.NotNull(unchangedClick);
        unchanged.ObserveReceipt(2, PassiveReceiptStatus.Received);
        var unchangedEffect = unchanged.FinishClick(
            unchangedClick,
            ClaudeCodeSettingsState.OldCommand);
        Assert.Equal(ClaudeCodeSetupEffect.CopyShownText, unchangedEffect);
        Assert.Equal(clickGuide.CopyText, unchanged.Guide.CopyText);
    }

    [Fact]
    public void OlderClickAfterNewerSampleContinuesWithProceedOutcome()
    {
        var session = CreateSession();
        session.ObserveWatchSettings(1, session.BeginSettingsRead(), ClaudeCodeSettingsState.NoStatusLine);
        var click = session.BeginClick(ClaudeCodeSetupButton.Copy);
        Assert.NotNull(click);
        session.ObserveReceipt(2, PassiveReceiptStatus.Received);

        var effect = session.FinishClick(click, ClaudeCodeSettingsState.NoStatusLine);

        Assert.Equal(ClaudeCodeSetupEffect.CopyShownText, effect);
        Assert.True(session.Guide.IsConnected);
    }

    [Fact]
    public void OlderClickAfterNewerSampleContinuesWithShowUpdatedStateOutcome()
    {
        var session = CreateSession();
        var click = session.BeginClick(ClaudeCodeSetupButton.Copy);
        Assert.NotNull(click);
        var watchStart = session.BeginSettingsRead();
        session.ObserveWatchSettings(1, watchStart, ClaudeCodeSettingsState.Invalid);

        var effect = session.FinishClick(click, ClaudeCodeSettingsState.Unreadable);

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
            session.FinishClick(click, ClaudeCodeSettingsState.NoStatusLine));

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
        _ = session.FinishClick(click, ClaudeCodeSettingsState.NoStatusLine);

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
        session.ObserveWatchSettings(1, session.BeginSettingsRead(), ClaudeCodeSettingsState.NoStatusLine);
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

        var secondEffect = session.FinishClick(second, ClaudeCodeSettingsState.OldCommand);
        var firstEffect = session.FinishClick(first, ClaudeCodeSettingsState.Unreadable);

        Assert.Equal(ClaudeCodeSetupEffect.ShowChangedText, secondEffect);
        Assert.Equal(ClaudeCodeSetupEffect.ShowChangedText, firstEffect);
        Assert.Equal(ClaudeCodeSettingsState.OldCommand, session.Guide.SettingsState);
    }

    [Fact]
    public void ClosedSessionDropsResultsStartsNothingAndIgnoresMutations()
    {
        var session = CreateSession();
        var start = session.BeginSettingsRead();
        var click = session.BeginClick(ClaudeCodeSetupButton.OpenFile);
        Assert.NotNull(click);
        var before = session.Guide;
        session.Close();

        session.ObserveReceipt(1, PassiveReceiptStatus.Received);
        session.ObserveWatchSettings(1, start, ClaudeCodeSettingsState.OldCommand);

        Assert.Equal(0, session.BeginSettingsRead());
        Assert.Null(session.BeginClick(ClaudeCodeSetupButton.Copy));
        Assert.Equal(
            ClaudeCodeSetupEffect.NoAction,
            session.FinishClick(click, ClaudeCodeSettingsState.Invalid));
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
            var oldStart = oldSession.BeginSettingsRead();
            var oldClick = oldSession.BeginClick(ClaudeCodeSetupButton.OpenFile);
            Assert.NotNull(oldClick);
            oldSession.Close();
            var newSession = new ClaudeCodeSetupSession(reopenedSetup);

            oldSession.ObserveReceipt(1, PassiveReceiptStatus.Received);
            oldSession.ObserveWatchSettings(1, oldStart, ClaudeCodeSettingsState.OldCommand);
            Assert.Equal(
                ClaudeCodeSetupEffect.NoAction,
                oldSession.FinishClick(oldClick, ClaudeCodeSettingsState.NoStatusLine));
            Assert.Equal(
                ClaudeCodeSetupEffect.NoAction,
                newSession.FinishClick(oldClick, ClaudeCodeSettingsState.NoStatusLine));
            newSession.ObserveWatchSettings(1, newSession.BeginSettingsRead(), ClaudeCodeSettingsState.NoStatusLine);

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
        var watchStart = session.BeginSettingsRead();
        session.ObserveWatchSettings(1, watchStart, ClaudeCodeSettingsState.OldCommand);

        var effect = session.FinishClick(click, ClaudeCodeSettingsState.OldCommand);

        Assert.Equal(ClaudeCodeSetupEffect.ShowChangedText, effect);
        Assert.Equal(ClaudeCodeSettingsState.OldCommand, session.Guide.SettingsState);
    }

    [Fact]
    public void RepeatedEqualValidStateCommitsOrderWithoutChangingTheGuide()
    {
        var session = CreateSession();
        session.ObserveWatchSettings(1, session.BeginSettingsRead(), ClaudeCodeSettingsState.NoStatusLine);
        var click = session.BeginClick(ClaudeCodeSetupButton.Copy);
        Assert.NotNull(click);
        var before = session.Guide;
        var watchStart = session.BeginSettingsRead();

        session.ObserveWatchSettings(2, watchStart, ClaudeCodeSettingsState.NoStatusLine);

        Assert.Equal(before, session.Guide);
        var effect = session.FinishClick(click, ClaudeCodeSettingsState.OldCommand);
        Assert.Equal(ClaudeCodeSetupEffect.CopyShownText, effect);
        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, session.Guide.SettingsState);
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
        session.ObserveWatchSettings(1, session.BeginSettingsRead(), ClaudeCodeSettingsState.CurrentCommand);

        session.ObserveWatchSettings(2, session.BeginSettingsRead(), first);
        Assert.Equal(ClaudeCodeSettingsState.CurrentCommand, session.Guide.SettingsState);

        session.ObserveWatchSettings(3, session.BeginSettingsRead(), second);
        Assert.Equal(second, session.Guide.SettingsState);
    }

    [Fact]
    public void ReceiptReadGapAndValidRecoveryBreakTheFailureStreak()
    {
        var gapSession = CreateSession();
        gapSession.ObserveWatchSettings(1, gapSession.BeginSettingsRead(), ClaudeCodeSettingsState.CurrentCommand);
        gapSession.ObserveWatchSettings(2, gapSession.BeginSettingsRead(), ClaudeCodeSettingsState.Invalid);
        gapSession.ObserveWatchSettings(4, gapSession.BeginSettingsRead(), ClaudeCodeSettingsState.Unreadable);
        Assert.Equal(ClaudeCodeSettingsState.CurrentCommand, gapSession.Guide.SettingsState);
        gapSession.ObserveWatchSettings(5, gapSession.BeginSettingsRead(), ClaudeCodeSettingsState.Invalid);
        Assert.Equal(ClaudeCodeSettingsState.Invalid, gapSession.Guide.SettingsState);

        var recoverySession = CreateSession();
        recoverySession.ObserveWatchSettings(1, recoverySession.BeginSettingsRead(), ClaudeCodeSettingsState.CurrentCommand);
        recoverySession.ObserveWatchSettings(2, recoverySession.BeginSettingsRead(), ClaudeCodeSettingsState.Invalid);
        recoverySession.ObserveWatchSettings(3, recoverySession.BeginSettingsRead(), ClaudeCodeSettingsState.OldCommand);
        recoverySession.ObserveWatchSettings(4, recoverySession.BeginSettingsRead(), ClaudeCodeSettingsState.Invalid);
        Assert.Equal(ClaudeCodeSettingsState.OldCommand, recoverySession.Guide.SettingsState);
        recoverySession.ObserveWatchSettings(5, recoverySession.BeginSettingsRead(), ClaudeCodeSettingsState.Unreadable);
        Assert.Equal(ClaudeCodeSettingsState.Unreadable, recoverySession.Guide.SettingsState);
    }

    [Fact]
    public void FirstUnreadableWithWaitingShowsImmediatelyAndFirstProblemReceiptDoesNotWaitForFile()
    {
        var waiting = CreateSession();
        waiting.ObserveReceipt(1, PassiveReceiptStatus.Waiting);
        waiting.ObserveWatchSettings(1, waiting.BeginSettingsRead(), ClaudeCodeSettingsState.Unreadable);
        Assert.Equal(ClaudeCodeSettingsState.Unreadable, waiting.Guide.SettingsState);

        var problem = CreateSession();
        problem.ObserveReceipt(1, PassiveReceiptStatus.Conflict);
        problem.ObserveWatchSettings(1, problem.BeginSettingsRead(), ClaudeCodeSettingsState.Unreadable);
        Assert.Null(problem.Guide.SettingsState);
        Assert.Equal(PassiveReceiptStatus.Conflict, problem.Guide.Receipt);
        problem.ObserveWatchSettings(2, problem.BeginSettingsRead(), ClaudeCodeSettingsState.NoFile);
        Assert.Equal(ClaudeCodeSettingsState.NoFile, problem.Guide.SettingsState);

        var healthy = CreateSession();
        healthy.ObserveReceipt(1, PassiveReceiptStatus.Unavailable);
        healthy.ObserveWatchSettings(1, healthy.BeginSettingsRead(), ClaudeCodeSettingsState.CurrentCommand);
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
        session.ObserveWatchSettings(1, session.BeginSettingsRead(), ClaudeCodeSettingsState.CurrentCommand);
        session.ObserveWatchSettings(2, session.BeginSettingsRead(), ClaudeCodeSettingsState.Invalid);
        var click = session.BeginClick(ClaudeCodeSetupButton.OpenFile);
        Assert.NotNull(click);

        var effect = session.FinishClick(click, clicked);

        Assert.Equal(expected, effect);
        Assert.Equal(clicked, session.Guide.SettingsState);
    }

    [Fact]
    public void ClickValidBreaksOlderPendingAndNextFailureNeedsConfirmationAgain()
    {
        var session = CreateSession();
        session.ObserveWatchSettings(1, session.BeginSettingsRead(), ClaudeCodeSettingsState.CurrentCommand);
        session.ObserveWatchSettings(2, session.BeginSettingsRead(), ClaudeCodeSettingsState.Invalid);
        var click = session.BeginClick(ClaudeCodeSetupButton.OpenFile);
        Assert.NotNull(click);
        Assert.Equal(
            ClaudeCodeSetupEffect.ShowChangedText,
            session.FinishClick(click, ClaudeCodeSettingsState.NoStatusLine));
        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, session.Guide.SettingsState);

        session.ObserveWatchSettings(3, session.BeginSettingsRead(), ClaudeCodeSettingsState.Invalid);
        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, session.Guide.SettingsState);
        session.ObserveWatchSettings(4, session.BeginSettingsRead(), ClaudeCodeSettingsState.Unreadable);
        Assert.Equal(ClaudeCodeSettingsState.Unreadable, session.Guide.SettingsState);
    }

    [Fact]
    public void EarlierClickUnderNewerPendingRetainsLaterCandidateAndCannotRevertConfirmedNewerState()
    {
        var pending = CreateSession();
        pending.ObserveWatchSettings(1, pending.BeginSettingsRead(), ClaudeCodeSettingsState.EmptyObject);
        var pendingClick = pending.BeginClick(ClaudeCodeSetupButton.OpenFile);
        Assert.NotNull(pendingClick);
        pending.ObserveWatchSettings(2, pending.BeginSettingsRead(), ClaudeCodeSettingsState.Invalid);
        Assert.Equal(
            ClaudeCodeSetupEffect.ShowChangedText,
            pending.FinishClick(pendingClick, ClaudeCodeSettingsState.NoStatusLine));
        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, pending.Guide.SettingsState);
        pending.ObserveWatchSettings(3, pending.BeginSettingsRead(), ClaudeCodeSettingsState.Unreadable);
        Assert.Equal(ClaudeCodeSettingsState.Unreadable, pending.Guide.SettingsState);

        var confirmed = CreateSession();
        confirmed.ObserveWatchSettings(1, confirmed.BeginSettingsRead(), ClaudeCodeSettingsState.EmptyObject);
        var oldClick = confirmed.BeginClick(ClaudeCodeSetupButton.Copy);
        Assert.NotNull(oldClick);
        confirmed.ObserveWatchSettings(2, confirmed.BeginSettingsRead(), ClaudeCodeSettingsState.Invalid);
        confirmed.ObserveWatchSettings(3, confirmed.BeginSettingsRead(), ClaudeCodeSettingsState.Unreadable);
        var effect = confirmed.FinishClick(oldClick, ClaudeCodeSettingsState.NoStatusLine);
        Assert.Equal(ClaudeCodeSetupEffect.ShowChangedText, effect);
        Assert.Equal(ClaudeCodeSettingsState.Unreadable, confirmed.Guide.SettingsState);
    }

    [Fact]
    public void TwoClicksResolvedInReverseUseCurrentTextAndTheirOwnOriginalPlans()
    {
        var session = CreateSession();
        session.ObserveWatchSettings(1, session.BeginSettingsRead(), ClaudeCodeSettingsState.OldCommand);
        var first = session.BeginClick(ClaudeCodeSetupButton.Copy);
        Assert.NotNull(first);
        session.ObserveWatchSettings(2, session.BeginSettingsRead(), ClaudeCodeSettingsState.NoStatusLine);
        var second = session.BeginClick(ClaudeCodeSetupButton.Copy);
        Assert.NotNull(second);

        var secondEffect = session.FinishClick(second, ClaudeCodeSettingsState.NoStatusLine);
        var firstEffect = session.FinishClick(first, ClaudeCodeSettingsState.OldCommand);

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
        Assert.Equal(ClaudeCodeSetupEffect.CopyShownText, session.FinishManualClick(click));
        Assert.Null(session.Guide.SettingsState);
    }

    [Fact]
    public void ExplicitSecondaryOpenOnlyTargetsDeclaredSettings()
    {
        var session = CreateSession();
        session.ObserveWatchSettings(1, session.BeginSettingsRead(), ClaudeCodeSettingsState.Invalid);
        session.ObserveReceipt(2, PassiveReceiptStatus.Received);
        var open = session.BeginClick(ClaudeCodeSetupButton.OpenFile);
        Assert.NotNull(open);
        Assert.Equal(
            ClaudeCodeSetupEffect.OpenDeclaredFile,
            session.FinishClick(open, ClaudeCodeSettingsState.Invalid));

        var connected = CreateSession();
        connected.ObserveWatchSettings(1, connected.BeginSettingsRead(), ClaudeCodeSettingsState.OldCommand);
        connected.ObserveReceipt(2, PassiveReceiptStatus.Received);
        var connectedOpen = connected.BeginClick(ClaudeCodeSetupButton.OpenFile);
        Assert.NotNull(connectedOpen);
        Assert.Equal(
            ClaudeCodeSetupEffect.OpenDeclaredFile,
            connected.FinishClick(connectedOpen, ClaudeCodeSettingsState.OldCommand));

        var script = CreateSession();
        script.ObserveWatchSettings(1, script.BeginSettingsRead(), ClaudeCodeSettingsState.OtherStatusLine);
        var scriptOpen = script.BeginClick(ClaudeCodeSetupButton.OpenFile);
        Assert.NotNull(scriptOpen);
        Assert.Equal(
            ClaudeCodeSetupEffect.OpenDeclaredFile,
            script.FinishClick(scriptOpen, ClaudeCodeSettingsState.OtherStatusLine));

        var noFolder = new ClaudeCodeSetupSession(CreateSetup(hasSettingsFolder: false));
        Assert.Null(noFolder.BeginClick(ClaudeCodeSetupButton.OpenFile));
    }

    [Fact]
    public void ReceiptRecoveryToWaitingIsShownWhileFailureIsHeld()
    {
        var session = CreateSession();
        session.ObserveWatchSettings(1, session.BeginSettingsRead(), ClaudeCodeSettingsState.EmptyObject);
        session.ObserveReceipt(2, PassiveReceiptStatus.Conflict);
        session.ObserveWatchSettings(2, session.BeginSettingsRead(), ClaudeCodeSettingsState.Invalid);
        Assert.Equal(ClaudeCodeSettingsState.EmptyObject, session.Guide.SettingsState);

        session.ObserveReceipt(3, PassiveReceiptStatus.Waiting);

        Assert.Equal(PassiveReceiptStatus.Waiting, session.Guide.Receipt);
        Assert.Equal(ClaudeCodeSettingsState.EmptyObject, session.Guide.SettingsState);
        Assert.Equal("Not saved yet", session.Guide.ReceiptText);
    }

    private static ClaudeCodeSetupSession CreateSession() => new(CreateSetup());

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
