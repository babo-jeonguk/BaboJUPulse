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
        Assert.Equal(ClaudeCodeSetupStage.UseWindows, guide.Stage);
        Assert.Equal(ClaudeCodeSetupNextAction.UseWindows, guide.Guidance.NextAction);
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

    [Theory]
    [InlineData(ClaudeCodeSetupStage.Waiting, ClaudeCodeSetupNextAction.None, ClaudeCodeSetupStepState.Pending, ClaudeCodeSetupStepState.Pending, ClaudeCodeSetupStepState.Pending)]
    [InlineData(ClaudeCodeSetupStage.Connected, ClaudeCodeSetupNextAction.None, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Done)]
    [InlineData(ClaudeCodeSetupStage.UseWindows, ClaudeCodeSetupNextAction.UseWindows, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Current)]
    [InlineData(ClaudeCodeSetupStage.ChooseLayout, ClaudeCodeSetupNextAction.ChooseLayout, ClaudeCodeSetupStepState.Current, ClaudeCodeSetupStepState.Pending, ClaudeCodeSetupStepState.Pending)]
    [InlineData(ClaudeCodeSetupStage.OpenFile, ClaudeCodeSetupNextAction.OpenFile, ClaudeCodeSetupStepState.Pending, ClaudeCodeSetupStepState.Current, ClaudeCodeSetupStepState.Pending)]
    [InlineData(ClaudeCodeSetupStage.Copy, ClaudeCodeSetupNextAction.Copy, ClaudeCodeSetupStepState.Current, ClaudeCodeSetupStepState.Pending, ClaudeCodeSetupStepState.Pending)]
    [InlineData(ClaudeCodeSetupStage.OpenCopiedFile, ClaudeCodeSetupNextAction.OpenFile, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Current, ClaudeCodeSetupStepState.Pending)]
    [InlineData(ClaudeCodeSetupStage.PasteInSettings, ClaudeCodeSetupNextAction.PasteInSettings, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Current, ClaudeCodeSetupStepState.Current)]
    [InlineData(ClaudeCodeSetupStage.PasteInScript, ClaudeCodeSetupNextAction.PasteInScript, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Current, ClaudeCodeSetupStepState.Current)]
    public void EachNextActionMatchesItsStepAndAtMostOneEnabledButton(
        ClaudeCodeSetupStage stage,
        ClaudeCodeSetupNextAction next,
        ClaudeCodeSetupStepState copy,
        ClaudeCodeSetupStepState paste,
        ClaudeCodeSetupStepState use)
    {
        var guide = GuideForStage(stage);

        Assert.Equal(stage, guide.Stage);
        Assert.Equal(next, guide.Guidance.NextAction);
        Assert.Equal(copy, guide.Guidance.Copy);
        Assert.Equal(paste, guide.Guidance.Paste);
        Assert.Equal(use, guide.Guidance.Use);
        Assert.Equal(copy, guide.CopyStep);
        Assert.Equal(paste, guide.PasteStep);
        Assert.Equal(use, guide.UseStep);
        var copyPrimary = guide.Guidance.NextAction == ClaudeCodeSetupNextAction.Copy;
        var openPrimary = guide.Guidance.NextAction == ClaudeCodeSetupNextAction.OpenFile;
        Assert.False(copyPrimary && openPrimary);
        if (next == ClaudeCodeSetupNextAction.Copy)
        {
            Assert.True(guide.Setup.IsAvailable && guide.PastePlan.CanCopy);
        }

        if (next == ClaudeCodeSetupNextAction.OpenFile)
        {
            Assert.True(guide.Setup.HasSettingsFolder);
        }
    }

    [Fact]
    public void WaitingRowCoversUnavailableAndChecking()
    {
        var unavailable = new ClaudeCodeSetupGuide(ClaudeCodeSetupPresentation.HelperMissing);
        Assert.Equal(ClaudeCodeSetupStage.Waiting, unavailable.Stage);
        Assert.Equal(ClaudeCodeSetupNextAction.None, unavailable.Guidance.NextAction);

        var checking = CreateGuide();
        Assert.Equal(ClaudeCodeSetupStage.Waiting, checking.Stage);
        Assert.Equal(ClaudeCodeSetupNextAction.None, checking.Guidance.NextAction);
    }

    [Fact]
    public void ConnectedFromInvalidOrUnreadableHasNoPrimary()
    {
        foreach (var state in Enum.GetValues<ClaudeCodeSettingsState>())
        {
            var guide = CreateGuide(state).WithReceipt(PassiveReceiptStatus.Received);
            Assert.Equal(ClaudeCodeSetupStage.Connected, guide.Stage);
            Assert.Equal(ClaudeCodeSetupNextAction.None, guide.Guidance.NextAction);
            AssertSteps(guide, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Done);
        }

        foreach (var choice in Enum.GetValues<ClaudeCodeSetupLayout>())
        {
            var guide = CreateGuide(ClaudeCodeSettingsState.Unreadable)
                .WithLayoutChoice(choice)
                .WithReceipt(PassiveReceiptStatus.Received);
            Assert.Equal(ClaudeCodeSetupStage.Connected, guide.Stage);
            Assert.Equal(ClaudeCodeSetupNextAction.None, guide.Guidance.NextAction);
        }

        var noFolder = CreateGuide(hasSettingsFolder: false)
            .WithReceipt(PassiveReceiptStatus.Received);
        Assert.Equal(ClaudeCodeSetupStage.Connected, noFolder.Stage);
        Assert.Equal(ClaudeCodeSetupNextAction.None, noFolder.Guidance.NextAction);
    }

    [Fact]
    public void ReceiptProblemStillShowsTheFileAppropriateStep()
    {
        var invalid = CreateGuide(ClaudeCodeSettingsState.Invalid)
            .WithReceipt(PassiveReceiptStatus.Conflict);
        Assert.True(invalid.HasReceiptProblem);
        Assert.Equal("Two sessions disagree. Use one at a time.", invalid.ReceiptText);
        Assert.Equal(ClaudeCodeSetupStage.OpenFile, invalid.Stage);
        Assert.Equal(ClaudeCodeSetupNextAction.OpenFile, invalid.Guidance.NextAction);
        AssertSteps(invalid, ClaudeCodeSetupStepState.Pending, ClaudeCodeSetupStepState.Current, ClaudeCodeSetupStepState.Pending);

        var old = CreateGuide(ClaudeCodeSettingsState.OldCommand)
            .WithReceipt(PassiveReceiptStatus.Unavailable);
        Assert.Equal("Can't read this account's capture.", old.ReceiptText);
        Assert.Equal(ClaudeCodeSetupStage.Copy, old.Stage);
        Assert.Equal(ClaudeCodeSetupNextAction.Copy, old.Guidance.NextAction);
        AssertSteps(old, ClaudeCodeSetupStepState.Current, ClaudeCodeSetupStepState.Pending, ClaudeCodeSetupStepState.Pending);
    }

    [Fact]
    public void ManualWithoutFolderChoosesLayoutNotDisabledCopy()
    {
        var guide = CreateGuide(hasSettingsFolder: false);
        Assert.Equal(ClaudeCodeSetupStage.ChooseLayout, guide.Stage);
        Assert.Equal(ClaudeCodeSetupNextAction.ChooseLayout, guide.Guidance.NextAction);
        Assert.Equal(ClaudeCodeSetupStepState.Current, guide.CopyStep);
        Assert.False(guide.PastePlan.CanCopy);

        var chosen = guide.WithLayoutChoice(ClaudeCodeSetupLayout.HasSettings);
        Assert.Equal(ClaudeCodeSetupStage.Copy, chosen.Stage);
        Assert.Equal(ClaudeCodeSetupNextAction.Copy, chosen.Guidance.NextAction);
        Assert.True(chosen.PastePlan.CanCopy);

        var copied = chosen.MarkCopied();
        Assert.Equal(ClaudeCodeSetupStage.PasteInSettings, copied.Stage);
        Assert.Equal(ClaudeCodeSetupNextAction.PasteInSettings, copied.Guidance.NextAction);
        AssertSteps(copied, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Current, ClaudeCodeSetupStepState.Current);
    }

    [Fact]
    public void CopiedAutomaticAndManualScriptsNeverRecommendTheSettingsEditor()
    {
        var automatic = CreateGuide(ClaudeCodeSettingsState.OtherStatusLine).MarkCopied();
        Assert.Equal(ClaudeCodeSetupStage.PasteInScript, automatic.Stage);
        Assert.Equal(ClaudeCodeSetupNextAction.PasteInScript, automatic.Guidance.NextAction);
        AssertSteps(automatic, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Current, ClaudeCodeSetupStepState.Current);

        var manualNoFolder = CreateGuide(hasSettingsFolder: false)
            .WithLayoutChoice(ClaudeCodeSetupLayout.HasStatusLine)
            .MarkCopied();
        Assert.Equal(ClaudeCodeSetupStage.PasteInScript, manualNoFolder.Stage);
        Assert.Equal(ClaudeCodeSetupNextAction.PasteInScript, manualNoFolder.Guidance.NextAction);

        var manualFolder = CreateGuide(ClaudeCodeSettingsState.Unreadable)
            .WithLayoutChoice(ClaudeCodeSetupLayout.HasStatusLine)
            .MarkCopied();
        Assert.Equal(ClaudeCodeSetupStage.PasteInScript, manualFolder.Stage);
        Assert.Equal(ClaudeCodeSetupNextAction.PasteInScript, manualFolder.Guidance.NextAction);
    }

    [Fact]
    public void OpeningAndCopyingDoNotProveSaving()
    {
        var start = CreateGuide(ClaudeCodeSettingsState.NoStatusLine);
        Assert.Equal(ClaudeCodeSetupStage.Copy, start.Stage);

        var copied = start.MarkCopied();
        Assert.Equal(ClaudeCodeSetupStage.OpenCopiedFile, copied.Stage);
        Assert.Equal(ClaudeCodeSetupNextAction.OpenFile, copied.Guidance.NextAction);

        var opened = copied.MarkOpened();
        Assert.Equal(ClaudeCodeSetupStage.PasteInSettings, opened.Stage);
        Assert.Equal(ClaudeCodeSetupStepState.Current, opened.UseStep);
        Assert.False(opened.IsConnected);
        Assert.Equal(PassiveReceiptStatus.Waiting, opened.Receipt);

        var received = opened.WithReceipt(PassiveReceiptStatus.Received);
        Assert.Equal(ClaudeCodeSetupStage.Connected, received.Stage);
        Assert.Equal(ClaudeCodeSetupNextAction.None, received.Guidance.NextAction);
        AssertSteps(received, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Done);

        var script = CreateGuide(ClaudeCodeSettingsState.OtherStatusLine).MarkCopied();
        Assert.Equal(ClaudeCodeSetupStepState.Current, script.UseStep);
        Assert.False(script.IsConnected);
    }

    [Fact]
    public void ProgressionFromChooseToCopyOpenKnownReceived()
    {
        var guide = CreateGuide(ClaudeCodeSettingsState.Unreadable);
        Assert.Equal(ClaudeCodeSetupStage.OpenFile, guide.Stage);
        Assert.Equal(ClaudeCodeSetupNextAction.OpenFile, guide.Guidance.NextAction);
        AssertSteps(guide, ClaudeCodeSetupStepState.Pending, ClaudeCodeSetupStepState.Current, ClaudeCodeSetupStepState.Pending);

        var chosen = guide.WithLayoutChoice(ClaudeCodeSetupLayout.HasSettings);
        Assert.Equal(ClaudeCodeSetupStage.Copy, chosen.Stage);
        AssertSteps(chosen, ClaudeCodeSetupStepState.Current, ClaudeCodeSetupStepState.Pending, ClaudeCodeSetupStepState.Pending);

        var copied = chosen.MarkCopied();
        Assert.Equal(ClaudeCodeSetupStage.OpenCopiedFile, copied.Stage);
        AssertSteps(copied, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Current, ClaudeCodeSetupStepState.Pending);

        var opened = copied.MarkOpened();
        Assert.Equal(ClaudeCodeSetupStage.PasteInSettings, opened.Stage);
        AssertSteps(opened, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Current, ClaudeCodeSetupStepState.Current);

        var known = opened.WithSettingsState(ClaudeCodeSettingsState.CurrentCommand);
        Assert.Equal(ClaudeCodeSetupStage.UseWindows, known.Stage);
        Assert.Equal(ClaudeCodeSetupNextAction.UseWindows, known.Guidance.NextAction);
        AssertSteps(known, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Current);

        var received = known.WithReceipt(PassiveReceiptStatus.Received);
        Assert.Equal(ClaudeCodeSetupStage.Connected, received.Stage);
        AssertSteps(received, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Done);
    }

    private static ClaudeCodeSetupGuide GuideForStage(ClaudeCodeSetupStage stage) =>
        stage switch
        {
            ClaudeCodeSetupStage.Waiting => CreateGuide(),
            ClaudeCodeSetupStage.Connected => CreateGuide(ClaudeCodeSettingsState.Invalid)
                .WithReceipt(PassiveReceiptStatus.Received),
            ClaudeCodeSetupStage.UseWindows => CreateGuide(ClaudeCodeSettingsState.CurrentCommand),
            ClaudeCodeSetupStage.ChooseLayout => CreateGuide(hasSettingsFolder: false),
            ClaudeCodeSetupStage.OpenFile => CreateGuide(ClaudeCodeSettingsState.Invalid),
            ClaudeCodeSetupStage.Copy => CreateGuide(ClaudeCodeSettingsState.NoStatusLine),
            ClaudeCodeSetupStage.OpenCopiedFile => CreateGuide(ClaudeCodeSettingsState.NoStatusLine).MarkCopied(),
            ClaudeCodeSetupStage.PasteInSettings => CreateGuide(ClaudeCodeSettingsState.NoStatusLine)
                .MarkCopied()
                .MarkOpened(),
            ClaudeCodeSetupStage.PasteInScript => CreateGuide(ClaudeCodeSettingsState.OtherStatusLine).MarkCopied(),
            _ => CreateGuide(),
        };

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
