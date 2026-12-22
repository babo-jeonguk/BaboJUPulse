using System.Text.Json;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeSetupGuideTests
{
    private const string Template = "\"<forwarder-path>\" --capture generation-1 --context context-1";

    [Fact]
    public void StepsAdvanceFromHelperToCopyToPaste()
    {
        var start = CreateGuide();
        AssertSteps(start, ClaudeCodeSetupStepState.Current, ClaudeCodeSetupStepState.Pending, ClaudeCodeSetupStepState.Pending);
        Assert.Equal("BaboJUPulse.ClaudeCode.StatusLine.exe", start.HelperText);

        var chosen = SelectHelper(start, @"C:\Tools\BaboJUPulse.ClaudeCode.StatusLine.exe");
        AssertSteps(chosen, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Current, ClaudeCodeSetupStepState.Pending);

        AssertSteps(chosen.MarkCopied(), ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Current);
    }

    [Fact]
    public void CopyingThePlaceholderDoesNotCompleteAnyStep()
    {
        var copied = CreateGuide().MarkCopied();

        Assert.Contains("<forwarder-path>", copied.CopyText, StringComparison.Ordinal);
        AssertSteps(copied, ClaudeCodeSetupStepState.Current, ClaudeCodeSetupStepState.Pending, ClaudeCodeSetupStepState.Pending);
    }

    [Theory]
    [InlineData(@"C:\Tools\BaboJUPulse.ClaudeCode.StatusLine.exe", "C:/Tools/BaboJUPulse.ClaudeCode.StatusLine.exe")]
    [InlineData(@"D:\내 도구\BaboJUPulse.ClaudeCode.StatusLine.exe", "D:/내 도구/BaboJUPulse.ClaudeCode.StatusLine.exe")]
    [InlineData(@"c:\It's\babojupulse.claudecode.statusline.EXE", "c:/It's/babojupulse.claudecode.statusline.EXE")]
    public void SettingsEntryIsValidJsonForTheChosenHelper(string path, string expectedPath)
    {
        var guide = SelectHelper(CreateGuide(), path);

        using var settings = JsonDocument.Parse($"{{{guide.CopyText}}}");
        var statusLine = settings.RootElement.GetProperty("statusLine");
        Assert.Equal("command", statusLine.GetProperty("type").GetString());
        Assert.Equal(
            $"\"{expectedPath}\" --capture generation-1 --context context-1",
            statusLine.GetProperty("command").GetString());
        Assert.Contains(expectedPath, guide.CopyText, StringComparison.Ordinal);
    }

    [Fact]
    public void ExistingStatusLineCopiesOnlyTheBareCommand()
    {
        var guide = SelectHelper(CreateGuide(), @"C:\Tools\BaboJUPulse.ClaudeCode.StatusLine.exe")
            .SelectExistingStatusLine(true);

        Assert.Equal(
            "\"C:/Tools/BaboJUPulse.ClaudeCode.StatusLine.exe\" --capture generation-1 --context context-1",
            guide.CopyText);
    }

    [Fact]
    public void ChangingTheCopiedTextRequiresCopyingAgain()
    {
        var copied = SelectHelper(CreateGuide(), @"C:\A\BaboJUPulse.ClaudeCode.StatusLine.exe").MarkCopied();

        Assert.Same(copied, copied.SelectExistingStatusLine(false));
        Assert.Equal(ClaudeCodeSetupStepState.Current, copied.SelectExistingStatusLine(true).CopyStep);
        Assert.Equal(
            ClaudeCodeSetupStepState.Current,
            SelectHelper(copied, @"C:\B\BaboJUPulse.ClaudeCode.StatusLine.exe").CopyStep);
    }

    [Theory]
    [InlineData("")]
    [InlineData("BaboJUPulse.ClaudeCode.StatusLine.exe")]
    [InlineData(@"C:\Tools\Other.exe")]
    [InlineData(@"C:\Tools\NotBaboJUPulse.ClaudeCode.StatusLine.exe")]
    [InlineData(@"\\server\share\BaboJUPulse.ClaudeCode.StatusLine.exe")]
    [InlineData(@"C:\$HOME\BaboJUPulse.ClaudeCode.StatusLine.exe")]
    [InlineData(@"C:\a`b\BaboJUPulse.ClaudeCode.StatusLine.exe")]
    [InlineData("C:\\a\"b\\BaboJUPulse.ClaudeCode.StatusLine.exe")]
    public void RejectsPathsThatAreNotTheHelperOrCannotBeQuotedSafely(string path) =>
        Assert.Null(CreateGuide().SelectHelper(path));

    private static ClaudeCodeSetupGuide SelectHelper(ClaudeCodeSetupGuide guide, string path)
    {
        var selected = guide.SelectHelper(path);
        Assert.NotNull(selected);
        return selected;
    }

    private static void AssertSteps(
        ClaudeCodeSetupGuide guide,
        ClaudeCodeSetupStepState helper,
        ClaudeCodeSetupStepState copy,
        ClaudeCodeSetupStepState paste)
    {
        Assert.Equal(helper, guide.HelperStep);
        Assert.Equal(copy, guide.CopyStep);
        Assert.Equal(paste, guide.PasteStep);
    }

    private static ClaudeCodeSetupGuide CreateGuide() =>
        new(ClaudeCodeSetupPresentation.Unavailable with
        {
            IsAvailable = true,
            CommandTemplate = Template,
        });
}
