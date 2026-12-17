using Microsoft.CodeAnalysis.CSharp;

namespace BaboJUPulse.ArchitectureTests;

[Trait("Category", "RepositoryPolicy")]
public sealed class CloseContractRegressionTests
{
    [Fact]
    public void PromptConsentFlowRejectsElseCompoundHandledAndIndirectConsentCall()
    {
        var source = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDiscardDialog.xaml.cs");
        const string repeatGuard =
            "        if (e.IsRepeat)\n        {\n            return;\n        }";
        AssertContractRejects(() => CloseContractSyntax.AssertDiscardDialogConsentFlow(
            Replace(source, repeatGuard, repeatGuard + "\n        else\n        {\n            _ = e.Key;\n        }")));
        AssertContractRejects(() => CloseContractSyntax.AssertDiscardDialogConsentFlow(
            Replace(source, "        e.Handled = true;", "        e.Handled |= true;")));
        AssertContractRejects(() => CloseContractSyntax.AssertDiscardDialogConsentFlow(
            Replace(
                source,
                "    private void Decline() => DialogResult = false;",
                "    private void Decline() => DialogResult = false;\n\n"
                + "    private void Later() => OnDiscardClick();")));
        AssertContractRejects(() => CloseContractSyntax.AssertDiscardDialogConsentFlow(
            Replace(
                source,
                "    private void Decline() => DialogResult = false;",
                "    private void Decline() => DialogResult = false;\n\n"
                + "    private void Later()\n    {\n        System.Action later = () => OnDiscardClick();\n    }")));
    }

    [Fact]
    public void SettingsWindowEscFlowRejectsElseAndCompoundHandledAssignments()
    {
        var source = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogWindowInput.cs");
        const string repeatGuard =
            "                if (e.IsRepeat)\n                {\n                    return;\n                }";
        AssertContractRejects(() => CloseContractSyntax.AssertSettingsWindowEscFlow(
            Replace(source, repeatGuard, repeatGuard + "\n                else\n                {\n                    _dialog.Close();\n                }")));
        const string handled =
            "            if (e.Key == Key.Escape)\n            {\n                e.Handled = true;";
        AssertContractRejects(() => CloseContractSyntax.AssertSettingsWindowEscFlow(
            Replace(source, handled, handled.Replace("=", "|=", StringComparison.Ordinal))));
    }

    [Fact]
    public void SettingsBindingContractRejectsDeferredUncalledAndQualifiedUnsubscribe()
    {
        var view = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogView.cs");
        const string closing = "        dialog.Closing += OnClosing;";
        AssertContractRejects(() => SettingsBindingSyntax.AssertSingleEventSubscription(
            Replace(
                view,
                closing,
                "        System.Action later = () =>\n        {\n            dialog.Closing += OnClosing;\n        };"),
            "SettingsDialogView",
            "AttachWindow",
            "dialog.Closing",
            "OnClosing"));
        AssertContractRejects(() => SettingsBindingSyntax.AssertSingleEventSubscription(
            Replace(
                view,
                closing,
                "        if (false)\n        {\n            dialog.Closing += OnClosing;\n        }"),
            "SettingsDialogView",
            "AttachWindow",
            "dialog.Closing",
            "OnClosing"));
        var movedToDeadMethod = Replace(view, closing, string.Empty);
        movedToDeadMethod = Replace(
            movedToDeadMethod,
            "    private void OnClosed(",
            "    private void Dead()\n    {\n        dialog.Closing += OnClosing;\n    }\n\n    private void OnClosed(");
        AssertContractRejects(() => SettingsBindingSyntax.AssertSingleEventSubscription(
            movedToDeadMethod,
            "SettingsDialogView",
            "AttachWindow",
            "dialog.Closing",
            "OnClosing"));
        AssertContractRejects(() => SettingsBindingSyntax.AssertSingleEventSubscription(
            Replace(view, closing, closing + "\n        dialog.Closing -= this.OnClosing;"),
            "SettingsDialogView",
            "AttachWindow",
            "dialog.Closing",
            "OnClosing"));
        AssertContractRejects(() => SettingsBindingSyntax.AssertSingleEventSubscription(
            Replace(view, closing, string.Empty),
            "SettingsDialogView",
            "AttachWindow",
            "dialog.Closing",
            "OnClosing"));
    }

    [Fact]
    public void SettingsBindingContractAcceptsEquivalentThisQualifiedHandler()
    {
        var view = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogView.cs");
        var qualified = Replace(
            view,
            "        dialog.Closing += OnClosing;",
            "        dialog.Closing += this.OnClosing;");
        SettingsBindingSyntax.AssertSingleEventSubscription(
            qualified,
            "SettingsDialogView",
            "AttachWindow",
            "dialog.Closing",
            "OnClosing");

        var invoked = Replace(
            view,
            "        AttachWindow(dialog);",
            "        this.AttachWindow(dialog);");
        SettingsWiringSyntax.AssertConstructorInvokes(
            invoked,
            "SettingsDialogView",
            "AttachWindow",
            "dialog");
    }

    [Fact]
    public void ConstructorWiringRejectsWrongReceiverDeferredInvocationAndWrongArgument()
    {
        var view = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogView.cs");
        const string attach = "        AttachWindow(dialog);";
        AssertContractRejects(() => SettingsWiringSyntax.AssertConstructorInvokes(
            Replace(view, attach, "        other.AttachWindow(dialog);"),
            "SettingsDialogView",
            "AttachWindow",
            "dialog"));
        AssertContractRejects(() => SettingsWiringSyntax.AssertConstructorInvokes(
            Replace(view, attach, "        System.Action later = () => AttachWindow(dialog);"),
            "SettingsDialogView",
            "AttachWindow",
            "dialog"));
        AssertContractRejects(() => SettingsWiringSyntax.AssertConstructorInvokes(
            Replace(view, attach, "        AttachWindow(other);"),
            "SettingsDialogView",
            "AttachWindow",
            "dialog"));
    }

    [Fact]
    public void CanApplyGuardMustDirectlyDominateEffects()
    {
        var coordinator = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogRunCoordinator.cs");
        const string guard =
            "            if (!draft.CanApply)\n            {\n                return;\n            }";
        var nested = Replace(
            coordinator,
            guard,
            "            if (draft is not null)\n            {\n"
            + "                if (!draft.CanApply)\n                {\n                    return;\n                }\n"
            + "            }");
        AssertContractRejects(() => SettingsGuardSyntax.AssertDirectGuardDominatesEffects(
            nested,
            "OnApplyRequested",
            "draft=_activeDraft",
            "!draft.CanApply",
            "dialog=_activeDialog",
            "_applyActive=true",
            "_workGate.TryEnter()",
            "dialog.TryBeginBusy()"));
    }

    [Fact]
    public void CompactRemovesInternalCommentsAndWhitespace()
    {
        var expression = SyntaxFactory.ParseExpression("!draft./* comment */CanApply");
        Assert.Equal("!draft.CanApply", SettingsContractSyntax.Compact(expression));
    }

    private static string Replace(string source, string oldValue, string newValue)
    {
        Assert.Contains(oldValue, source, StringComparison.Ordinal);
        return source.Replace(oldValue, newValue, StringComparison.Ordinal);
    }

    private static void AssertContractRejects(Action assertion)
    {
        var exception = Record.Exception(assertion);
        Assert.NotNull(exception);
    }
}
