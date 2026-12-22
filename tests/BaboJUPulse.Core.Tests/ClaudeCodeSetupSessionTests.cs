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
    public void WatchSampleArrivingDuringAPendingClickWinsAndClickDoesNothing()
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
        Assert.False(click.Accepted);
        Assert.Equal(ClaudeCodeSettingsState.OldCommand, session.Guide.SettingsState);
    }

    [Fact]
    public void OlderClickResultAfterANewerSampleIsDropped()
    {
        var session = CreateSession();
        var clickGuide = session.Guide;
        var clickStart = session.BeginInspection();
        var sampleStart = session.BeginInspection();
        _ = session.ApplySample(
            sampleStart,
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, ClaudeCodeSettingsState.Invalid));

        var click = session.ApplyInspection(clickStart, clickGuide, ClaudeCodeSettingsState.Unreadable);

        Assert.False(click.Accepted);
        Assert.Equal(ClaudeCodeSettingsState.Invalid, session.Guide.SettingsState);
    }

    [Fact]
    public void ConnectedQueuedDuringAClickWinsAndClickDoesNotAct()
    {
        var session = CreateSession();
        var clickGuide = session.Guide;
        var clickStart = session.BeginInspection();
        var connectedStart = session.BeginInspection();
        _ = session.ApplySample(
            connectedStart,
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Received, SettingsState: null));

        var click = session.ApplyInspection(clickStart, clickGuide, ClaudeCodeSettingsState.OldCommand);

        Assert.False(click.Accepted);
        Assert.True(session.Guide.IsConnected);
        Assert.Equal("Connected", session.Guide.ReceiptText);
    }

    [Fact]
    public void DoubleClickKeepsOnlyTheNewerClickResult()
    {
        var session = CreateSession();
        var clickGuide = session.Guide;
        var firstStart = session.BeginInspection();
        var secondStart = session.BeginInspection();

        var second = session.ApplyInspection(secondStart, clickGuide, ClaudeCodeSettingsState.OldCommand);
        var first = session.ApplyInspection(firstStart, clickGuide, ClaudeCodeSettingsState.Unreadable);

        Assert.True(second.Accepted);
        Assert.False(first.Accepted);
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
