using Microsoft.CodeAnalysis;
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
        var withElse = Mutate(
            source,
            repeatGuard,
            repeatGuard + "\n        else\n        {\n            _ = e.Key;\n        }");
        AssertValidCSharp(withElse);
        AssertContractRejects(() => CloseContractSyntax.AssertDiscardDialogConsentFlow(withElse));

        const string handled = "        e.Handled = true;";
        var compound = Mutate(source, handled, "        e.Handled |= true;");
        AssertValidCSharp(compound);
        AssertContractRejects(() => CloseContractSyntax.AssertDiscardDialogConsentFlow(compound));

        const string decline = "    private void Decline() => DialogResult = false;";
        var directIndirect = Mutate(
            source,
            decline,
            decline + "\n\n    private void Later() => OnDiscardClick(this, new RoutedEventArgs());");
        AssertValidCSharp(directIndirect);
        AssertContractRejects(() => CloseContractSyntax.AssertDiscardDialogConsentFlow(directIndirect));

        var deferredIndirect = Mutate(
            source,
            decline,
            decline + "\n\n    private void Later()\n    {\n"
            + "        System.Action later = () => OnDiscardClick(this, new RoutedEventArgs());\n"
            + "    }");
        AssertValidCSharp(deferredIndirect);
        AssertContractRejects(() => CloseContractSyntax.AssertDiscardDialogConsentFlow(deferredIndirect));
    }

    [Fact]
    public void SettingsWindowEscFlowRejectsElseAndCompoundHandledAssignments()
    {
        var source = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogWindowInput.cs");
        const string repeatGuard =
            "                if (e.IsRepeat)\n                {\n                    return;\n                }";
        var withElse = Mutate(
            source,
            repeatGuard,
            repeatGuard + "\n                else\n                {\n                    _ = e.Key;\n                }");
        AssertValidCSharp(withElse);
        AssertContractRejects(() => CloseContractSyntax.AssertSettingsWindowEscFlow(withElse));

        const string handled =
            "            if (e.Key == Key.Escape)\n            {\n"
            + "                e.Handled = true;\n"
            + "                if (_thresholds.CancelActivePointerGesture())";
        const string handledCompound =
            "            if (e.Key == Key.Escape)\n            {\n"
            + "                e.Handled |= true;\n"
            + "                if (_thresholds.CancelActivePointerGesture())";
        var compound = Mutate(source, handled, handledCompound);
        AssertValidCSharp(compound);
        AssertContractRejects(() => CloseContractSyntax.AssertSettingsWindowEscFlow(compound));
    }

    [Fact]
    public void SettingsBindingContractRejectsDeferredUncalledSkippedAndQualifiedUnsubscribe()
    {
        var view = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogView.cs");
        const string closing = "        dialog.Closing += OnClosing;";

        AssertSubscriptionRejected(
            view,
            closing,
            "        System.Action later = () =>\n        {\n            dialog.Closing += OnClosing;\n        };");
        AssertSubscriptionRejected(
            view,
            closing,
            "        if (false)\n        {\n            dialog.Closing += OnClosing;\n        }");
        AssertSubscriptionRejected(
            view,
            closing,
            "        return;\n" + closing);
        AssertSubscriptionRejected(
            view,
            closing,
            "        if (dialog is null)\n        {\n            return;\n        }\n" + closing);
        AssertSubscriptionRejected(
            view,
            closing,
            closing + "\n        dialog.Closing -= this.OnClosing;");
        AssertSubscriptionRejected(view, closing, string.Empty);
        AssertSubscriptionRejected(
            view,
            closing,
            "        this.dialog.Closing += OnClosing;");
        AssertSubscriptionRejected(
            view,
            closing,
            "        CancelEventHandler OnClosing = (_, _) => { };\n"
            + closing);
        AssertSubscriptionRejected(
            view,
            "    private void AttachWindow(SettingsDialog dialog)",
            "    private void AttachWindow(SettingsDialog dialog, CancelEventHandler OnClosing)");
        AssertSubscriptionRejected(
            view,
            "    private void AttachWindow(SettingsDialog dialog)",
            "    private readonly CancelEventHandler OnClosing = (_, _) => { };\n\n"
            + "    private void AttachWindow(SettingsDialog dialog)");
        AssertSubscriptionRejected(
            view,
            closing,
            "        void OnClosing(object? sender, CancelEventArgs e)\n        {\n        }\n\n"
            + closing);

        var movedToDeadMethod = Mutate(view, closing, string.Empty);
        movedToDeadMethod = Mutate(
            movedToDeadMethod,
            "    private void OnClosed(",
            "    private void Dead(SettingsDialog dialog)\n    {\n"
            + "        dialog.Closing += OnClosing;\n"
            + "    }\n\n    private void OnClosed(");
        AssertValidCSharp(movedToDeadMethod);
        AssertContractRejects(() => SettingsBindingSyntax.AssertSingleEventSubscription(
            movedToDeadMethod,
            "SettingsDialogView",
            "AttachWindow",
            "dialog.Closing",
            "OnClosing"));
    }

    [Fact]
    public void SettingsBindingContractAcceptsEquivalentThisQualifiedHandler()
    {
        var view = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogView.cs");
        var qualified = Mutate(
            view,
            "        dialog.Closing += OnClosing;",
            "        dialog.Closing += this.OnClosing;");
        AssertValidCSharp(qualified);
        SettingsBindingSyntax.AssertSingleEventSubscription(
            qualified,
            "SettingsDialogView",
            "AttachWindow",
            "dialog.Closing",
            "OnClosing");

        var invoked = Mutate(
            view,
            "        AttachWindow(dialog);",
            "        this.AttachWindow(dialog);");
        AssertValidCSharp(invoked);
        SettingsWiringSyntax.AssertConstructorInvokes(
            invoked,
            "SettingsDialogView",
            "AttachWindow",
            "dialog");

        SettingsBindingSyntax.AssertSingleEventSubscription(
            view,
            "SettingsDialogView",
            "AttachWindow",
            "dialog.Closing",
            "OnClosing");
        var deferred = Mutate(
            view,
            "        dialog.Closing += OnClosing;",
            "        System.Action deferred = () =>\n        {\n"
            + "            if (dialog is null)\n            {\n                return;\n            }\n        };\n"
            + "        void DeferredLocal()\n        {\n"
            + "            if (dialog is null)\n            {\n                return;\n            }\n        }\n\n"
            + "        dialog.Closing += OnClosing;");
        AssertValidCSharp(deferred);
        SettingsBindingSyntax.AssertSingleEventSubscription(
            deferred,
            "SettingsDialogView",
            "AttachWindow",
            "dialog.Closing",
            "OnClosing");
    }

    [Fact]
    public void ConstructorWiringRejectsWrongReceiverDeferredInvocationAndWrongArgument()
    {
        var view = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogView.cs");
        const string attach = "        AttachWindow(dialog);";
        AssertConstructorInvocationRejected(
            view,
            attach,
            "        other.AttachWindow(dialog);");
        AssertConstructorInvocationRejected(
            view,
            attach,
            "        System.Action later = () => AttachWindow(dialog);");
        AssertConstructorInvocationRejected(
            view,
            attach,
            "        AttachWindow(other);");
        AssertConstructorInvocationRejected(
            view,
            attach,
            "        AttachWindow(this.dialog);");
        AssertConstructorInvocationRejected(
            view,
            attach,
            "        return;\n" + attach);
        AssertConstructorInvocationRejected(
            view,
            attach,
            "        if (dialog is null)\n        {\n            return;\n        }\n" + attach);
        AssertConstructorInvocationRejected(
            view,
            attach,
            "        System.Action<SettingsDialog> AttachWindow = _ => { };\n" + attach);
    }

    [Fact]
    public void ConstructorCreationRejectsSkippedFlowAndFieldArgument()
    {
        var view = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogView.cs");
        const string creation =
            "        _close = new SettingsDialogCloseController(\n"
            + "            dialog,\n"
            + "            draft,\n"
            + "            promptHost,\n"
            + "            () => _busy);";
        AssertConstructorCreationRejected(
            view,
            creation,
            "        return;\n" + creation);
        AssertConstructorCreationRejected(
            view,
            creation,
            "        if (dialog is null)\n        {\n            return;\n        }\n" + creation);
        AssertConstructorCreationRejected(
            view,
            creation,
            creation.Replace("            dialog,\n", "            this.dialog,\n", StringComparison.Ordinal));
        AssertConstructorCreationRejected(
            view,
            creation,
            creation.Replace("        _close = ", "        _other = ", StringComparison.Ordinal));
    }

    [Fact]
    public void CanApplyGuardMustDirectlyDominateEffects()
    {
        var coordinator = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogRunCoordinator.cs");
        const string guard =
            "            if (!draft.CanApply)\n            {\n                return;\n            }";
        var nested = Mutate(
            coordinator,
            guard,
            "            if (draft is not null)\n            {\n"
            + "                if (!draft.CanApply)\n                {\n                    return;\n                }\n"
            + "            }");
        AssertGuardRejected(nested);

        const string anchorAndGuard =
            "            draft = _activeDraft;\n"
            + "            if (!draft.CanApply)\n            {\n                return;\n            }";
        var earlyEffect = Mutate(
            coordinator,
            anchorAndGuard,
            "            draft = _activeDraft;\n"
            + "            this._workGate.TryEnter();\n"
            + "            if (!draft.CanApply)\n            {\n                return;\n            }");
        AssertGuardRejected(earlyEffect);

        var earlyJump = Mutate(
            coordinator,
            anchorAndGuard,
            "            draft = _activeDraft;\n"
            + "            if (draft is null)\n            {\n                goto AfterGuard;\n            }\n"
            + "            if (!draft.CanApply)\n            {\n                return;\n            }\n"
            + "        AfterGuard:;");
        AssertGuardRejected(earlyJump);

        var earlySkip = Mutate(
            coordinator,
            anchorAndGuard,
            "            if (draft.CanApply)\n            {\n                return;\n            }\n"
            + anchorAndGuard);
        AssertGuardRejected(earlySkip);

        var earlyEffectCondition = Mutate(
            coordinator,
            anchorAndGuard,
            "            if (SomeEffect())\n            {\n                return;\n            }\n"
            + anchorAndGuard);
        AssertGuardRejected(earlyEffectCondition);

        const string guardAndDialog = guard + "\n\n            dialog = _activeDialog;";
        var extraAfterGuard = Mutate(
            coordinator,
            guardAndDialog,
            guard + "\n            _ = sender;\n\n            dialog = _activeDialog;");
        AssertGuardRejected(extraAfterGuard);
    }

    [Fact]
    public void CompactRemovesCommentsAndWhitespaceOutsideStringLiterals()
    {
        var expression = SyntaxFactory.ParseExpression("!draft./* comment */CanApply");
        Assert.Equal("!draft.CanApply", SettingsContractSyntax.Compact(expression));
        var stringExpression = SyntaxFactory.ParseExpression("Method( \"a b /* c */\" )");
        Assert.Equal("Method(\"a b /* c */\")", SettingsContractSyntax.Compact(stringExpression));
        var verbatimExpression = SyntaxFactory.ParseExpression("Method( @\"a  b\" )");
        Assert.Equal("Method(@\"a  b\")", SettingsContractSyntax.Compact(verbatimExpression));
        var interpolatedExpression = SyntaxFactory.ParseExpression("Method( $\"a b {x + y} c\" )");
        Assert.Equal("Method($\"a b {x+y} c\")", SettingsContractSyntax.Compact(interpolatedExpression));
    }

    [Fact]
    public void MutationHelpersRequireUniqueAnchorsAndValidCSharp()
    {
        Assert.Equal("b", Mutate("a", "a", "b"));
        Assert.Throws<InvalidOperationException>(() => Mutate("class C {}", string.Empty, "x"));
        Assert.Throws<InvalidOperationException>(() => Mutate("class C {}", "missing", "x"));
        Assert.Throws<InvalidOperationException>(() => Mutate("a a", "a", "b"));
        var parseFailure = Record.Exception(() => AssertValidCSharp("class {"));
        Assert.NotNull(parseFailure);
        Assert.IsAssignableFrom<Xunit.Sdk.XunitException>(parseFailure);
        var missingRejection = Record.Exception(() => AssertContractRejects(static () => { }));
        Assert.NotNull(missingRejection);
        Assert.IsAssignableFrom<Xunit.Sdk.XunitException>(missingRejection);
    }

    private static void AssertSubscriptionRejected(
        string view,
        string anchor,
        string replacement)
    {
        var mutated = Mutate(view, anchor, replacement);
        AssertValidCSharp(mutated);
        AssertContractRejects(() => SettingsBindingSyntax.AssertSingleEventSubscription(
            mutated,
            "SettingsDialogView",
            "AttachWindow",
            "dialog.Closing",
            "OnClosing"));
    }

    private static void AssertConstructorInvocationRejected(
        string view,
        string anchor,
        string replacement)
    {
        var mutated = Mutate(view, anchor, replacement);
        AssertValidCSharp(mutated);
        AssertContractRejects(() => SettingsWiringSyntax.AssertConstructorInvokes(
            mutated,
            "SettingsDialogView",
            "AttachWindow",
            "dialog"));
    }

    private static void AssertConstructorCreationRejected(
        string view,
        string anchor,
        string replacement)
    {
        var mutated = Mutate(view, anchor, replacement);
        AssertValidCSharp(mutated);
        AssertContractRejects(() => SettingsWiringSyntax.AssertConstructorCreatesObject(
            mutated,
            "SettingsDialogView",
            "SettingsDialogCloseController",
            "_close",
            "dialog"));
    }

    private static void AssertGuardRejected(string coordinator)
    {
        AssertValidCSharp(coordinator);
        AssertContractRejects(() => SettingsGuardSyntax.AssertDirectGuardDominatesEffects(
            coordinator,
            "OnApplyRequested",
            "draft=_activeDraft",
            "!draft.CanApply",
            "dialog=_activeDialog",
            "_applyActive=true",
            "_workGate.TryEnter()",
            "dialog.TryBeginBusy()"));
    }

    private static string Mutate(string source, string anchor, string replacement)
    {
        if (anchor.Length == 0)
        {
            throw new InvalidOperationException("Mutation anchor must not be empty.");
        }

        var index = source.IndexOf(anchor, StringComparison.Ordinal);
        if (index < 0)
        {
            throw new InvalidOperationException("Mutation anchor not found.");
        }

        if (source.IndexOf(anchor, index + anchor.Length, StringComparison.Ordinal) >= 0)
        {
            throw new InvalidOperationException("Mutation anchor must be unique.");
        }

        return source[..index] + replacement + source[(index + anchor.Length)..];
    }

    private static void AssertValidCSharp(string source)
    {
        var errors = CSharpSyntaxTree.ParseText(source)
            .GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ToArray();
        Assert.Empty(errors);
    }

    private static void AssertContractRejects(Action assertion)
    {
        var exception = Record.Exception(assertion);
        Assert.NotNull(exception);
        Assert.IsAssignableFrom<Xunit.Sdk.XunitException>(exception);
    }
}
