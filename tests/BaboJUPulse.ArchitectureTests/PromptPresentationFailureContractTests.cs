using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace BaboJUPulse.ArchitectureTests;

[Trait("Category", "RepositoryPolicy")]
public sealed class PromptPresentationFailureContractTests
{
    private const string HostPath = "src/BaboJUPulse/Tray/SharedUi/PulsePromptHost.cs";

    [Fact]
    public void ImmediateNoticeFailureUsesPersistentFallbackOnceWithoutRetryOrNativeFallback()
    {
        var source = TrackedFiles.ReadText(HostPath);
        Assert.DoesNotContain("MessageBox", source, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowStartupFailure", source, StringComparison.Ordinal);

        var showNotice = SettingsContractSyntax.MethodText(source, "ShowNotice");
        AssertOrdered(showNotice, "if (IsStopping())", "if (!CanUseOwner(owner))");
        AssertOrdered(showNotice, "if (!CanUseOwner(owner))", "ReportUnpresentedNotice(message);");
        Assert.Contains("var presentation = ShowPrompt(", showNotice, StringComparison.Ordinal);
        Assert.Equal(1, CountOccurrences(showNotice, "presentation.ReportFallbackOnce("));
        Assert.Contains(
            "_ = presentation.ReportFallbackOnce(() => ReportUnpresentedNotice(message));",
            showNotice,
            StringComparison.Ordinal);
        Assert.Equal(2, CountOccurrences(showNotice, "ReportUnpresentedNotice(message)"));
        Assert.DoesNotContain("prompt.Loaded", source, StringComparison.Ordinal);
        Assert.DoesNotContain("OnPresented", source, StringComparison.Ordinal);

        var showPrompt = SettingsContractSyntax.MethodText(source, "ShowPrompt");
        Assert.Contains("var presentation = new PromptPresentationLatch();", showPrompt, StringComparison.Ordinal);
        Assert.Contains(
            "void OnContentRendered(object? sender, EventArgs e) => presentation.MarkContentRendered();",
            showPrompt,
            StringComparison.Ordinal);
        Assert.Contains("prompt.ContentRendered += OnContentRendered;", showPrompt, StringComparison.Ordinal);
        Assert.Contains("prompt.ContentRendered -= OnContentRendered;", showPrompt, StringComparison.Ordinal);
        Assert.Equal(1, CountOccurrences(showPrompt, "presentation.MarkCompletedNormally();"));
        AssertOrdered(
            showPrompt,
            "var result = prompt.ShowDialog();",
            "presentation.MarkCompletedNormally();");
        Assert.DoesNotContain("prompt.Loaded", showPrompt, StringComparison.Ordinal);
        Assert.DoesNotContain("PromptOutcome", source, StringComparison.Ordinal);
        Assert.DoesNotContain("ResourceReferenceKeyNotFoundException", showPrompt, StringComparison.Ordinal);
        Assert.Contains("ResourceReferenceKeyNotFoundException", source, StringComparison.Ordinal);

        var report = SettingsContractSyntax.MethodText(source, "ReportUnpresentedNotice");
        Assert.Contains(
            "if (IsStopping() || _dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished)",
            report,
            StringComparison.Ordinal);
        AssertOrdered(report, "if (IsStopping() || _dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished)", "return;");
        AssertOrdered(
            report,
            "_persistentNoticeFallback is not { } fallback",
            "fallback(message.Body, ToFeedbackSeverity(message.Tone));");
        Assert.Contains(
            "catch (Exception exception) when (IsPresentationFailure(exception))",
            report,
            StringComparison.Ordinal);
        Assert.DoesNotContain("ShowNotice", report, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowPrompt", report, StringComparison.Ordinal);
        Assert.DoesNotContain("EnqueuePendingNoticeLocked", report, StringComparison.Ordinal);
        Assert.DoesNotContain("MessageBox", report, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowStartupFailure", report, StringComparison.Ordinal);

        var severity = SettingsContractSyntax.MethodText(source, "ToFeedbackSeverity");
        Assert.Contains("tone == PulsePromptTone.Information", severity, StringComparison.Ordinal);
        Assert.Contains("TrayNoticeSeverity.Information", severity, StringComparison.Ordinal);
        Assert.Contains("TrayNoticeSeverity.Warning", severity, StringComparison.Ordinal);
    }

    [Fact]
    public void QueuedNoticeFailureUsesSameFallbackAndRechecksShutdownAfterModal()
    {
        var source = TrackedFiles.ReadText(HostPath);
        var drain = SettingsContractSyntax.MethodText(source, "DrainPendingNotice");
        AssertOrdered(drain, "if (!CanUseOwner(pending.Owner))", "ReportUnpresentedNotice(pending.Message);");
        AssertOrdered(drain, "ReportUnpresentedNotice(pending.Message);", "continue;");
        AssertOrdered(drain, "var presentation = ShowPrompt(", "_ = presentation.ReportFallbackOnce(");
        Assert.Equal(1, CountOccurrences(drain, "presentation.ReportFallbackOnce("));
        var afterFallback = drain[drain.IndexOf("_ = presentation.ReportFallbackOnce(", StringComparison.Ordinal)..];
        AssertOrdered(afterFallback, "ReportFallbackOnce(", "if (IsStopping())");
        Assert.Contains(
            "() => ReportUnpresentedNotice(pending.Message));",
            afterFallback,
            StringComparison.Ordinal);
        Assert.Contains("_pendingNotices.Clear();", afterFallback, StringComparison.Ordinal);
        Assert.DoesNotContain("_pendingNotices.Add", drain, StringComparison.Ordinal);
        Assert.DoesNotContain("EnqueuePendingNoticeLocked", drain, StringComparison.Ordinal);
        Assert.DoesNotContain("MessageBox", drain, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowStartupFailure", drain, StringComparison.Ordinal);

        var finallyText = PulsePromptContractSyntax.GetShowPromptFinally(source);
        Assert.Contains("SchedulePendingNoticeDrain();", finallyText, StringComparison.Ordinal);
        Assert.DoesNotContain("DrainPendingNotice();", finallyText, StringComparison.Ordinal);

        var schedule = SettingsContractSyntax.MethodText(source, "SchedulePendingNoticeDrain");
        Assert.Contains(
            "_dispatcher.InvokeAsync(DrainPendingNotice, DispatcherPriority.Normal);",
            schedule,
            StringComparison.Ordinal);
        Assert.Contains(
            "if (_drainingNotices || _activePrompt is not null || _pendingNotices.Count == 0)",
            schedule,
            StringComparison.Ordinal);
        Assert.Contains("if (IsStoppingLocked())", schedule, StringComparison.Ordinal);
        Assert.Contains("_pendingNotices.Clear();", schedule, StringComparison.Ordinal);
        Assert.Contains("ReportPendingNoticesAfterScheduleFailure();", schedule, StringComparison.Ordinal);

        var pendingReport = SettingsContractSyntax.MethodText(
            source,
            "ReportPendingNoticesAfterScheduleFailure");
        Assert.Contains("ReportUnpresentedNotice(notice.Message);", pendingReport, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowPrompt", pendingReport, StringComparison.Ordinal);
        Assert.DoesNotContain("EnqueuePendingNoticeLocked", pendingReport, StringComparison.Ordinal);
    }

    [Fact]
    public void TraySettingsHostWiresDedicatedFeedbackFallbackWithSeverityIntoPromptHost()
    {
        var host = TrackedFiles.ReadText("src/BaboJUPulse/Tray/Settings/TraySecondarySettingsHost.cs");
        Assert.Contains(
            "_promptHost = CreatePromptHost(popup, viewModel, attachDialogTheme);",
            host,
            StringComparison.Ordinal);
        Assert.Contains(
            "() => viewModel.ShowFeedbackNotice(message, severity)",
            host,
            StringComparison.Ordinal);
        Assert.Contains(
            "() => _stopping,",
            host,
            StringComparison.Ordinal);
        Assert.Equal(1, CountOccurrences(host, "ShowQuotaNotice"));
        AssertSettingsContextArguments(host);

        var promptHost = TrackedFiles.ReadText(HostPath);
        Assert.Contains(
            "Action<string, TrayNoticeSeverity>? persistentNoticeFallback = null",
            promptHost,
            StringComparison.Ordinal);
        Assert.Contains(
            "_persistentNoticeFallback = persistentNoticeFallback;",
            promptHost,
            StringComparison.Ordinal);
        Assert.Contains(
            "fallback(message.Body, ToFeedbackSeverity(message.Tone));",
            promptHost,
            StringComparison.Ordinal);

        var feedback = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AccountOperationFeedback.cs");
        Assert.Contains("_promptHost.ShowNotice(", feedback, StringComparison.Ordinal);

        var controller = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AccountUiController.cs");
        Assert.Contains("_viewModel.ShowQuotaNotice(message)", controller, StringComparison.Ordinal);
        var factory = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AccountUiControllerFactory.cs");
        Assert.Contains("viewModel.ShowQuotaNotice(message)", factory, StringComparison.Ordinal);
    }

    /// <summary>
    /// Holds the only allowed use of ShowQuotaNotice in the host. It is a direct call, and
    /// showMessage is queued, so neither may take the place of the other.
    /// </summary>
    private static void AssertSettingsContextArguments(string host)
    {
        var creation = Assert.Single(
            CSharpSyntaxTree.ParseText(host).GetRoot()
                .DescendantNodes()
                .OfType<ObjectCreationExpressionSyntax>(),
            candidate => SettingsContractSyntax.Compact(candidate.Type) == "SettingsCoordinatorContext");
        var arguments = Assert.IsType<ArgumentListSyntax>(creation.ArgumentList).Arguments;
        Assert.Equal(
            [
                "viewModel.AccountList",
                "viewModel.ShowPreferencesNotice",
                "viewModel.ShowQuotaNotice",
                "_sessionOwner.Sessions",
                "cancellationToken=>AccountOrderSnapshotFactory.ReadAsync(accountManager,cancellationToken)",
                "_sessionOwner.CurrentExecutableFailureMessage",
                "notificationPreferencesApplied",
                "showMessage",
                "newSettingsDialogHost(popup,attachDialogTheme,_promptHost)",
            ],
            arguments.Select(SettingsContractSyntax.Compact));
    }

    private static void AssertOrdered(string scope, string first, string second)
    {
        var firstIndex = scope.IndexOf(first, StringComparison.Ordinal);
        var secondIndex = scope.IndexOf(second, StringComparison.Ordinal);
        Assert.True(firstIndex >= 0, $"Expected source to contain '{first}'.");
        Assert.True(secondIndex > firstIndex, $"Expected '{second}' to follow '{first}'.");
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = text.IndexOf(value, StringComparison.Ordinal);
        while (index >= 0)
        {
            count++;
            index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal);
        }

        return count;
    }
}
