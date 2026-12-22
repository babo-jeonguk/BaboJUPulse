namespace BaboJUPulse.ArchitectureTests;

[Trait("Category", "RepositoryPolicy")]
public sealed class ClaudeCodeSetupReopenContractTests
{
    [Fact]
    public void FinishSetupUsesTheSharedGateAndOnlyReadsTheClickedAccount()
    {
        var controller = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AccountUiController.cs");
        var finish = MethodBody(controller, "Task FinishSetupAsync(");

        AssertInOrder(
            finish,
            "if (!_addAccountGate.TryEnter())",
            "return;",
            "_accountManager.GetConfiguration(accountId)",
            "!string.Equals(configuration.ProviderId, \"claude-code\", StringComparison.Ordinal)",
            "return;",
            "ClaudeCodeAccountEnrollmentRequests.CreateSetupPresentation(",
            "accountId,",
            "configuration);",
            "new ClaudeCodeSetupReopen(configuration.Alias, setup)",
            "AccountAddFlow.FinishClaudeCodeSetupAsync(",
            "_addAccountGate.Exit();");
        foreach (var forbidden in new[]
                 {
                     "EnrollAsync",
                     "RebindAsync",
                     "RemoveAsync",
                     "UpdateAliasAsync",
                     "DisableAsync",
                     "EnableAsync",
                     "TryRequestRefresh",
                     "GetAddAccountAvailabilityAsync",
             })
        {
            Assert.DoesNotContain(forbidden, finish, StringComparison.Ordinal);
        }

        Assert.Contains("popup.FinishSetupRequested += OnFinishSetupRequested;", controller, StringComparison.Ordinal);
        AssertInOrder(
            MethodBody(controller, "void OnFinishSetupRequested("),
            "try",
            "_actions.FinishSetupAsync(account.AccountId, _lifetime.Token)",
            "catch (OperationCanceledException)");
    }

    [Fact]
    public void ReopenUsesTypedSetupOnlyWindowWithoutAvailabilityOrSubmission()
    {
        var flow = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AccountAddFlow.cs");
        var finishFlow = MethodBody(flow, "Task FinishClaudeCodeSetupAsync(");
        Assert.Contains("new AccountAddFlowHost(", finishFlow, StringComparison.Ordinal);
        Assert.Contains("host.RunSetupAsync(reopen, cancellationToken)", finishFlow, StringComparison.Ordinal);
        Assert.DoesNotContain("RunAsync(", finishFlow, StringComparison.Ordinal);
        Assert.DoesNotContain("EnrollAsync", flow, StringComparison.Ordinal);
        Assert.DoesNotContain("Refresh", flow, StringComparison.Ordinal);
        Assert.DoesNotContain("UpdateAlias", flow, StringComparison.Ordinal);

        var host = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AccountAddFlowHost.cs");
        var runSetup = MethodBody(host, "Task RunSetupAsync(");
        Assert.Contains("new AddAccountWindow(this, _enrollmentFlow, linked.Token, reopen)", runSetup, StringComparison.Ordinal);
        Assert.Contains("_attachDialogTheme(window);", runSetup, StringComparison.Ordinal);
        Assert.Contains("window.ShowDialog();", runSetup, StringComparison.Ordinal);
        Assert.Contains("window.DisposeWindow();", runSetup, StringComparison.Ordinal);
        foreach (var forbidden in new[]
                 {
                     "GetAvailabilityAsync",
                     "SubmitAsync",
                     "InitializeAsync",
                     "EnrollAsync",
                     "TryRequestRefresh",
                 })
        {
            Assert.DoesNotContain(forbidden, runSetup, StringComparison.Ordinal);
        }

        var controller = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AddAccountWindowController.cs");
        var constructor = MethodBody(controller, "AddAccountWindowController(");
        AssertInOrder(
            constructor,
            "if (_reopen is not null)",
            "_view.RenderSetupOnly(_reopen);",
            "_view.RenderState(_coordinator.State);");
        AssertInOrder(
            MethodBody(controller, "void OnLoaded("),
            "_loadedInitialized = true;",
            "if (_reopen is null)",
            "_coordinator.InitializeAsync(_lifetimeToken)");
        AssertInOrder(
            MethodBody(controller, "bool TryDismissOrDefer("),
            "if (_reopen is not null)",
            "return true;");
    }

    [Fact]
    public void ReopenHeadingShowsAliasAndExistingUnavailableTextWithoutAccountAdded()
    {
        var view = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AddAccountWindowView.cs");
        var render = MethodBody(view, "void RenderSetupOnly(");

        AssertInOrder(
            render,
            "EnrollmentShellPresenter.SetHeader(",
            "_shell,",
            "\"Finish setup\",",
            "\"Finish Claude Code setup\",",
            "\"Close setup\",",
            "Icon.Settings",
            "_setupView.Render(setup, watchNow: false);",
            "setup.ResolveReopenStatusText(reopen.Alias)",
            "EnrollmentStatusTone.Ready",
            "EnrollmentStatusTone.Pending",
            "cancelVisible: false",
            "confirmVisible: false",
            "doneVisible: true",
            "EnrollmentShellPresenter.SetDoneEnabled(_shell, true);");
        Assert.DoesNotContain("Account added", render, StringComparison.Ordinal);
        Assert.DoesNotContain("UnavailableMessage", render, StringComparison.Ordinal);
        Assert.Contains("_setupOnly = true;", render, StringComparison.Ordinal);
        Assert.Contains("_editorHost.UpdateClaudeDetails();", render, StringComparison.Ordinal);
        Assert.Contains(
            "_setupOnly || _coordinator.State.Phase == AddAccountFlowPhase.ClaudeSetup",
            MethodBody(view, "FrameworkElement ResolveInitialFocus("),
            StringComparison.Ordinal);
        AssertInOrder(
            MethodBody(view, "void ApplyInitialFocusIfNeeded("),
            "if (!_window.IsVisible)",
            "return;",
            "if (_setupOnly)",
            "_setupView.StartWatch();");

        var reopen = TrackedFiles.ReadText("src/BaboJUPulse/Tray/ClaudeCodeSetupReopen.cs");
        Assert.Contains("internal sealed record ClaudeCodeSetupReopen(", reopen, StringComparison.Ordinal);
        Assert.Contains("ClaudeCodeSetupPresentation Setup", reopen, StringComparison.Ordinal);
    }

    private static void AssertInOrder(string source, params string[] fragments)
    {
        var position = 0;
        foreach (var fragment in fragments)
        {
            var index = source.IndexOf(fragment, position, StringComparison.Ordinal);
            Assert.True(index >= 0, $"Missing or out of order: {fragment}");
            position = index + fragment.Length;
        }
    }

    private static string MethodBody(string source, string methodName)
    {
        var marker = methodName.Contains('(', StringComparison.Ordinal)
            ? $" {methodName}"
            : $" {methodName}(";
        var index = source.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(index >= 0, $"Method not found: {methodName}");
        var brace = source.IndexOf('{', index);
        Assert.True(brace >= 0, $"Method body not found: {methodName}");
        var depth = 0;
        for (var position = brace; position < source.Length; position++)
        {
            if (source[position] == '{')
            {
                depth++;
            }
            else if (source[position] == '}')
            {
                depth--;
                if (depth == 0)
                {
                    return source[(brace + 1)..position];
                }
            }
        }

        throw new InvalidOperationException($"Unclosed method body: {methodName}");
    }
}
