using System.Text.Json;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeSetupGuideTests
{
    private const string Command =
        "powershell -NoProfile -Command \"& 'C:/My Tools/helper.exe' --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222\"";

    [Fact]
    public void OnlyAReceiptCompletesPastingAndUse()
    {
        var start = CreateGuide();
        AssertSteps(start, ClaudeCodeSetupStepState.Current, ClaudeCodeSetupStepState.Pending, ClaudeCodeSetupStepState.Pending);
        Assert.Equal("Waiting", start.ReceiptText);

        var copied = start.MarkCopied();
        AssertSteps(copied, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Current, ClaudeCodeSetupStepState.Pending);

        var opened = copied.MarkOpened();
        AssertSteps(opened, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Current, ClaudeCodeSetupStepState.Current);
        Assert.False(opened.IsConnected);

        var received = opened.WithReceipt(PassiveReceiptStatus.Received);
        AssertSteps(received, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Done, ClaudeCodeSetupStepState.Done);
        Assert.Equal("Connected", received.ReceiptText);
    }

    [Theory]
    [InlineData(PassiveReceiptStatus.Conflict, "Use one at a time")]
    [InlineData(PassiveReceiptStatus.Unavailable, "Can't read")]
    public void ProblemsAreNeverShownAsConnected(PassiveReceiptStatus receipt, string expected)
    {
        var guide = CreateGuide().MarkCopied().MarkOpened().WithReceipt(receipt);

        Assert.True(guide.HasReceiptProblem);
        Assert.False(guide.IsConnected);
        Assert.Contains(expected, guide.ReceiptText, StringComparison.Ordinal);
        Assert.Equal(ClaudeCodeSetupStepState.Current, guide.UseStep);
    }

    [Theory]
    [InlineData("\"theme\": \"dark\" }")]
    [InlineData("\"hooks\": { \"a\": [] }, \"theme\": \"dark\" }")]
    public void EntryPastedAfterTheFirstBraceKeepsTheOtherSettings(string existing)
    {
        var guide = CreateGuide();

        using var settings = JsonDocument.Parse($"{{\n{guide.CopyText}\n{existing}");

        AssertStatusLine(settings.RootElement);
        Assert.Equal("dark", settings.RootElement.GetProperty("theme").GetString());
        Assert.True(guide.PastesInsideBraces);
        Assert.Equal("Paste after the first { and save", guide.PasteTitle);
    }

    [Fact]
    public void EmptyFileGetsACompleteDocument()
    {
        var guide = CreateGuide(isSettingsFileEmpty: true);

        using var settings = JsonDocument.Parse(guide.CopyText);

        AssertStatusLine(settings.RootElement);
        Assert.False(guide.PastesInsideBraces);
        Assert.Equal("Paste over the empty file and save", guide.PasteTitle);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExistingStatusLineGetsOnlyTheCommandAndNeedsNoFile(bool isSettingsFileEmpty)
    {
        var guide = CreateGuide(isSettingsFileEmpty).WithStatusLine(true);

        Assert.Equal(Command, guide.CopyText);
        Assert.False(guide.PastesInsideBraces);
        Assert.Equal(ClaudeCodeSetupStepState.Current, guide.MarkCopied().UseStep);
    }

    [Fact]
    public void ChangingTheTextRequiresCopyingAgainButKeepsTheReceipt()
    {
        var copied = CreateGuide()
            .MarkCopied()
            .MarkOpened()
            .WithReceipt(PassiveReceiptStatus.Conflict);

        Assert.Same(copied, copied.WithStatusLine(false));
        var changed = copied.WithStatusLine(true);
        Assert.Equal(ClaudeCodeSetupStepState.Current, changed.CopyStep);
        Assert.False(changed.IsOpened);
        Assert.Equal(PassiveReceiptStatus.Conflict, changed.Receipt);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFileThatChangedNeedsTheOtherTextCopied(bool wasEmpty)
    {
        var copied = CreateGuide(wasEmpty).MarkCopied();

        Assert.Same(copied, copied.WithSettingsFile(wasEmpty));
        var changed = copied.WithSettingsFile(!wasEmpty);
        Assert.False(changed.IsCopied);
        Assert.Equal(wasEmpty, changed.PastesInsideBraces);
        Assert.NotEqual(copied.CopyText, changed.CopyText);
        Assert.NotEqual(copied.PasteTitle, changed.PasteTitle);
        Assert.True(copied.WithStatusLine(true).MarkCopied().WithSettingsFile(!wasEmpty).IsCopied);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TextSelectedByHandIsAlsoOutdatedOnlyWhenItChanged(bool wasEmpty)
    {
        var notMarkedCopied = CreateGuide(wasEmpty);
        var script = notMarkedCopied.WithStatusLine(true);

        Assert.NotEqual(notMarkedCopied.CopyText, notMarkedCopied.WithSettingsFile(!wasEmpty).CopyText);
        Assert.Equal(notMarkedCopied.CopyText, notMarkedCopied.WithSettingsFile(wasEmpty).CopyText);
        Assert.Equal(script.CopyText, script.WithSettingsFile(!wasEmpty).CopyText);
    }

    [Fact]
    public void UnavailableSetupOffersNothingToCopyOrOpen()
    {
        var guide = new ClaudeCodeSetupGuide(
            ClaudeCodeSetupPresentation.HelperMissing,
            isSettingsFileEmpty: true);

        Assert.Equal(string.Empty, guide.CopyText);
        Assert.Same(guide, guide.MarkCopied());
        Assert.Same(guide, guide.MarkOpened());
    }

    private static void AssertStatusLine(JsonElement root)
    {
        var statusLine = root.GetProperty("statusLine");
        Assert.Equal("command", statusLine.GetProperty("type").GetString());
        Assert.Equal(Command, statusLine.GetProperty("command").GetString());
    }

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

    private static ClaudeCodeSetupGuide CreateGuide(bool isSettingsFileEmpty = false) =>
        new(
            ClaudeCodeSetupPresentation.Unavailable with
            {
                IsAvailable = true,
                Command = Command,
                SettingsPath = @"C:\Synthetic\settings.json",
            },
            isSettingsFileEmpty);
}
