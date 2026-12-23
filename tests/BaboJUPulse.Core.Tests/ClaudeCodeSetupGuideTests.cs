using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeSetupGuideTests
{
    private const string Command =
        "powershell -NoProfile -Command \"& 'C:/My Tools/helper.exe' --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222\"";

    [Theory]
    [InlineData(ClaudeCodeSettingsState.NoFile, "Not saved yet", ClaudeCodeSetupPillTone.Neutral)]
    [InlineData(ClaudeCodeSettingsState.NoStatusLine, "Not saved yet", ClaudeCodeSetupPillTone.Neutral)]
    [InlineData(ClaudeCodeSettingsState.EmptyObject, "Not saved yet", ClaudeCodeSetupPillTone.Neutral)]
    [InlineData(ClaudeCodeSettingsState.OldCommand, "Old command", ClaudeCodeSetupPillTone.Caution)]
    [InlineData(ClaudeCodeSettingsState.OtherStatusLine, "Other status line in use", ClaudeCodeSetupPillTone.Caution)]
    [InlineData(ClaudeCodeSettingsState.Invalid, "Fix settings.json", ClaudeCodeSetupPillTone.Critical)]
    [InlineData(ClaudeCodeSettingsState.Unreadable, "Can't read settings.json", ClaudeCodeSetupPillTone.Caution)]
    [InlineData(ClaudeCodeSettingsState.CurrentCommand, "Saved. Run Claude Code", ClaudeCodeSetupPillTone.Accent)]
    public void PillNamesTheSavedStateAndTone(
        ClaudeCodeSettingsState state,
        string label,
        ClaudeCodeSetupPillTone tone)
    {
        var guide = CreateGuide(state);

        Assert.Equal(label, guide.ReceiptText);
        Assert.Equal(tone, guide.PillTone);
    }

    [Fact]
    public void BeforeTheFirstCheckShowsCheckingNeutral()
    {
        var guide = CreateGuide();

        Assert.Equal("Checking", guide.ReceiptText);
        Assert.Equal(ClaudeCodeSetupPillTone.Neutral, guide.PillTone);
        Assert.False(guide.CanCopy);
        Assert.Equal(string.Empty, guide.CopyText);
        AssertSteps(guide, ClaudeCodeSetupStepState.Pending, ClaudeCodeSetupStepState.Pending, ClaudeCodeSetupStepState.Pending);
    }

    [Fact]
    public void AReceivedReceiptWinsOverEveryFileState()
    {
        foreach (var state in Enum.GetValues<ClaudeCodeSettingsState>())
        {
            var guide = CreateGuide(state).WithReceipt(PassiveReceiptStatus.Received);

            Assert.Equal("Connected", guide.ReceiptText);
            Assert.Equal(ClaudeCodeSetupPillTone.Healthy, guide.PillTone);
            Assert.True(guide.IsConnected);
            AssertSteps(guide, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Done);
        }

        var received = CreateGuide(ClaudeCodeSettingsState.CurrentCommand)
            .WithReceipt(PassiveReceiptStatus.Received);
        var later = received.WithSettingsState(ClaudeCodeSettingsState.Invalid);

        Assert.True(later.IsConnected);
        Assert.Equal("Connected", later.ReceiptText);

        var noFolder = CreateGuide(hasSettingsFolder: false)
            .WithLayoutChoice(ClaudeCodeSetupLayout.HasSettings)
            .WithReceipt(PassiveReceiptStatus.Received);
        Assert.False(noFolder.HasLayoutChoice);
        Assert.Equal(string.Empty, noFolder.CopyText);
    }

    [Theory]
    [InlineData(PassiveReceiptStatus.Conflict, "Two sessions disagree. Use one at a time.")]
    [InlineData(PassiveReceiptStatus.Unavailable, "Can't read this account's capture.")]
    public void CaptureProblemsKeepTheirTextAndNeverShowConnected(
        PassiveReceiptStatus receipt,
        string expected)
    {
        var guide = CreateGuide(ClaudeCodeSettingsState.CurrentCommand).WithReceipt(receipt);

        Assert.True(guide.HasReceiptProblem);
        Assert.False(guide.IsConnected);
        Assert.Equal(expected, guide.ReceiptText);
        Assert.Equal(ClaudeCodeSetupPillTone.Critical, guide.PillTone);
    }

    [Fact]
    public void OnlyAReceiptCompletesPastingAndUse()
    {
        var start = CreateGuide(ClaudeCodeSettingsState.NoStatusLine);
        AssertSteps(start, ClaudeCodeSetupStepState.Current, ClaudeCodeSetupStepState.Pending, ClaudeCodeSetupStepState.Pending);

        var copied = start.MarkCopied();
        AssertSteps(copied, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Current, ClaudeCodeSetupStepState.Pending);

        var opened = copied.MarkOpened();
        AssertSteps(opened, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Current, ClaudeCodeSetupStepState.Current);
        Assert.False(opened.IsConnected);

        var received = opened.WithReceipt(PassiveReceiptStatus.Received);
        AssertSteps(received, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Done);
        Assert.Equal("Connected", received.ReceiptText);
    }

    [Fact]
    public void SavedCurrentCommandCompletesCopyAndPasteWithoutAClick()
    {
        var guide = CreateGuide(ClaudeCodeSettingsState.CurrentCommand);

        AssertSteps(guide, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Current);
        Assert.False(guide.IsConnected);
        Assert.False(guide.CanCopy);
    }

    [Fact]
    public void InvalidFileHasNothingToCopyAndPointsAtTheFile()
    {
        var guide = CreateGuide(ClaudeCodeSettingsState.Invalid);

        Assert.Equal(string.Empty, guide.CopyText);
        Assert.False(guide.CanCopy);
        Assert.Equal("Fix the file and save", guide.PasteTitle);
        AssertSteps(guide, ClaudeCodeSetupStepState.Pending, ClaudeCodeSetupStepState.Current, ClaudeCodeSetupStepState.Pending);
        Assert.Same(guide, guide.MarkCopied());
    }

    [Fact]
    public void NoDeclaredFolderKeepsTheManualWaitingBehaviour()
    {
        var guide = CreateGuide(hasSettingsFolder: false);

        Assert.Equal("Waiting", guide.ReceiptText);
        Assert.Equal(ClaudeCodeSetupPillTone.Neutral, guide.PillTone);
        Assert.True(guide.HasLayoutChoice);
        Assert.Null(guide.LayoutChoice);
        Assert.Equal(string.Empty, guide.CopyText);
        Assert.Equal(string.Empty, guide.PasteTitle);
        Assert.False(guide.CanCopy);
        Assert.False(guide.PastesInsideBraces);
        AssertSteps(guide, ClaudeCodeSetupStepState.Current, ClaudeCodeSetupStepState.Pending, ClaudeCodeSetupStepState.Pending);

        var chosen = guide.WithLayoutChoice(ClaudeCodeSetupLayout.HasSettings);
        Assert.Equal($"{EntryWithoutComma},", chosen.CopyText);
        Assert.Equal("Paste after the first { and save", chosen.PasteTitle);
        Assert.True(chosen.PastesInsideBraces);

        var copied = chosen.MarkCopied();
        AssertSteps(copied, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Current, ClaudeCodeSetupStepState.Current);
    }

    [Fact]
    public void CurrentCommandHasAFinishedPasteTitleAndNothingToCopy()
    {
        var guide = CreateGuide(ClaudeCodeSettingsState.CurrentCommand);

        Assert.Equal(string.Empty, guide.CopyText);
        Assert.False(guide.CanCopy);
        Assert.False(guide.ShowsCommandKey);
        Assert.False(guide.PastesInsideBraces);
        Assert.Equal("Saved in settings.json", guide.PasteTitle);
        AssertSteps(guide, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Current);
    }

    [Theory]
    [InlineData(ClaudeCodeSettingsState.Unreadable, true)]
    [InlineData(null, false)]
    public void UnknownLayoutHasNoCopyTextAndNoPreselectedChoice(
        ClaudeCodeSettingsState? state,
        bool hasSettingsFolder)
    {
        var guide = CreateGuide(state, hasSettingsFolder);

        Assert.True(guide.HasLayoutChoice);
        Assert.Null(guide.LayoutChoice);
        Assert.Equal(string.Empty, guide.CopyText);
        Assert.Equal(string.Empty, guide.PasteTitle);
        Assert.False(guide.CanCopy);
        Assert.False(guide.PastesInsideBraces);
        Assert.False(guide.UsesStatusLineScript);
        if (state == ClaudeCodeSettingsState.Unreadable)
        {
            AssertSteps(
                guide,
                ClaudeCodeSetupStepState.Pending,
                ClaudeCodeSetupStepState.Current,
                ClaudeCodeSetupStepState.Pending);
        }
        else
        {
            AssertSteps(
                guide,
                ClaudeCodeSetupStepState.Current,
                ClaudeCodeSetupStepState.Pending,
                ClaudeCodeSetupStepState.Pending);
        }
    }

    [Fact]
    public void ChangingOrResolvingTheLayoutResetsCopyProgressAndKnownStateWins()
    {
        var copied = CreateGuide(ClaudeCodeSettingsState.Unreadable)
            .WithLayoutChoice(ClaudeCodeSetupLayout.EmptyFile)
            .MarkCopied()
            .MarkOpened();
        Assert.True(copied.IsCopied);
        Assert.True(copied.IsOpened);

        var same = copied.WithLayoutChoice(ClaudeCodeSetupLayout.EmptyFile);
        Assert.Same(copied, same);

        var changed = copied.WithLayoutChoice(ClaudeCodeSetupLayout.HasSettings);
        Assert.Equal(ClaudeCodeSetupLayout.HasSettings, changed.LayoutChoice);
        Assert.False(changed.IsCopied);
        Assert.False(changed.IsOpened);
        Assert.Equal($"{EntryWithoutComma},", changed.CopyText);

        var resolved = changed.WithSettingsState(ClaudeCodeSettingsState.NoStatusLine);
        Assert.False(resolved.HasLayoutChoice);
        Assert.Null(resolved.LayoutChoice);
        Assert.Equal($"{EntryWithoutComma},", resolved.CopyText);
        Assert.Equal("Paste after the first { and save", resolved.PasteTitle);

        var viaSample = changed
            .WithReceipt(PassiveReceiptStatus.Waiting)
            .WithSettingsState(ClaudeCodeSettingsState.OtherStatusLine);
        Assert.False(viaSample.HasLayoutChoice);
        Assert.Null(viaSample.LayoutChoice);
        Assert.Equal(Command, viaSample.CopyText);
        Assert.Equal("Add to your status line script", viaSample.PasteTitle);
        Assert.True(viaSample.UsesStatusLineScript);

        var ignoredWithoutUnknownLayout = CreateGuide(ClaudeCodeSettingsState.NoStatusLine)
            .WithLayoutChoice(ClaudeCodeSetupLayout.HasStatusLine);
        Assert.Null(ignoredWithoutUnknownLayout.LayoutChoice);
        Assert.Equal($"{EntryWithoutComma},", ignoredWithoutUnknownLayout.CopyText);
    }

    [Fact]
    public void ChangingTheTextRequiresCopyingAgainButKeepsTheReceipt()
    {
        var copied = CreateGuide(ClaudeCodeSettingsState.NoStatusLine)
            .MarkCopied()
            .MarkOpened()
            .WithReceipt(PassiveReceiptStatus.Conflict);

        Assert.Same(copied, copied.WithSettingsState(ClaudeCodeSettingsState.NoStatusLine));
        var changed = copied.WithSettingsState(ClaudeCodeSettingsState.OldCommand);
        Assert.Equal(ClaudeCodeSetupStepState.Current, changed.CopyStep);
        Assert.False(changed.IsCopied);
        Assert.False(changed.IsOpened);
        Assert.Equal(PassiveReceiptStatus.Conflict, changed.Receipt);
    }

    [Fact]
    public void UnreadableEntryDiffersFromOtherStatusLineScriptCopy()
    {
        var copied = CreateGuide(ClaudeCodeSettingsState.OtherStatusLine)
            .MarkCopied()
            .MarkOpened();

        var changed = copied.WithSettingsState(ClaudeCodeSettingsState.Unreadable);

        Assert.False(changed.IsCopied);
        Assert.False(changed.IsOpened);
        Assert.True(changed.HasLayoutChoice);
        Assert.Null(changed.LayoutChoice);
        Assert.Equal(string.Empty, changed.CopyText);
        Assert.Equal(string.Empty, changed.PasteTitle);
        Assert.False(changed.CanCopy);
        AssertSteps(
            changed,
            ClaudeCodeSetupStepState.Pending,
            ClaudeCodeSetupStepState.Current,
            ClaudeCodeSetupStepState.Pending);
    }

    [Fact]
    public void UnavailableSetupOffersNothingToCopyOrOpen()
    {
        var guide = new ClaudeCodeSetupGuide(ClaudeCodeSetupPresentation.HelperMissing);

        Assert.Equal(string.Empty, guide.CopyText);
        Assert.False(guide.CanCopy);
        Assert.Same(guide, guide.MarkCopied());
        Assert.Same(guide, guide.MarkOpened());
        Assert.Equal(ClaudeCodeSetupStepState.Pending, guide.CopyStep);
    }

    private const string EntryWithoutComma =
        "  \"statusLine\": {\n" +
        "    \"type\": \"command\",\n" +
        "    \"command\": \"powershell -NoProfile -Command \\\"& 'C:/My Tools/helper.exe' --capture " +
        "11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222\\\"\"\n" +
        "  }";

    private static void AssertSteps(
        ClaudeCodeSetupGuide guide,
        ClaudeCodeSetupStepState copy,
        ClaudeCodeSetupStepState paste,
        ClaudeCodeSetupStepState use)
    {
        Assert.Equal(copy, guide.CopyStep);
        Assert.Equal(paste, guide.PasteStep);
        Assert.Equal(use, guide.UseStep);
    }

    private static ClaudeCodeSetupGuide CreateGuide(
        ClaudeCodeSettingsState? state = null,
        bool hasSettingsFolder = true) =>
        new(
            ClaudeCodeSetupPresentation.Unavailable with
            {
                IsAvailable = true,
                Command = Command,
                SettingsPath = hasSettingsFolder ? @"C:\Synthetic\settings.json" : "settings.json",
            },
            state);
}
