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
        var clickGuide = session.Guide;
        var clickStart = session.BeginInspection();
        var watchStart = session.BeginInspection();

        var watch = session.ApplySample(
            watchStart,
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, ClaudeCodeSettingsState.OldCommand));
        var click = session.ApplyInspection(clickStart, clickGuide, ClaudeCodeSettingsState.NoStatusLine);

        Assert.True(watch.Accepted);
        Assert.True(click.Accepted);
        Assert.False(click.Changed);
        Assert.Equal(ClaudeCodeSetupReinspectionOutcome.TextChanged, click.Outcome);
        Assert.Equal(ClaudeCodeSettingsState.OldCommand, session.Guide.SettingsState);
    }

    [Fact]
    public void ReceiptOnlySampleDoesNotMakeAnOlderOpenClickSeemCurrent()
    {
        var session = CreateSession();
        var initialStart = session.BeginInspection();
        _ = session.ApplySample(
            initialStart,
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, ClaudeCodeSettingsState.OldCommand));
        _ = session.MarkCopied();
        var clickGuide = session.Guide;
        Assert.True(clickGuide.IsCopied);

        var clickStart = session.BeginInspection();
        var receivedStart = session.BeginInspection();
        var received = session.ApplySample(
            receivedStart,
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Received, SettingsState: null));
        var click = session.ApplyInspection(clickStart, clickGuide, ClaudeCodeSettingsState.NoStatusLine);

        Assert.True(received.Accepted);
        Assert.True(received.Changed);
        Assert.True(click.Accepted);
        Assert.Equal(ClaudeCodeSetupReinspectionOutcome.TextChanged, click.Outcome);
        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, session.Guide.SettingsState);
        Assert.True(session.Guide.IsConnected);
        Assert.Equal("Connected", session.Guide.ReceiptText);
    }

    [Fact]
    public void OlderClickAfterNewerSampleContinuesWithProceedOutcome()
    {
        var session = CreateSession();
        _ = session.ApplyInspection(
            session.BeginInspection(),
            session.Guide,
            ClaudeCodeSettingsState.NoStatusLine);
        var clickGuide = session.Guide;
        var clickStart = session.BeginInspection();
        var watchStart = session.BeginInspection();
        _ = session.ApplySample(
            watchStart,
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Received, SettingsState: null));

        var result = session.ApplyInspection(clickStart, clickGuide, ClaudeCodeSettingsState.NoStatusLine);

        Assert.True(result.Accepted);
        Assert.False(result.Changed);
        Assert.Equal(ClaudeCodeSetupReinspectionOutcome.Proceed, result.Outcome);
        Assert.True(result.Guide.IsConnected);
        Assert.Equal(clickGuide.CopyText, result.Guide.CopyText);
    }

    [Fact]
    public void OlderClickAfterNewerSampleContinuesWithShowUpdatedStateOutcome()
    {
        var session = CreateSession();
        var clickGuide = session.Guide;
        var clickStart = session.BeginInspection();
        var sampleStart = session.BeginInspection();
        _ = session.ApplySample(
            sampleStart,
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, ClaudeCodeSettingsState.Invalid));

        var result = session.ApplyInspection(clickStart, clickGuide, ClaudeCodeSettingsState.Unreadable);

        Assert.True(result.Accepted);
        Assert.False(result.Changed);
        Assert.Equal(ClaudeCodeSetupReinspectionOutcome.ShowUpdatedState, result.Outcome);
        Assert.Equal(ClaudeCodeSettingsState.Invalid, session.Guide.SettingsState);
    }

    [Fact]
    public void ReceivedSampleAfterAnOlderAppliedClickStillShowsConnected()
    {
        var session = CreateSession();
        var clickGuide = session.Guide;
        var watchStart = session.BeginInspection();
        var clickStart = session.BeginInspection();
        var click = session.ApplyInspection(
            clickStart,
            clickGuide,
            ClaudeCodeSettingsState.NoStatusLine);

        var sample = session.ApplySample(
            watchStart,
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Received, SettingsState: null));

        Assert.True(click.Accepted);
        Assert.True(sample.Accepted);
        Assert.True(sample.Changed);
        Assert.True(session.Guide.IsConnected);
        Assert.Equal("Connected", session.Guide.ReceiptText);
        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, session.Guide.SettingsState);
    }

    [Fact]
    public void ConflictSampleAfterAnOlderAppliedClickStillShowsConflict()
    {
        var session = CreateSession();
        var clickGuide = session.Guide;
        var watchStart = session.BeginInspection();
        var clickStart = session.BeginInspection();
        _ = session.ApplyInspection(
            clickStart,
            clickGuide,
            ClaudeCodeSettingsState.NoStatusLine);

        var sample = session.ApplySample(
            watchStart,
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Conflict, ClaudeCodeSettingsState.OldCommand));

        Assert.True(sample.Accepted);
        Assert.True(sample.Changed);
        Assert.Equal(PassiveReceiptStatus.Conflict, session.Guide.Receipt);
        Assert.Equal("Two sessions disagree. Use one at a time.", session.Guide.ReceiptText);
        Assert.Equal(ClaudeCodeSetupPillTone.Critical, session.Guide.PillTone);
        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, session.Guide.SettingsState);
    }

    [Fact]
    public void OlderWatchReceiptDoesNotReplaceANewerWatchReceipt()
    {
        var session = CreateSession();
        var olderStart = session.BeginInspection();
        var newerStart = session.BeginInspection();
        _ = session.ApplySample(
            newerStart,
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Conflict, ClaudeCodeSettingsState.NoStatusLine));

        var older = session.ApplySample(
            olderStart,
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Unavailable, ClaudeCodeSettingsState.OldCommand));

        Assert.False(older.Accepted);
        Assert.False(older.Changed);
        Assert.Equal(PassiveReceiptStatus.Conflict, session.Guide.Receipt);
        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, session.Guide.SettingsState);
    }

    [Fact]
    public void DoubleClickKeepsTheNewerStateAndClassifiesAgainstTheNewerState()
    {
        var session = CreateSession();
        var clickGuide = session.Guide;
        var firstStart = session.BeginInspection();
        var secondStart = session.BeginInspection();

        var second = session.ApplyInspection(secondStart, clickGuide, ClaudeCodeSettingsState.OldCommand);
        var first = session.ApplyInspection(firstStart, clickGuide, ClaudeCodeSettingsState.Unreadable);

        Assert.True(second.Accepted);
        Assert.True(first.Accepted);
        Assert.False(first.Changed);
        Assert.Equal(ClaudeCodeSetupReinspectionOutcome.TextChanged, first.Outcome);
        Assert.Equal(ClaudeCodeSettingsState.OldCommand, session.Guide.SettingsState);
    }

    [Fact]
    public void ClosedSessionDropsResultsAndStartsNoInspection()
    {
        var session = CreateSession();
        var start = session.BeginInspection();
        session.Close();

        var sample = session.ApplySample(
            start,
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, ClaudeCodeSettingsState.OldCommand));
        var click = session.ApplyInspection(start, session.Guide, ClaudeCodeSettingsState.Invalid);

        Assert.Equal(0, session.BeginInspection());
        Assert.False(sample.Accepted);
        Assert.False(click.Accepted);
        Assert.Equal(ClaudeCodeSetupPillTone.Neutral, session.Guide.PillTone);
    }

    [Fact]
    public void ReopeningTheSameAccountUsesAnIndependentSession()
    {
        var setup = CreateSetup();
        var oldSession = new ClaudeCodeSetupSession(setup);
        var oldStart = oldSession.BeginInspection();
        oldSession.Close();
        var newSession = new ClaudeCodeSetupSession(setup);

        var oldResult = oldSession.ApplySample(
            oldStart,
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, ClaudeCodeSettingsState.OldCommand));
        var newStart = newSession.BeginInspection();
        var newResult = newSession.ApplySample(
            newStart,
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, ClaudeCodeSettingsState.NoStatusLine));

        Assert.False(oldResult.Accepted);
        Assert.True(newResult.Accepted);
        Assert.Equal(ClaudeCodeSettingsState.NoStatusLine, newSession.Guide.SettingsState);
        Assert.NotEqual(ClaudeCodeSettingsState.OldCommand, oldSession.Guide.SettingsState);
    }

    [Fact]
    public void ClickDecisionUsesClickTimeTextEvenWhenWatchAlreadyPaintedTheNewState()
    {
        var session = CreateSession();
        var clickGuide = session.Guide;
        var watchStart = session.BeginInspection();
        var clickStart = session.BeginInspection();
        _ = session.ApplySample(
            watchStart,
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, ClaudeCodeSettingsState.OldCommand));

        var result = session.ApplyInspection(
            clickStart,
            clickGuide,
            ClaudeCodeSettingsState.OldCommand);

        Assert.True(result.Accepted);
        Assert.False(result.Changed);
        Assert.Equal(ClaudeCodeSetupReinspectionOutcome.TextChanged, result.Outcome);
        Assert.Equal(ClaudeCodeSettingsState.OldCommand, result.Guide.SettingsState);
    }

    [Fact]
    public void UnchangedSampleIsAcceptedButNotChangedForTheView()
    {
        var session = CreateSession();
        var start = session.BeginInspection();
        var sample = new ClaudeCodeSetupSample(
            PassiveReceiptStatus.Waiting,
            ClaudeCodeSettingsState.NoStatusLine);

        _ = session.ApplySample(start, sample);
        var second = session.ApplySample(session.BeginInspection(), sample);

        Assert.True(second.Accepted);
        Assert.False(second.Changed);
    }

    private static ClaudeCodeSetupSession CreateSession() => new(CreateSetup());

    private static ClaudeCodeSetupPresentation CreateSetup() =>
        ClaudeCodeSetupPresentation.Unavailable with
        {
            IsAvailable = true,
            Command = Command,
            SettingsPath = @"C:\Synthetic\settings.json",
        };
}
