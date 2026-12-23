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
        Assert.DoesNotContain("exception.Message", source, StringComparison.Ordinal);
        Assert.DoesNotContain(".ToString()", source, StringComparison.Ordinal);
        Assert.Contains("_promptHost = promptHost;", source, StringComparison.Ordinal);
        Assert.Contains("_promptHost.ShowNotice(", source, StringComparison.Ordinal);
        Assert.Contains("new PulsePromptMessage(", source, StringComparison.Ordinal);
        Assert.Contains("\"Account operation\"", source, StringComparison.Ordinal);
        Assert.Contains("Describe(result, providerId)", source, StringComparison.Ordinal);
        Assert.Contains("PulsePromptTone.Information", source, StringComparison.Ordinal);
        Assert.Contains("PulsePromptTone.Caution", source, StringComparison.Ordinal);
        Assert.DoesNotContain("promptHost.Confirm", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Confirm(", source, StringComparison.Ordinal);

        var run = SettingsContractSyntax.MethodText(source, "RunAsync");
        Assert.Contains("catch (OperationCanceledException)", run, StringComparison.Ordinal);
        Assert.Contains("catch(OperationCanceledException){}", Compact(run), StringComparison.Ordinal);
        var show = SettingsContractSyntax.MethodText(source, "Show");
        AssertOrdered(show, "if (result.IsSuccess)", "return;");
        AssertOrdered(show, "return;", "_promptHost.ShowNotice(");
        Assert.Contains(
            "result.IsDeferredActivation?PulsePromptTone.Information:PulsePromptTone.Caution",
            Compact(show),
            StringComparison.Ordinal);
        Assert.DoesNotContain("DialogResult", source, StringComparison.Ordinal);
    }

    [Fact]
    public void AccountFeedbackPreservesCompleteRedactedDescribeMapping()
    {
        var source = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AccountOperationFeedback.cs");
        foreach (var expected in new[]
                 {
                     "The account operation did not clean up all local or protected state. Retry removal before re-enrolling, and follow the provider guidance if retry cannot complete.",
                     "The previous quota read is still finishing. Quota monitoring was not started; try again after it completes.",
                     "The local account configuration or protected credential could not be updated.",
                     "The local account binding is missing. Rebind, replace the key, or remove the account.",
                     "The provider rejected or lost the saved authorization. Sign in with the provider CLI, or replace the key, then try again.",
                     "The provider denied quota access. Check the account permissions or subscription, then replace or remove the account.",
                     "This account does not expose a supported subscription quota.",
                     "The selected Antigravity executable was rejected or changed after approval. Choose a signed Windows x64 antigravity.exe or agy.exe, then remove and re-enroll to approve the current binary. Scripts, shims, untrusted or unreadable metadata, and changed files are not accepted.",
                     "Another account already uses this local context directory. Select a distinct existing directory for the new account.",
                     "Select an existing local context directory for this account.",
                     "The local context directory could not be resolved safely. Select an existing directory and try again.",
                     "The account was not added because the local limit, the provider's one-account limit, or another in-flight add prevented it. Remove an account or wait for the other operation, then try again.",
                     "The provider did not respond. Try again later.",
                     "The provider returned an unsupported response.",
                     "The saved credential no longer matches this account. Rebind or replace the key, then try again.",
                     "The protected provider key is missing or invalid. Rebind, replace the key, or remove the account.",
                     "The provider asked to wait longer than the supported retry window. Quota monitoring is paused; re-enable it later to retry.",
                     "The passive source has not provided data yet. Run the forwarding command in the intended application, then refresh.",
                     "Conflicting passive values were received. Wait for a consistent update before trusting the displayed quota.",
                     "The account operation could not be completed.",
                 })
        {
            Assert.Contains(expected, source, StringComparison.Ordinal);
        }

        foreach (var forbidden in new[]
                 {
                     "result.Failure?.Message",
                     "result.Failure?.ToString",
                     "exception.",
                     "Failure.Detail",
                     "RawResponse",
                     "HttpStatus",
                     "AccountId",
                     "Alias",
                 })
        {
            Assert.DoesNotContain(forbidden, source, StringComparison.Ordinal);
        }
    }

    private static void AssertOrdered(string scope, string first, string second)
    {
        var firstIndex = scope.IndexOf(first, StringComparison.Ordinal);
        var secondIndex = scope.IndexOf(second, StringComparison.Ordinal);
        Assert.True(firstIndex >= 0, $"Expected source to contain '{first}'.");
        Assert.True(secondIndex > firstIndex, $"Expected '{second}' to follow '{first}'.");
    }

    private static string Compact(string text) =>
        string.Concat(text.Where(character => !char.IsWhiteSpace(character)));
}
