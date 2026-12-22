using System.Text.Json;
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
        var later = received.WithSample(new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, ClaudeCodeSettingsState.Invalid));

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
    public void NoFileGetsACompleteDocument()
    {
        var guide = CreateGuide(ClaudeCodeSettingsState.NoFile);

        using var parsed = JsonDocument.Parse(guide.CopyText);

        AssertStatusLine(parsed.RootElement, Command);
        Assert.False(guide.PastesInsideBraces);
        Assert.False(guide.ShowsCommandKey);
        Assert.Equal("Paste into the empty file and save", guide.PasteTitle);
    }

    [Fact]
    public void EmptyObjectGetsAnEntryWithoutATrailingComma()
    {
        var guide = CreateGuide(ClaudeCodeSettingsState.EmptyObject);
        var synthetic = "{\n}";
        var applied = synthetic.Insert(1, $"\n{guide.CopyText}\n");
        using var parsed = JsonDocument.Parse(applied);

        Assert.Equal(EntryWithoutComma, guide.CopyText);
        Assert.DoesNotContain("},", guide.CopyText, StringComparison.Ordinal);
        Assert.True(guide.PastesInsideBraces);
        Assert.False(guide.ShowsCommandKey);
        Assert.Equal("Paste between { and } and save", guide.PasteTitle);
        AssertStatusLine(parsed.RootElement, Command);
        AssertSingleStatusLine(parsed.RootElement);
    }

    [Fact]
    public void NoStatusLineEntryPastedAfterTheFirstBraceKeepsOtherSettings()
    {
        var guide = CreateGuide(ClaudeCodeSettingsState.NoStatusLine);
        var synthetic = "{\"theme\":\"dark\",\"hooks\":{\"a\":[]}}";
        var applied = $"{synthetic[0]}\n{guide.CopyText}\n{synthetic[1..]}";
        using var parsed = JsonDocument.Parse(applied);

        Assert.Equal($"{EntryWithoutComma},", guide.CopyText);
        Assert.True(guide.PastesInsideBraces);
        Assert.False(guide.ShowsCommandKey);
        Assert.Equal("Paste after the first { and save", guide.PasteTitle);
        AssertStatusLine(parsed.RootElement, Command);
        AssertSingleStatusLine(parsed.RootElement);
        Assert.Equal("dark", parsed.RootElement.GetProperty("theme").GetString());
        Assert.Equal(0, parsed.RootElement.GetProperty("hooks").GetProperty("a").GetArrayLength());
    }

    [Fact]
    public void OldCommandCopyIsOneJsonStringLiteralForCommand()
    {
        var guide = CreateGuide(ClaudeCodeSettingsState.OldCommand);
        var oldLiteral = "\"C:/Old/helper.exe --capture old --context old\"";
        var synthetic =
            "{\"theme\":\"dark\",\"statusLine\":{\"type\":\"command\",\"command\":" +
            oldLiteral + ",\"padding\":1}}";
        var applied = synthetic.Replace(oldLiteral, guide.CopyText, StringComparison.Ordinal);
        using var parsed = JsonDocument.Parse(applied);
        using var copy = JsonDocument.Parse(guide.CopyText);

        Assert.Equal(Command, copy.RootElement.GetString());
        Assert.True(guide.ShowsCommandKey);
        Assert.False(guide.PastesInsideBraces);
        Assert.Equal("Replace the old command and save", guide.PasteTitle);
        AssertStatusLine(parsed.RootElement, Command);
        AssertSingleStatusLine(parsed.RootElement);
        Assert.Equal(1, parsed.RootElement.GetProperty("statusLine").GetProperty("padding").GetInt32());
        Assert.Equal("dark", parsed.RootElement.GetProperty("theme").GetString());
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

    [Fact]
    public void OtherStatusLineGetsTheBareCommandAndExistingScriptHint()
    {
        var guide = CreateGuide(ClaudeCodeSettingsState.OtherStatusLine);

        Assert.Equal(Command, guide.CopyText);
        Assert.Equal("Add to your status line script", guide.PasteTitle);
        Assert.True(guide.UsesStatusLineScript);
        Assert.False(guide.PastesInsideBraces);
        Assert.False(guide.ShowsCommandKey);
        Assert.Equal(ClaudeCodeSetupStepState.Current, guide.MarkCopied().UseStep);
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

    [Theory]
    [InlineData(ClaudeCodeSettingsState.Unreadable, true)]
    [InlineData(null, false)]
    public void ChoosingEmptyFileCopiesACompleteDocumentAndAsksToReplaceTheFile(
        ClaudeCodeSettingsState? state,
        bool hasSettingsFolder)
    {
        var guide = CreateGuide(state, hasSettingsFolder)
            .WithLayoutChoice(ClaudeCodeSetupLayout.EmptyFile);

        Assert.Equal(CreateExpectedDocument(), guide.CopyText);
        Assert.Equal("Replace everything in the file and save", guide.PasteTitle);
        Assert.False(guide.PastesInsideBraces);
        Assert.False(guide.UsesStatusLineScript);
        Assert.False(guide.ShowsCommandKey);
        Assert.True(guide.CanCopy);
        AssertSteps(
            guide,
            ClaudeCodeSetupStepState.Current,
            ClaudeCodeSetupStepState.Pending,
            ClaudeCodeSetupStepState.Pending);
    }

    [Theory]
    [InlineData(ClaudeCodeSettingsState.Unreadable, true)]
    [InlineData(null, false)]
    public void ChoosingHasSettingsCopiesAnEntryWithATrailingCommaForAfterTheFirstBrace(
        ClaudeCodeSettingsState? state,
        bool hasSettingsFolder)
    {
        var guide = CreateGuide(state, hasSettingsFolder)
            .WithLayoutChoice(ClaudeCodeSetupLayout.HasSettings);

        Assert.Equal($"{EntryWithoutComma},", guide.CopyText);
        Assert.Equal("Paste after the first { and save", guide.PasteTitle);
        Assert.True(guide.PastesInsideBraces);
        Assert.False(guide.UsesStatusLineScript);
        Assert.False(guide.ShowsCommandKey);
        Assert.True(guide.CanCopy);
    }

    [Theory]
    [InlineData(ClaudeCodeSettingsState.Unreadable, true)]
    [InlineData(null, false)]
    public void ChoosingHasStatusLineCopiesTheBareCommandForTheScript(
        ClaudeCodeSettingsState? state,
        bool hasSettingsFolder)
    {
        var guide = CreateGuide(state, hasSettingsFolder)
            .WithLayoutChoice(ClaudeCodeSetupLayout.HasStatusLine);

        Assert.Equal(Command, guide.CopyText);
        Assert.Equal("Add to your status line script", guide.PasteTitle);
        Assert.False(guide.PastesInsideBraces);
        Assert.True(guide.UsesStatusLineScript);
        Assert.False(guide.ShowsCommandKey);
        Assert.True(guide.CanCopy);
    }

    [Fact]
    public void UnknownLayoutChoicesApplyExactlyAsTheUiInstructs()
    {
        var emptyGuide = CreateGuide(ClaudeCodeSettingsState.Unreadable)
            .WithLayoutChoice(ClaudeCodeSetupLayout.EmptyFile);
        const string emptyFile = "";
        const string emptyObjectFile = "{}";
        var appliedToEmptyFile = emptyFile + emptyGuide.CopyText;
        var appliedToEmptyObject = emptyGuide.CopyText;
        Assert.NotEqual(emptyObjectFile, appliedToEmptyObject);
        foreach (var document in new[] { appliedToEmptyFile, appliedToEmptyObject })
        {
            using var parsed = JsonDocument.Parse(document);
            AssertStatusLine(parsed.RootElement, Command);
            AssertSingleStatusLine(parsed.RootElement);
        }

        var hasSettingsGuide = CreateGuide(ClaudeCodeSettingsState.Unreadable)
            .WithLayoutChoice(ClaudeCodeSetupLayout.HasSettings);
        var withOtherKeys = "{\"theme\":\"dark\",\"hooks\":{\"a\":[]}}";
        var settingsApplied = $"{withOtherKeys[0]}\n{hasSettingsGuide.CopyText}\n{withOtherKeys[1..]}";
        using (var parsed = JsonDocument.Parse(settingsApplied))
        {
            AssertStatusLine(parsed.RootElement, Command);
            AssertSingleStatusLine(parsed.RootElement);
            Assert.Equal("dark", parsed.RootElement.GetProperty("theme").GetString());
            Assert.Equal(0, parsed.RootElement.GetProperty("hooks").GetProperty("a").GetArrayLength());
        }

        var hasStatusLineGuide = CreateGuide(ClaudeCodeSettingsState.Unreadable)
            .WithLayoutChoice(ClaudeCodeSetupLayout.HasStatusLine);
        var customScriptSettings =
            "{\"theme\":\"dark\",\"statusLine\":{\"type\":\"command\",\"command\":\"C:/Old/custom-script.cmd\"}}";
        Assert.Equal(Command, hasStatusLineGuide.CopyText);
        using var customScript = JsonDocument.Parse(customScriptSettings);
        Assert.Equal(
            "C:/Old/custom-script.cmd",
            customScript.RootElement.GetProperty("statusLine").GetProperty("command").GetString());
        Assert.Equal("dark", customScript.RootElement.GetProperty("theme").GetString());
        AssertSingleStatusLine(customScript.RootElement);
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

        var viaSample = changed.WithSample(
            new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, ClaudeCodeSettingsState.OtherStatusLine));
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
    public void SampleAppliesFileStateAndKeepsPriorStateWhenReceived()
    {
        var guide = CreateGuide(ClaudeCodeSettingsState.NoStatusLine)
            .WithSample(new ClaudeCodeSetupSample(PassiveReceiptStatus.Waiting, ClaudeCodeSettingsState.OldCommand));
        Assert.Equal(ClaudeCodeSettingsState.OldCommand, guide.SettingsState);

        var received = guide.WithSample(new ClaudeCodeSetupSample(PassiveReceiptStatus.Received, null));
        Assert.True(received.IsConnected);
        Assert.Equal(ClaudeCodeSettingsState.OldCommand, received.SettingsState);
    }

    [Theory]
    [InlineData(ClaudeCodeSettingsState.NoStatusLine, ClaudeCodeSettingsState.Invalid, ClaudeCodeSetupReinspectionOutcome.ShowUpdatedState)]
    [InlineData(ClaudeCodeSettingsState.OldCommand, ClaudeCodeSettingsState.CurrentCommand, ClaudeCodeSetupReinspectionOutcome.ShowUpdatedState)]
    [InlineData(ClaudeCodeSettingsState.OtherStatusLine, ClaudeCodeSettingsState.CurrentCommand, ClaudeCodeSetupReinspectionOutcome.ShowUpdatedState)]
    [InlineData(ClaudeCodeSettingsState.Invalid, ClaudeCodeSettingsState.Invalid, ClaudeCodeSetupReinspectionOutcome.ShowUpdatedState)]
    [InlineData(ClaudeCodeSettingsState.NoStatusLine, ClaudeCodeSettingsState.OldCommand, ClaudeCodeSetupReinspectionOutcome.TextChanged)]
    [InlineData(ClaudeCodeSettingsState.OldCommand, ClaudeCodeSettingsState.OtherStatusLine, ClaudeCodeSetupReinspectionOutcome.TextChanged)]
    [InlineData(ClaudeCodeSettingsState.NoFile, ClaudeCodeSettingsState.EmptyObject, ClaudeCodeSetupReinspectionOutcome.TextChanged)]
    [InlineData(ClaudeCodeSettingsState.OtherStatusLine, ClaudeCodeSettingsState.Unreadable, ClaudeCodeSetupReinspectionOutcome.TextChanged)]
    [InlineData(ClaudeCodeSettingsState.OtherStatusLine, ClaudeCodeSettingsState.OtherStatusLine, ClaudeCodeSetupReinspectionOutcome.Proceed)]
    [InlineData(ClaudeCodeSettingsState.NoStatusLine, ClaudeCodeSettingsState.NoStatusLine, ClaudeCodeSetupReinspectionOutcome.Proceed)]
    public void ReinspectionDistinguishesStateOnlyChangesFromACopyTextChange(
        ClaudeCodeSettingsState before,
        ClaudeCodeSettingsState after,
        ClaudeCodeSetupReinspectionOutcome expected)
    {
        var previous = CreateGuide(before);
        var updated = previous.WithSettingsState(after);

        Assert.Equal(expected, ClaudeCodeSetupGuide.ClassifyReinspection(previous, updated));
    }

    [Fact]
    public void ReinspectionOfAnInvalidOrSavedStateNeedsNoCopy()
    {
        var previous = CreateGuide(ClaudeCodeSettingsState.OldCommand)
            .MarkCopied()
            .MarkOpened();

        var updated = previous.WithSettingsState(ClaudeCodeSettingsState.CurrentCommand);
        var outcome = ClaudeCodeSetupGuide.ClassifyReinspection(previous, updated);

        Assert.Equal(ClaudeCodeSetupReinspectionOutcome.ShowUpdatedState, outcome);
        Assert.Equal(ClaudeCodeSettingsState.CurrentCommand, updated.SettingsState);
        Assert.False(updated.CanCopy);
        Assert.Equal(ClaudeCodeSetupStepState.Done, updated.CopyStep);
        Assert.Equal(ClaudeCodeSetupStepState.Done, updated.PasteStep);
        Assert.Equal(ClaudeCodeSetupStepState.Current, updated.UseStep);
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

    private static string CreateExpectedDocument() =>
        $"{{\n{EntryWithoutComma}\n}}";

    private static void AssertStatusLine(JsonElement root, string command)
    {
        var statusLine = root.GetProperty("statusLine");
        Assert.Equal("command", statusLine.GetProperty("type").GetString());
        Assert.Equal(command, statusLine.GetProperty("command").GetString());
    }

    private static void AssertSingleStatusLine(JsonElement root) =>
        Assert.Equal(1, root.EnumerateObject().Count(property => property.Name == "statusLine"));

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
