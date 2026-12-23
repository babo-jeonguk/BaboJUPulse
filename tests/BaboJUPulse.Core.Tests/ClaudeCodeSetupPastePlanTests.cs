using System.Text.Json;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeSetupPastePlanTests
{
    private const string Command =
        "powershell -NoProfile -Command \"& 'C:\\My Tools\\路径\\helper.exe' " +
        "--capture 11111111-1111-4111-8111-111111111111 " +
        "--context 22222222-2222-4222-8222-222222222222\"";

    public static TheoryData<string, ClaudeCodeSetupLayout> LabeledChoices => new()
    {
        { "Empty or {}", ClaudeCodeSetupLayout.EmptyFile },
        { "Other settings", ClaudeCodeSetupLayout.HasSettings },
        { "Has statusLine", ClaudeCodeSetupLayout.HasStatusLine },
    };

    [Theory]
    [InlineData(ClaudeCodeSettingsState.NoFile, ClaudeCodeSetupEdit.WholeDocument, "Paste into the empty file and save", true)]
    [InlineData(ClaudeCodeSettingsState.EmptyObject, ClaudeCodeSetupEdit.BetweenBraces, "Paste between { and } and save", true)]
    [InlineData(ClaudeCodeSettingsState.NoStatusLine, ClaudeCodeSetupEdit.BeforeFirstMember, "Paste after the first { and save", true)]
    [InlineData(ClaudeCodeSettingsState.OldCommand, ClaudeCodeSetupEdit.ReplaceCommandValue, "Replace the old command and save", true)]
    [InlineData(ClaudeCodeSettingsState.OtherStatusLine, ClaudeCodeSetupEdit.AppendToOwnScript, "Add to your status line script", true)]
    [InlineData(ClaudeCodeSettingsState.Invalid, ClaudeCodeSetupEdit.None, "Fix the file and save", false)]
    [InlineData(ClaudeCodeSettingsState.Unreadable, ClaudeCodeSetupEdit.None, "", false)]
    [InlineData(ClaudeCodeSettingsState.CurrentCommand, ClaudeCodeSetupEdit.None, "Saved in settings.json", false)]
    public void KnownStatePlanSuppliesEditTextAndTitleTogether(
        ClaudeCodeSettingsState state,
        ClaudeCodeSetupEdit edit,
        string title,
        bool canCopy)
    {
        var plan = CreatePlan(state: state);

        Assert.Equal(edit, plan.Edit);
        Assert.Equal(title, plan.Title);
        Assert.Equal(canCopy, plan.CanCopy);
        Assert.Equal(edit is ClaudeCodeSetupEdit.BetweenBraces or ClaudeCodeSetupEdit.BeforeFirstMember, plan.PastesInsideBraces);
        Assert.Equal(edit == ClaudeCodeSetupEdit.ReplaceCommandValue, plan.ShowsCommandKey);
        Assert.Equal(edit == ClaudeCodeSetupEdit.AppendToOwnScript, plan.UsesStatusLineScript);
    }

    [Fact]
    public void NoFilePlanReplacesBlankFileWithCompleteDocument()
    {
        var plan = CreatePlan(state: ClaudeCodeSettingsState.NoFile);
        var applied = ApplyWholeDocument(plan, "");

        using var parsed = JsonDocument.Parse(applied);
        AssertStatusLine(parsed.RootElement, Command);
        AssertSingleStatusLine(parsed.RootElement);
        Assert.Equal(ClaudeCodeSetupEdit.WholeDocument, plan.Edit);
    }

    [Fact]
    public void EmptyObjectPlanPastesBetweenBracesWithoutATrailingComma()
    {
        var plan = CreatePlan(state: ClaudeCodeSettingsState.EmptyObject);
        var applied = ApplyBetweenBraces(plan, "{}");

        using var parsed = JsonDocument.Parse(applied);
        Assert.DoesNotContain("},", plan.Text, StringComparison.Ordinal);
        AssertStatusLine(parsed.RootElement, Command);
        AssertSingleStatusLine(parsed.RootElement);
        Assert.Equal(ClaudeCodeSetupEdit.BetweenBraces, plan.Edit);
        Assert.True(plan.PastesInsideBraces);
    }

    [Fact]
    public void NoStatusLinePlanPastesAfterFirstBraceKeepingOtherSettings()
    {
        var plan = CreatePlan(state: ClaudeCodeSettingsState.NoStatusLine);
        var applied = ApplyAfterFirstBrace(plan, """{"theme":"dark","hooks":{"a":[]}}""");

        using var parsed = JsonDocument.Parse(applied);
        AssertStatusLine(parsed.RootElement, Command);
        AssertSingleStatusLine(parsed.RootElement);
        Assert.Equal("dark", parsed.RootElement.GetProperty("theme").GetString());
        Assert.Equal(0, parsed.RootElement.GetProperty("hooks").GetProperty("a").GetArrayLength());
        Assert.Equal(ClaudeCodeSetupEdit.BeforeFirstMember, plan.Edit);
        Assert.True(plan.PastesInsideBraces);
    }

    [Fact]
    public void OldCommandPlanReplacesOnlyCommandLiteralBesideExtraMembers()
    {
        var plan = CreatePlan(state: ClaudeCodeSettingsState.OldCommand);
        const string oldLiteral = "\"C:/Old/helper.exe --capture old --context old\"";
        var document =
            "{\"theme\":\"dark\",\"statusLine\":{\"type\":\"command\",\"command\":" +
            oldLiteral + ",\"padding\":1}}";
        var applied = ApplyReplaceCommandValue(plan, document, oldLiteral);

        using var parsed = JsonDocument.Parse(applied);
        using var copy = JsonDocument.Parse(plan.Text);
        Assert.Equal(Command, copy.RootElement.GetString());
        Assert.Contains("\\\\", plan.Text, StringComparison.Ordinal);
        Assert.Contains("\\\"", plan.Text, StringComparison.Ordinal);
        Assert.Contains("路径", plan.Text, StringComparison.Ordinal);
        AssertStatusLine(parsed.RootElement, Command);
        AssertSingleStatusLine(parsed.RootElement);
        Assert.Equal(1, parsed.RootElement.GetProperty("statusLine").GetProperty("padding").GetInt32());
        Assert.Equal("dark", parsed.RootElement.GetProperty("theme").GetString());
        Assert.Equal(ClaudeCodeSetupEdit.ReplaceCommandValue, plan.Edit);
        Assert.True(plan.ShowsCommandKey);
    }

    [Fact]
    public void OtherStatusLinePlanKeepsSettingsByteForByteAndOffersBareCommand()
    {
        var plan = CreatePlan(state: ClaudeCodeSettingsState.OtherStatusLine);
        const string settings =
            "{\"theme\":\"dark\",\"statusLine\":{\"type\":\"command\",\"command\":\"C:/Old/custom-script.cmd\"}}";

        Assert.Equal(settings, ApplyAppendToOwnScript(plan, settings));
        Assert.Equal(Command, plan.Text);
        Assert.Equal(ClaudeCodeSetupEdit.AppendToOwnScript, plan.Edit);
        Assert.True(plan.UsesStatusLineScript);
        Assert.False(plan.PastesInsideBraces);
        Assert.False(plan.ShowsCommandKey);
    }

    [Theory]
    [MemberData(nameof(LabeledChoices))]
    public void ChoosingLabeledLayoutOnUnreadableAppliesExactlyItsEdit(
        string label,
        ClaudeCodeSetupLayout choice)
    {
        ApplyLabeledChoice(label, choice, ClaudeCodeSettingsState.Unreadable, hasSettingsFolder: true);
    }

    [Theory]
    [MemberData(nameof(LabeledChoices))]
    public void ChoosingLabeledLayoutWithoutFolderAppliesExactlyItsEdit(
        string label,
        ClaudeCodeSetupLayout choice)
    {
        ApplyLabeledChoice(label, choice, state: null, hasSettingsFolder: false);
    }

    [Theory]
    [InlineData(ClaudeCodeSettingsState.Unreadable, true)]
    [InlineData(null, false)]
    public void UnknownLayoutWithNoChoiceHasNoTextTitleOrCopy(
        ClaudeCodeSettingsState? state,
        bool hasSettingsFolder)
    {
        var plan = CreatePlan(state, choice: null, hasSettingsFolder: hasSettingsFolder);

        Assert.Equal(ClaudeCodeSetupEdit.None, plan.Edit);
        Assert.Equal(string.Empty, plan.Text);
        Assert.Equal(string.Empty, plan.Title);
        Assert.False(plan.CanCopy);
        Assert.False(plan.PastesInsideBraces);
        Assert.False(plan.ShowsCommandKey);
        Assert.False(plan.UsesStatusLineScript);
    }

    [Fact]
    public void UnavailableSetupHasNoPastePlan()
    {
        var plan = ClaudeCodeSetupPastePlan.Create(
            ClaudeCodeSetupPresentation.HelperMissing,
            state: null,
            choice: null,
            connected: false);

        Assert.Equal(ClaudeCodeSetupEdit.None, plan.Edit);
        Assert.Equal(string.Empty, plan.Text);
        Assert.Equal(string.Empty, plan.Title);
        Assert.False(plan.CanCopy);
    }

    [Fact]
    public void ExplicitChoicesAreExclusiveAndKnownFileSupersedesTheChoice()
    {
        var noChoice = CreatePlan(ClaudeCodeSettingsState.Unreadable, choice: null);
        var empty = CreatePlan(ClaudeCodeSettingsState.Unreadable, ClaudeCodeSetupLayout.EmptyFile);
        var settings = CreatePlan(ClaudeCodeSettingsState.Unreadable, ClaudeCodeSetupLayout.HasSettings);
        var script = CreatePlan(ClaudeCodeSettingsState.Unreadable, ClaudeCodeSetupLayout.HasStatusLine);

        Assert.Equal(ClaudeCodeSetupEdit.None, noChoice.Edit);
        Assert.Equal(ClaudeCodeSetupEdit.WholeDocument, empty.Edit);
        Assert.Equal(ClaudeCodeSetupEdit.BeforeFirstMember, settings.Edit);
        Assert.Equal(ClaudeCodeSetupEdit.AppendToOwnScript, script.Edit);
        Assert.NotEqual(empty.Text, settings.Text);
        Assert.NotEqual(settings.Text, script.Text);
        Assert.Equal("Replace everything in the file and save", empty.Title);
        Assert.Equal("Paste after the first { and save", settings.Title);
        Assert.Equal("Add to your status line script", script.Title);

        var guide = new ClaudeCodeSetupGuide(CreateSetup(), ClaudeCodeSettingsState.Unreadable)
            .WithLayoutChoice(ClaudeCodeSetupLayout.HasStatusLine)
            .WithSettingsState(ClaudeCodeSettingsState.NoStatusLine);
        Assert.Null(guide.LayoutChoice);
        Assert.Equal(ClaudeCodeSetupEdit.BeforeFirstMember, guide.PastePlan.Edit);
        Assert.Equal("Paste after the first { and save", guide.PasteTitle);
    }

    [Fact]
    public void ConnectedDiscardsManualChoiceButRetainsKnownPlan()
    {
        var unknown = CreatePlan(
            ClaudeCodeSettingsState.Unreadable,
            ClaudeCodeSetupLayout.HasStatusLine,
            connected: true);
        Assert.Equal(ClaudeCodeSetupEdit.None, unknown.Edit);
        Assert.Equal(string.Empty, unknown.Text);
        Assert.Equal("Paste and save", unknown.Title);

        var known = CreatePlan(
            ClaudeCodeSettingsState.OldCommand,
            ClaudeCodeSetupLayout.HasStatusLine,
            connected: true);
        Assert.Equal(ClaudeCodeSetupEdit.ReplaceCommandValue, known.Edit);
        Assert.True(known.ShowsCommandKey);
        Assert.True(known.CanCopy);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(ClaudeCodeSettingsState.Invalid)]
    [InlineData(ClaudeCodeSettingsState.Unreadable)]
    public void ConnectedNeverLeavesAnUnfinishedFileTitleBesideTheDoneStep(ClaudeCodeSettingsState? state)
    {
        // The first receipt ends the watch, so this title is never replaced by a later check.
        var plan = CreatePlan(state, connected: true);

        Assert.Equal("Paste and save", plan.Title);
        Assert.False(plan.CanCopy);
    }

    [Fact]
    public void PlanCompatibilityComparesEditDestinationAndTextNotTitle()
    {
        var choiceEmpty = CreatePlan(ClaudeCodeSettingsState.Unreadable, ClaudeCodeSetupLayout.EmptyFile);
        var noFile = CreatePlan(state: ClaudeCodeSettingsState.NoFile);
        Assert.NotEqual(choiceEmpty.Title, noFile.Title);
        Assert.True(choiceEmpty.IsCompatibleWith(noFile));

        var emptyObject = CreatePlan(state: ClaudeCodeSettingsState.EmptyObject);
        Assert.False(choiceEmpty.IsCompatibleWith(emptyObject));

        var noStatusLine = CreatePlan(state: ClaudeCodeSettingsState.NoStatusLine);
        Assert.False(emptyObject.IsCompatibleWith(noStatusLine));

        var otherScript = CreatePlan(state: ClaudeCodeSettingsState.OtherStatusLine);
        var chosenScript = CreatePlan(ClaudeCodeSettingsState.Unreadable, ClaudeCodeSetupLayout.HasStatusLine);
        Assert.True(otherScript.IsCompatibleWith(chosenScript));

        var otherCommand = ClaudeCodeSetupPastePlan.Create(
            CreateSetup(command: Command + " --extra"),
            ClaudeCodeSettingsState.OldCommand,
            choice: null,
            connected: false);
        var oldCommand = CreatePlan(state: ClaudeCodeSettingsState.OldCommand);
        Assert.False(oldCommand.IsCompatibleWith(otherCommand));
    }

    [Fact]
    public void ChangedEditDestinationOrTextResetsProgressAndFencesTheClick()
    {
        var guide = new ClaudeCodeSetupGuide(CreateSetup(), ClaudeCodeSettingsState.Unreadable)
            .WithLayoutChoice(ClaudeCodeSetupLayout.EmptyFile)
            .MarkCopied()
            .MarkOpened();
        var sameEditDifferentTitle = guide.WithSettingsState(ClaudeCodeSettingsState.NoFile);
        Assert.True(sameEditDifferentTitle.IsCopied);
        Assert.True(sameEditDifferentTitle.IsOpened);
        Assert.Equal("Paste into the empty file and save", sameEditDifferentTitle.PasteTitle);

        var changedEdit = sameEditDifferentTitle.WithSettingsState(ClaudeCodeSettingsState.EmptyObject);
        Assert.False(changedEdit.IsCopied);
        Assert.False(changedEdit.IsOpened);
        Assert.Equal(ClaudeCodeSetupEdit.BetweenBraces, changedEdit.PastePlan.Edit);

        var script = new ClaudeCodeSetupGuide(CreateSetup(), ClaudeCodeSettingsState.Unreadable)
            .WithLayoutChoice(ClaudeCodeSetupLayout.HasStatusLine)
            .MarkCopied()
            .MarkOpened();
        var old = script.WithSettingsState(ClaudeCodeSettingsState.OldCommand);
        Assert.False(old.IsCopied);
        Assert.False(old.IsOpened);

        var compatibleSession = CreateSessionWithChoice(ClaudeCodeSetupLayout.EmptyFile);
        var compatibleClick = compatibleSession.BeginClick(ClaudeCodeSetupButton.Copy);
        Assert.NotNull(compatibleClick);
        Assert.Equal(
            ClaudeCodeSetupEffect.CopyShownText,
            compatibleSession.FinishClick(compatibleSession.InspectForClick(compatibleClick, () => ClaudeCodeSettingsState.NoFile)));
        Assert.Equal(ClaudeCodeSettingsState.NoFile, compatibleSession.Guide.SettingsState);

        var changedSession = CreateSessionWithChoice(ClaudeCodeSetupLayout.HasSettings);
        var changedClick = changedSession.BeginClick(ClaudeCodeSetupButton.Copy);
        Assert.NotNull(changedClick);
        Assert.Equal(
            ClaudeCodeSetupEffect.ShowChangedText,
            changedSession.FinishClick(changedSession.InspectForClick(changedClick, () => ClaudeCodeSettingsState.OldCommand)));
        Assert.Equal(ClaudeCodeSettingsState.OldCommand, changedSession.Guide.SettingsState);
    }

    private static void ApplyLabeledChoice(
        string label,
        ClaudeCodeSetupLayout choice,
        ClaudeCodeSettingsState? state,
        bool hasSettingsFolder)
    {
        var plan = CreatePlan(state, choice, hasSettingsFolder: hasSettingsFolder);
        switch (label)
        {
            case "Empty or {}":
                Assert.Equal(ClaudeCodeSetupEdit.WholeDocument, plan.Edit);
                Assert.Equal("Replace everything in the file and save", plan.Title);
                foreach (var original in new[] { "", " \n", "{}" })
                {
                    using var parsed = JsonDocument.Parse(ApplyWholeDocument(plan, original));
                    AssertStatusLine(parsed.RootElement, Command);
                    AssertSingleStatusLine(parsed.RootElement);
                }

                Assert.False(plan.PastesInsideBraces);
                break;
            case "Other settings":
                Assert.Equal(ClaudeCodeSetupEdit.BeforeFirstMember, plan.Edit);
                Assert.Equal("Paste after the first { and save", plan.Title);
                foreach (var original in new[]
                         {
                             """{"theme":"dark","hooks":{"a":[]}}""",
                             """{"nested":{"x":[1,2,{"y":true}]},"theme":"dark"}""",
                         })
                {
                    using var parsed = JsonDocument.Parse(ApplyAfterFirstBrace(plan, original));
                    AssertStatusLine(parsed.RootElement, Command);
                    AssertSingleStatusLine(parsed.RootElement);
                    Assert.Equal("dark", parsed.RootElement.GetProperty("theme").GetString());
                }

                Assert.True(plan.PastesInsideBraces);
                break;
            case "Has statusLine":
                Assert.Equal(ClaudeCodeSetupEdit.AppendToOwnScript, plan.Edit);
                Assert.Equal("Add to your status line script", plan.Title);
                Assert.Equal(Command, plan.Text);
                const string existingScript =
                    "{\"theme\":\"dark\",\"statusLine\":{\"type\":\"command\",\"command\":\"C:/Old/custom-script.cmd\"}}";
                Assert.Equal(existingScript, ApplyAppendToOwnScript(plan, existingScript));
                Assert.True(plan.UsesStatusLineScript);
                break;
            default:
                Assert.Fail($"Unknown label: {label}");
                break;
        }
    }

    private static string ApplyWholeDocument(ClaudeCodeSetupPastePlan plan, string original)
    {
        _ = original;
        return plan.Text;
    }

    private static string ApplyBetweenBraces(ClaudeCodeSetupPastePlan plan, string original) =>
        $"{original[0]}\n{plan.Text}\n{original[1..]}";

    private static string ApplyAfterFirstBrace(ClaudeCodeSetupPastePlan plan, string original) =>
        $"{original[0]}\n{plan.Text}\n{original[1..]}";

    private static string ApplyReplaceCommandValue(
        ClaudeCodeSetupPastePlan plan,
        string original,
        string oldLiteral) =>
        original.Replace(oldLiteral, plan.Text, StringComparison.Ordinal);

    private static string ApplyAppendToOwnScript(ClaudeCodeSetupPastePlan plan, string original)
    {
        _ = plan;
        return original;
    }

    private static ClaudeCodeSetupPastePlan CreatePlan(
        ClaudeCodeSettingsState? state = null,
        ClaudeCodeSetupLayout? choice = null,
        bool connected = false,
        bool hasSettingsFolder = true) =>
        ClaudeCodeSetupPastePlan.Create(
            CreateSetup(hasSettingsFolder: hasSettingsFolder),
            state,
            choice,
            connected);

    private static ClaudeCodeSetupSession CreateSessionWithChoice(ClaudeCodeSetupLayout choice)
    {
        var session = new ClaudeCodeSetupSession(CreateSetup());
        session.ObserveWatchSettings(1, session.ReadSettings(() => ClaudeCodeSettingsState.Unreadable));
        _ = session.ChooseLayout(choice);
        return session;
    }

    private static ClaudeCodeSetupPresentation CreateSetup(
        string? command = null,
        bool hasSettingsFolder = true) =>
        ClaudeCodeSetupPresentation.Unavailable with
        {
            IsAvailable = true,
            Command = command ?? Command,
            SettingsPath = hasSettingsFolder ? @"C:\Synthetic\settings.json" : "settings.json",
        };

    private static void AssertStatusLine(JsonElement root, string command)
    {
        var statusLine = root.GetProperty("statusLine");
        Assert.Equal("command", statusLine.GetProperty("type").GetString());
        Assert.Equal(command, statusLine.GetProperty("command").GetString());
    }

    private static void AssertSingleStatusLine(JsonElement root) =>
        Assert.Equal(1, root.EnumerateObject().Count(property => property.Name == "statusLine"));
}
