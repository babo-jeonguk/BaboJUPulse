using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace BaboJUPulse.ArchitectureTests;

internal static class SettingsContractSyntax
{
    internal static string MethodBody(string source, string methodName)
    {
        var method = FindMethod(CSharpSyntaxTree.ParseText(source).GetRoot(), methodName);
        Assert.NotNull(method.Body);
        return method.Body.ToString();
    }

    internal static void AssertDeclinedPreflightGatesAllWrites(string coordinatorSource)
    {
        AssertApplyCoreReturnsPreflight(coordinatorSource);
        AssertPreflightConfirmsAndDeclines(coordinatorSource);
    }

    internal static MethodDeclarationSyntax FindMethod(SyntaxNode root, string methodName) =>
        root.DescendantNodes()
            .OfType<MethodDeclarationSyntax>()
            .Single(method => method.Identifier.ValueText == methodName);

    internal static string MethodText(string source, string methodName)
    {
        var method = FindMethod(CSharpSyntaxTree.ParseText(source).GetRoot(), methodName);
        if (method.Body is { } body)
        {
            return body.ToString();
        }

        return method.ExpressionBody?.Expression.ToString() ?? string.Empty;
    }

    internal static string? InvocationName(InvocationExpressionSyntax invocation) =>
        invocation.Expression switch
        {
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
            MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
            _ => null,
        };

    internal static string Compact(SyntaxNode? node)
    {
        if (node is null)
        {
            return string.Empty;
        }

        return string.Concat(
            node.DescendantTokens(descendIntoTrivia: false)
                .SelectMany(token => PreservesLiteralWhitespace(token)
                    ? token.Text
                    : token.Text.Where(character => !char.IsWhiteSpace(character))));
    }

    private static bool PreservesLiteralWhitespace(SyntaxToken token) =>
        token.IsKind(SyntaxKind.StringLiteralToken) ||
        token.IsKind(SyntaxKind.Utf8StringLiteralToken) ||
        token.IsKind(SyntaxKind.SingleLineRawStringLiteralToken) ||
        token.IsKind(SyntaxKind.MultiLineRawStringLiteralToken) ||
        token.IsKind(SyntaxKind.Utf8SingleLineRawStringLiteralToken) ||
        token.IsKind(SyntaxKind.Utf8MultiLineRawStringLiteralToken) ||
        token.IsKind(SyntaxKind.CharacterLiteralToken) ||
        token.IsKind(SyntaxKind.InterpolatedStringTextToken);

    private static void AssertApplyCoreReturnsPreflight(string coordinatorSource)
    {
        var applyCore = FindMethod(CSharpSyntaxTree.ParseText(coordinatorSource).GetRoot(), "ApplyCoreAsync");
        var returnCheck = FindPreflightReturnCheck(applyCore);
        AssertPreflightReturnBeforeMutations(applyCore, returnCheck);
    }

    private static IfStatementSyntax FindPreflightReturnCheck(MethodDeclarationSyntax applyCore)
    {
        var preflightInvocation = applyCore.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Single(invocation => InvocationName(invocation) == "ConfirmStartupIfReady");
        var declaration = applyCore.DescendantNodes()
            .OfType<LocalDeclarationStatementSyntax>()
            .Single(statement => statement.Declaration.Variables.Any(variable =>
                variable.Identifier.ValueText == "preflight" &&
                variable.Initializer?.Value == preflightInvocation));
        var returnCheck = applyCore.DescendantNodes()
            .OfType<IfStatementSyntax>()
            .SingleOrDefault(statement =>
                Compact(statement.Condition) == "preflightisnotnull" &&
                statement.Statement.DescendantNodesAndSelf()
                    .OfType<ReturnStatementSyntax>()
                    .Any(returnStatement =>
                        Compact(returnStatement.Expression) == "preflight"));
        Assert.NotNull(returnCheck);
        Assert.True(returnCheck.SpanStart > declaration.SpanStart);
        return returnCheck;
    }

    private static void AssertPreflightReturnBeforeMutations(
        MethodDeclarationSyntax applyCore,
        IfStatementSyntax returnCheck)
    {
        var mutations = applyCore.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Where(invocation =>
                InvocationName(invocation) is "ApplyAccountAsync" or "ApplyNotificationsAsync" ||
                Compact(invocation.Expression) == "_startupApply.ApplyAsync")
            .ToArray();
        Assert.Equal(3, mutations.Length);
        Assert.All(mutations, mutation => Assert.True(returnCheck.Span.End < mutation.SpanStart));
    }

    private static void AssertPreflightConfirmsAndDeclines(string coordinatorSource)
    {
        var root = CSharpSyntaxTree.ParseText(coordinatorSource).GetRoot();
        var preflight = FindMethod(root, "ConfirmStartupIfReady");
        var confirmIf = FindConfirmIf(preflight);
        AssertConfirmConditionNegated(confirmIf);
        AssertDeclinedReturn(confirmIf);
        AssertPreflightHasNoMutations(preflight);
        AssertOnlyOnePreflightCall(root);
    }

    private static IfStatementSyntax FindConfirmIf(MethodDeclarationSyntax preflight)
    {
        var confirmInvocation = preflight.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Single(invocation => Compact(invocation.Expression) == "_startupApply.Confirm");
        return confirmInvocation.Ancestors().OfType<IfStatementSyntax>().First();
    }

    private static void AssertConfirmConditionNegated(IfStatementSyntax confirmIf)
    {
        var condition = Assert.IsType<PrefixUnaryExpressionSyntax>(confirmIf.Condition);
        Assert.True(condition.IsKind(SyntaxKind.LogicalNotExpression));
    }

    private static void AssertDeclinedReturn(IfStatementSyntax confirmIf)
    {
        var declinedReturn = confirmIf.Statement.DescendantNodesAndSelf()
            .OfType<ReturnStatementSyntax>()
            .Single();
        var creation = Assert.IsType<ObjectCreationExpressionSyntax>(declinedReturn.Expression);
        Assert.Equal("SettingsApplyResult", creation.Type.ToString());
        Assert.NotNull(creation.ArgumentList);
        var arguments = creation.ArgumentList.Arguments;
        Assert.Contains(
            arguments,
            argument => Compact(argument.Expression) == "SettingsApplyOutcome.Declined");
    }

    private static void AssertPreflightHasNoMutations(MethodDeclarationSyntax preflight)
    {
        Assert.DoesNotContain(
            preflight.DescendantNodes().OfType<InvocationExpressionSyntax>(),
            invocation =>
                InvocationName(invocation) is "ApplyAccountAsync" or "ApplyNotificationsAsync" ||
                Compact(invocation.Expression) == "_startupApply.ApplyAsync");
    }

    private static void AssertOnlyOnePreflightCall(SyntaxNode root)
    {
        Assert.Equal(
            1,
            root.DescendantNodes()
                .OfType<InvocationExpressionSyntax>()
                .Count(invocation => InvocationName(invocation) == "ConfirmStartupIfReady"));
    }
}

internal static class PromptContractSyntax
{
    internal static void AssertStartupConfirmationUsesSharedPrompt(
        string promptSource,
        string contextSource,
        string runCoordinatorSource,
        string startupApplySource)
    {
        AssertStartupPromptSource(promptSource);
        AssertStartupPromptContext(contextSource);
        AssertStartupPromptRunCoordinator(runCoordinatorSource);
        AssertStartupPromptApplyGate(startupApplySource);
    }

    private static void AssertStartupPromptSource(string promptSource)
    {
        AssertNoRawMessageBox(promptSource);
        var confirm = SettingsContractSyntax.FindMethod(
            CSharpSyntaxTree.ParseText(promptSource).GetRoot(),
            "Confirm");
        AssertStartupPromptSignature(confirm);
        AssertStartupPromptCall(confirm);
    }

    private static void AssertStartupPromptSignature(MethodDeclarationSyntax confirm)
    {
        var parameters = confirm.ParameterList.Parameters;
        Assert.Equal(4, parameters.Count);
        Assert.Equal("PulsePromptHost", SettingsContractSyntax.Compact(parameters[0].Type));
        Assert.Equal("SettingsDialog?", SettingsContractSyntax.Compact(parameters[1].Type));
        Assert.Equal("TrayPopup", SettingsContractSyntax.Compact(parameters[2].Type));
        Assert.Equal("StartupConfirmationRequest", SettingsContractSyntax.Compact(parameters[3].Type));
    }

    private static void AssertStartupPromptCall(MethodDeclarationSyntax confirm)
    {
        var confirmBody = confirm.Body?.ToString() ?? string.Empty;
        AssertOrdered(confirmBody, "Window owner = popup;", "if (dialog is not null)");
        AssertOrdered(confirmBody, "if (dialog is not null)", "owner = dialog;");
        Assert.Contains(
            "StartupConfirmationMessages.For(request)",
            confirmBody,
            StringComparison.Ordinal);
        Assert.Contains("PulsePromptTone.Caution", confirmBody, StringComparison.Ordinal);
        var hostConfirm = confirm.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Single(invocation =>
                SettingsContractSyntax.Compact(invocation.Expression) == "promptHost.Confirm");
        var arguments = hostConfirm.ArgumentList.Arguments;
        Assert.Equal(4, arguments.Count);
        Assert.Equal("owner", SettingsContractSyntax.Compact(arguments[0].Expression));
        Assert.Contains(
            "StartupConfirmationMessages.For(request)",
            SettingsContractSyntax.Compact(arguments[1].Expression),
            StringComparison.Ordinal);
        Assert.Equal("\"Yes\"", SettingsContractSyntax.Compact(arguments[2].Expression));
        Assert.Equal("\"No\"", SettingsContractSyntax.Compact(arguments[3].Expression));
    }

    private static void AssertStartupPromptContext(string contextSource)
    {
        AssertNoRawMessageBox(contextSource);
        var contextRoot = CSharpSyntaxTree.ParseText(contextSource).GetRoot();
        var contextConfirm = SettingsContractSyntax.FindMethod(
            contextRoot,
            "ConfirmStartupChange");
        var contextInvocation = contextConfirm.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Single(invocation =>
                SettingsContractSyntax.Compact(invocation.Expression) == "StartupConfirmationPrompt.Confirm");
        var contextArguments = contextInvocation.ArgumentList.Arguments;
        Assert.Equal(4, contextArguments.Count);
        Assert.Equal("PromptHost", SettingsContractSyntax.Compact(contextArguments[0].Expression));
        Assert.Equal("dialog", SettingsContractSyntax.Compact(contextArguments[1].Expression));
        Assert.Equal("popup", SettingsContractSyntax.Compact(contextArguments[2].Expression));
        Assert.Equal("request", SettingsContractSyntax.Compact(contextArguments[3].Expression));
    }

    private static void AssertStartupPromptRunCoordinator(string runCoordinatorSource)
    {
        AssertNoRawMessageBox(runCoordinatorSource);
        var runConfirm = SettingsContractSyntax.FindMethod(
            CSharpSyntaxTree.ParseText(runCoordinatorSource).GetRoot(),
            "ConfirmStartupChange");
        var runBody = runConfirm.Body?.ToString() ?? string.Empty;
        AssertOrdered(
            runBody,
            "var confirmed = _context.ConfirmStartupChange(dialog, _popup, request);",
            "return confirmed && !_workGate.IsStopping;");
    }

    private static void AssertStartupPromptApplyGate(string startupApplySource)
    {
        var applyConfirm = SettingsContractSyntax.FindMethod(
            CSharpSyntaxTree.ParseText(startupApplySource).GetRoot(),
            "Confirm");
        var applyBody = applyConfirm.Body?.ToString() ?? string.Empty;
        AssertOrdered(
            applyBody,
            "if (plan?.ConfirmationRequest is not { } confirmationRequest)",
            "return _confirm(confirmationRequest);");
    }

    private static void AssertNoRawMessageBox(string source) =>
        Assert.DoesNotContain("MessageBox", source, StringComparison.Ordinal);

    private static void AssertOrdered(string scope, string first, string second)
    {
        var firstIndex = scope.IndexOf(first, StringComparison.Ordinal);
        var secondIndex = scope.IndexOf(second, StringComparison.Ordinal);
        Assert.True(firstIndex >= 0, $"Expected source to contain '{first}'.");
        Assert.True(secondIndex > firstIndex, $"Expected '{second}' to follow '{first}'.");
    }
}

internal static class ActionDispatchContractSyntax
{
    internal static void AssertActionDispatchAndEnabledFocus(string interactionSource)
    {
        var root = CSharpSyntaxTree.ParseText(interactionSource).GetRoot();
        AssertMoveDispatch(root, "up", "MoveUpButton");
        AssertMoveDispatch(root, "down", "MoveDownButton");
        AssertFocusBinding(root, "FocusInitialControl", "up");
        AssertFocusBinding(root, "FocusInitialControl", "down");
        AssertFocusBinding(root, "FocusAccountControl", "primary");
        AssertFocusBinding(root, "FocusAccountControl", "secondary");

        var initialFocus = SettingsContractSyntax.FindMethod(root, "FocusInitialControl");
        var upIf = FocusIf(initialFocus, "up");
        var downIf = FocusIf(initialFocus, "down");
        var rowFocus = initialFocus.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Single(invocation =>
                SettingsContractSyntax.Compact(invocation.Expression) == "row.Focus");
        Assert.True(upIf.SpanStart < downIf.SpanStart);
        Assert.True(downIf.Span.End < rowFocus.SpanStart);
    }

    private static void AssertMoveDispatch(
        SyntaxNode root,
        string action,
        string expectedButtonName)
    {
        var method = SettingsContractSyntax.FindMethod(root, "OnListClick");
        var invocation = method.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Single(node =>
                SettingsContractSyntax.InvocationName(node) == "MoveFromButton" &&
                node.ArgumentList.Arguments.Count == 2 &&
                node.ArgumentList.Arguments[1].Expression is LiteralExpressionSyntax literal &&
                literal.Token.ValueText == action);
        var branch = invocation.Ancestors().OfType<IfStatementSyntax>().First();
        var buttonLiteral = branch.Condition.DescendantNodes()
            .OfType<LiteralExpressionSyntax>()
            .Single(literal => literal.Token.ValueText is "MoveUpButton" or "MoveDownButton");
        Assert.Equal(expectedButtonName, buttonLiteral.Token.ValueText);
    }

    private static void AssertFocusBinding(
        SyntaxNode root,
        string methodName,
        string receiver)
    {
        var method = SettingsContractSyntax.FindMethod(root, methodName);
        var focusInvocation = method.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Single(invocation =>
                SettingsContractSyntax.Compact(invocation.Expression) == $"{receiver}.Focus");
        var branch = focusInvocation.Ancestors().OfType<IfStatementSyntax>().First();
        Assert.True(ContainsIdentifier(branch.Condition, receiver));
        Assert.True(ContainsIdentifier(branch.Condition, "IsEnabled"));
        Assert.Contains(
            branch.Condition.DescendantNodes().OfType<LiteralExpressionSyntax>(),
            literal => literal.Token.ValueText == "true");
    }

    private static IfStatementSyntax FocusIf(SyntaxNode method, string receiver)
    {
        var invocation = method.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Single(node =>
                SettingsContractSyntax.Compact(node.Expression) == $"{receiver}.Focus");
        return invocation.Ancestors().OfType<IfStatementSyntax>().First();
    }

    private static bool ContainsIdentifier(SyntaxNode node, string name) =>
        node.DescendantNodesAndSelf()
            .OfType<IdentifierNameSyntax>()
            .Any(identifier => identifier.Identifier.ValueText == name);
}

internal static class SwitchMotionContractSyntax
{
    internal static void AssertMotionGateControlsBaseCall(string source)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var method = SettingsContractSyntax.FindMethod(root, "GoToStateCore");
        var baseCall = FindBaseGoToStateCall(method);
        Assert.Equal(6, baseCall.ArgumentList.Arguments.Count);
        var gateExpression = ResolveGateExpression(method, baseCall.ArgumentList.Arguments[5].Expression);
        AssertGateTerms(gateExpression);
        AssertReturnsBaseCall(baseCall);
    }

    private static InvocationExpressionSyntax FindBaseGoToStateCall(MethodDeclarationSyntax method) =>
        method.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Single(invocation =>
                invocation.Expression is MemberAccessExpressionSyntax member &&
                member.Expression is BaseExpressionSyntax &&
                member.Name.Identifier.ValueText == "GoToStateCore");

    private static void AssertGateTerms(ExpressionSyntax gateExpression)
    {
        var terms = FlattenAndTerms(gateExpression)
            .Select(SettingsContractSyntax.Compact)
            .ToArray();
        Assert.Equal(6, terms.Length);
        Assert.Equal(6, terms.Distinct(StringComparer.Ordinal).Count());
        foreach (var expected in new[]
                 {
                     "useTransitions",
                     "control.IsLoaded",
                     "control.IsVisible",
                     "stateGroupsRoot.IsLoaded",
                     "stateGroupsRoot.IsVisible",
                     "SystemParameters.ClientAreaAnimation",
                 })
        {
            Assert.Contains(expected, terms);
        }
    }

    private static void AssertReturnsBaseCall(InvocationExpressionSyntax baseCall)
    {
        var returnStatement = baseCall.Ancestors().OfType<ReturnStatementSyntax>().FirstOrDefault();
        Assert.NotNull(returnStatement);
        var returnedExpression = returnStatement.Expression;
        Assert.NotNull(returnedExpression);
        var returned = UnwrapParentheses(returnedExpression);
        Assert.Equal(baseCall.Span, returned.Span);
        Assert.Equal(baseCall.ToString(), returned.ToString());
    }

    private static ExpressionSyntax ResolveGateExpression(
        MethodDeclarationSyntax method,
        ExpressionSyntax expression)
    {
        if (expression is not IdentifierNameSyntax identifier)
        {
            return expression;
        }

        var declaration = method.DescendantNodes()
            .OfType<LocalDeclarationStatementSyntax>()
            .Single(statement => statement.Declaration.Variables.Any(variable =>
                variable.Identifier.ValueText == identifier.Identifier.ValueText));
        var variable = declaration.Declaration.Variables.Single(candidate =>
            candidate.Identifier.ValueText == identifier.Identifier.ValueText);
        Assert.NotNull(variable.Initializer);
        return variable.Initializer.Value;
    }

    private static List<ExpressionSyntax> FlattenAndTerms(ExpressionSyntax expression)
    {
        var unwrapped = UnwrapParentheses(expression);
        if (unwrapped is not BinaryExpressionSyntax binary ||
            !binary.IsKind(SyntaxKind.LogicalAndExpression))
        {
            return [unwrapped];
        }

        var terms = FlattenAndTerms(binary.Left);
        terms.AddRange(FlattenAndTerms(binary.Right));
        return terms;
    }

    private static ExpressionSyntax UnwrapParentheses(ExpressionSyntax expression)
    {
        while (expression is ParenthesizedExpressionSyntax parenthesized)
        {
            expression = parenthesized.Expression;
        }

        return expression;
    }
}
