using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace BaboJUPulse.ArchitectureTests;

internal static class CloseContractSyntax
{
    internal static IfStatementSyntax AssertIfReturnsOnly(
        string source,
        string methodName,
        string conditionCompact)
    {
        var method = SettingsContractSyntax.FindMethod(
            CSharpSyntaxTree.ParseText(source).GetRoot(),
            methodName);
        var statements = method.DescendantNodes()
            .OfType<IfStatementSyntax>()
            .Where(candidate => SettingsContractSyntax.Compact(candidate.Condition) == conditionCompact)
            .ToArray();
        var match = Assert.Single(statements);
        AssertIfReturnsOnly(match, conditionCompact);
        return match;
    }

    internal static void AssertIfReturnsOnly(IfStatementSyntax ifStatement, string conditionCompact)
    {
        Assert.Equal(conditionCompact, SettingsContractSyntax.Compact(ifStatement.Condition));
        Assert.Null(ifStatement.Else);
        var statements = ifStatement.Statement is BlockSyntax block
            ? block.Statements.ToArray()
            : [ifStatement.Statement];
        var returnStatement = Assert.IsType<ReturnStatementSyntax>(Assert.Single(statements));
        Assert.Null(returnStatement.Expression);
        Assert.DoesNotContain(
            ifStatement.Statement.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>(),
            _ => true);
    }

    internal static void AssertDiscardDialogConsentFlow(string source)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        AssertDiscardAssignments(root);
        AssertEscapeDeclinesPrompt(root);
    }

    private static void AssertDiscardAssignments(SyntaxNode root)
    {
        var assignments = root.DescendantNodes()
            .OfType<AssignmentExpressionSyntax>()
            .Where(assignment => IsDialogResultTarget(assignment.Left))
            .ToArray();
        var trueAssignments = assignments
            .Where(assignment => TryGetBooleanLiteral(assignment.Right, out var value) && value)
            .ToArray();
        var falseAssignments = assignments
            .Where(assignment => TryGetBooleanLiteral(assignment.Right, out var value) && !value)
            .ToArray();
        var trueAssignment = Assert.Single(trueAssignments);
        var falseAssignment = Assert.Single(falseAssignments);
        Assert.Equal(2, assignments.Length);
        Assert.True(trueAssignment.IsKind(SyntaxKind.SimpleAssignmentExpression));
        Assert.True(falseAssignment.IsKind(SyntaxKind.SimpleAssignmentExpression));
        Assert.DoesNotContain(
            root.DescendantNodes().OfType<IdentifierNameSyntax>(),
            identifier => identifier.Identifier.ValueText == "OnDiscardClick");

        var discard = SettingsContractSyntax.FindMethod(root, "OnDiscardClick");
        var decline = SettingsContractSyntax.FindMethod(root, "Decline");
        var keepEditing = SettingsContractSyntax.FindMethod(root, "OnKeepEditingClick");
        Assert.Equal(discard, trueAssignment.Ancestors().OfType<MethodDeclarationSyntax>().First());
        Assert.Equal(decline, falseAssignment.Ancestors().OfType<MethodDeclarationSyntax>().First());

        var discardExpression = AssertSingleExpression(discard);
        Assert.Equal("DialogResult=true", SettingsContractSyntax.Compact(discardExpression));
        var declineExpression = AssertSingleExpression(decline);
        Assert.Equal("DialogResult=false", SettingsContractSyntax.Compact(declineExpression));
        var keepExpression = Assert.IsType<InvocationExpressionSyntax>(AssertSingleExpression(keepEditing));
        Assert.Equal("Decline", SettingsContractSyntax.Compact(keepExpression.Expression));
        Assert.Empty(keepExpression.ArgumentList.Arguments);
    }

    private static void AssertEscapeDeclinesPrompt(SyntaxNode root)
    {
        var method = SettingsContractSyntax.FindMethod(root, "OnPreviewKeyDown");
        var body = Assert.IsType<BlockSyntax>(method.Body);
        var statements = body.Statements;
        Assert.Equal(4, statements.Count);
        AssertIfReturnsOnly(
            Assert.IsType<IfStatementSyntax>(statements[0]),
            "e.Key!=Key.Escape");
        AssertHandledAssignment(Assert.IsType<ExpressionStatementSyntax>(statements[1]));
        AssertIfReturnsOnly(
            Assert.IsType<IfStatementSyntax>(statements[2]),
            "e.IsRepeat");
        var declineStatement = Assert.IsType<ExpressionStatementSyntax>(statements[3]);
        var declineInvocation = Assert.IsType<InvocationExpressionSyntax>(declineStatement.Expression);
        Assert.Equal("Decline", SettingsContractSyntax.Compact(declineInvocation.Expression));
        Assert.Empty(declineInvocation.ArgumentList.Arguments);
    }

    internal static void AssertSettingsWindowEscFlow(string source)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var method = SettingsContractSyntax.FindMethod(root, "OnWindowPreviewKeyDown");
        var body = Assert.IsType<BlockSyntax>(method.Body);
        Assert.True(body.Statements.Count >= 2);
        AssertIfReturnsOnly(Assert.IsType<IfStatementSyntax>(body.Statements[0]), "e.Handled");

        var escapeIf = Assert.IsType<IfStatementSyntax>(body.Statements[1]);
        Assert.Equal("e.Key==Key.Escape", SettingsContractSyntax.Compact(escapeIf.Condition));
        Assert.Null(escapeIf.Else);
        AssertEscapeBody(method, Assert.IsType<BlockSyntax>(escapeIf.Statement));
    }

    private static void AssertEscapeBody(MethodDeclarationSyntax method, BlockSyntax escapeBody)
    {
        var statements = escapeBody.Statements;
        Assert.Equal(6, statements.Count);
        AssertHandledAssignment(Assert.IsType<ExpressionStatementSyntax>(statements[0]));
        AssertNoFalseHandledAssignment(method);
        AssertIfReturnsOnly(
            Assert.IsType<IfStatementSyntax>(statements[1]),
            "_thresholds.CancelActivePointerGesture()");
        AssertIfReturnsOnly(
            Assert.IsType<IfStatementSyntax>(statements[2]),
            "_account.CancelActiveGesture()");
        AssertIfReturnsOnly(
            Assert.IsType<IfStatementSyntax>(statements[3]),
            "e.IsRepeat");
        AssertCloseStatement(statements[4]);
        AssertVoidReturn(statements[5]);
    }

    private static void AssertNoFalseHandledAssignment(SyntaxNode method)
    {
        Assert.DoesNotContain(
            method.DescendantNodes().OfType<AssignmentExpressionSyntax>(),
            assignment =>
                SettingsContractSyntax.Compact(assignment.Left) == "e.Handled" &&
                TryGetBooleanLiteral(assignment.Right, out var value) &&
                !value);
    }

    private static void AssertCloseStatement(StatementSyntax statement)
    {
        var expressionStatement = Assert.IsType<ExpressionStatementSyntax>(statement);
        var invocation = Assert.IsType<InvocationExpressionSyntax>(expressionStatement.Expression);
        Assert.Equal("_dialog.Close", SettingsContractSyntax.Compact(invocation.Expression));
        Assert.Empty(invocation.ArgumentList.Arguments);
    }

    private static void AssertVoidReturn(StatementSyntax statement)
    {
        var returnStatement = Assert.IsType<ReturnStatementSyntax>(statement);
        Assert.Null(returnStatement.Expression);
    }

    private static void AssertHandledAssignment(ExpressionStatementSyntax statement)
    {
        var handled = Assert.IsType<AssignmentExpressionSyntax>(statement.Expression);
        Assert.True(handled.IsKind(SyntaxKind.SimpleAssignmentExpression));
        Assert.Equal("e.Handled", SettingsContractSyntax.Compact(handled.Left));
        Assert.True(TryGetBooleanLiteral(handled.Right, out var handledValue) && handledValue);
    }

    private static ExpressionSyntax AssertSingleExpression(MethodDeclarationSyntax method)
    {
        if (method.ExpressionBody is { } expressionBody)
        {
            return expressionBody.Expression;
        }

        var body = Assert.IsType<BlockSyntax>(method.Body);
        var statement = Assert.IsType<ExpressionStatementSyntax>(Assert.Single(body.Statements));
        return statement.Expression;
    }

    private static bool IsDialogResultTarget(ExpressionSyntax expression) =>
        expression switch
        {
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText == "DialogResult",
            MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText == "DialogResult",
            _ => false,
        };

    private static bool TryGetBooleanLiteral(ExpressionSyntax expression, out bool value)
    {
        while (expression is ParenthesizedExpressionSyntax parenthesized)
        {
            expression = parenthesized.Expression;
        }

        switch (expression)
        {
            case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.TrueLiteralExpression):
                value = true;
                return true;
            case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.FalseLiteralExpression):
                value = false;
                return true;
            default:
                value = false;
                return false;
        }
    }
}
