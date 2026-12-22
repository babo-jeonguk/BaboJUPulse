using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace BaboJUPulse.ArchitectureTests;

internal static class PulsePromptContractSyntax
{
    internal static void AssertOnlyAffirmativeClickSetsTrueDecision(string source)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var assignments = root.DescendantNodes()
            .OfType<AssignmentExpressionSyntax>()
            .Where(assignment => SettingsContractSyntax.Compact(assignment.Left) == "DialogResult")
            .ToArray();
        var trueAssignment = Assert.Single(assignments, assignment =>
            TryBooleanLiteral(assignment.Right, out var value) && value);
        Assert.Single(assignments, assignment =>
            TryBooleanLiteral(assignment.Right, out var value) && !value);
        Assert.Equal(
            "OnConfirmClick",
            trueAssignment.Ancestors().OfType<MethodDeclarationSyntax>().First().Identifier.ValueText);
    }

    internal static void AssertNoLockContainsInvocation(string source, params string[] invocationNames)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var lockStatements = root.DescendantNodes().OfType<LockStatementSyntax>().ToArray();
        Assert.NotEmpty(lockStatements);
        foreach (var lockStatement in lockStatements)
        {
            Assert.DoesNotContain(
                lockStatement.DescendantNodes().OfType<InvocationExpressionSyntax>(),
                invocation =>
                {
                    var name = SettingsContractSyntax.InvocationName(invocation);
                    return name is not null && invocationNames.Contains(name, StringComparer.Ordinal);
                });
        }
    }

    internal static void AssertShowDialogRunsOutsideLocks(string source)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var showDialogs = root.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Where(invocation => SettingsContractSyntax.InvocationName(invocation) == "ShowDialog")
            .ToArray();
        Assert.NotEmpty(showDialogs);
        Assert.All(
            showDialogs,
            showDialog => Assert.DoesNotContain(
                showDialog.Ancestors(),
                ancestor => ancestor is LockStatementSyntax));
    }

    internal static string GetShowPromptFinally(string source)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var method = SettingsContractSyntax.FindMethod(root, "ShowPrompt");
        return Assert.Single(method.DescendantNodes().OfType<FinallyClauseSyntax>()).ToString();
    }

    private static bool TryBooleanLiteral(ExpressionSyntax expression, out bool value)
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
