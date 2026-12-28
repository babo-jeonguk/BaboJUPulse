namespace BaboJUPulse.ArchitectureTests;

[Trait("Category", "RepositoryPolicy")]
public sealed class AccountFeedbackContractTests
{
    [Fact]
    public void AccountFeedbackUsesSharedNoticeWithRedactedCopyAndOriginalTones()
    {
        var source = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AccountOperationFeedback.cs");
        Assert.DoesNotContain("MessageBox", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Trace.", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Console.", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Debug.", source, StringComparison.Ordinal);
        Assert.Contains("_promptHost = promptHost;", source, StringComparison.Ordinal);
        Assert.Contains("_promptHost.ShowNotice(", source, StringComparison.Ordinal);
        Assert.Contains("new PulsePromptMessage(", source, StringComparison.Ordinal);
        Assert.Contains("\"Account operation\"", source, StringComparison.Ordinal);
        Assert.Contains("PulsePromptTone.Information", source, StringComparison.Ordinal);
        Assert.Contains("PulsePromptTone.Caution", source, StringComparison.Ordinal);
        Assert.DoesNotContain("promptHost.Confirm", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Confirm(", source, StringComparison.Ordinal);

        var show = SettingsContractSyntax.MethodText(source, "Show");
        Assert.Contains(
            "notice.IsInformation?PulsePromptTone.Information:PulsePromptTone.Caution",
            Compact(show),
            StringComparison.Ordinal);
        Assert.DoesNotContain("DialogResult", source, StringComparison.Ordinal);

        Assert.Contains(
            "newProviderEnrollmentFlow(accountManager,popup,promptHost,_feedback.Show,",
            Compact(TrackedFiles.ReadText("src/BaboJUPulse/Tray/AccountActionHost.cs")),
            StringComparison.Ordinal);
    }

    private static string Compact(string text) =>
        string.Concat(text.Where(character => !char.IsWhiteSpace(character)));
}
