using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace BaboJUPulse.ArchitectureTests;

internal static class SettingsFlowSyntax
{
    internal static void AssertNoSkippingControlFlowBefore(
        BlockSyntax body,
        StatementSyntax target)
    {
        var index = body.Statements.IndexOf(target);
        Assert.True(index >= 0);
        for (var statementIndex = 0; statementIndex < index; statementIndex++)
        {
            var nodes = EnclosingFlowNodes(body.Statements[statementIndex]).ToArray();
            Assert.DoesNotContain(nodes.OfType<ReturnStatementSyntax>(), _ => true);
            Assert.DoesNotContain(nodes.OfType<ThrowStatementSyntax>(), _ => true);
            Assert.DoesNotContain(nodes.OfType<GotoStatementSyntax>(), _ => true);
            Assert.DoesNotContain(nodes.OfType<YieldStatementSyntax>(), _ => true);
            Assert.DoesNotContain(nodes.OfType<BreakStatementSyntax>(), _ => true);
            Assert.DoesNotContain(nodes.OfType<ContinueStatementSyntax>(), _ => true);
            Assert.DoesNotContain(
                nodes.OfType<StatementSyntax>(),
                IsBranchingStatement);
        }
    }

    private static IEnumerable<SyntaxNode> EnclosingFlowNodes(SyntaxNode node)
    {
        yield return node;
        if (node is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax)
        {
            yield break;
        }

        foreach (var child in node.ChildNodes())
        {
            foreach (var descendant in EnclosingFlowNodes(child))
            {
                yield return descendant;
            }
        }
    }

    private static bool IsBranchingStatement(StatementSyntax statement) =>
        statement is IfStatementSyntax or
            SwitchStatementSyntax or
            ForStatementSyntax or
            ForEachStatementSyntax or
            WhileStatementSyntax or
            DoStatementSyntax or
            TryStatementSyntax;

    internal static void AssertNoJumps(SyntaxNode method)
    {
        Assert.DoesNotContain(
            method.DescendantNodes(),
            node => node is GotoStatementSyntax or LabeledStatementSyntax);
    }

    internal static void AssertSafeEarlyExitStatements(
        SyntaxList<StatementSyntax> statements,
        int anchorIndex,
        string protectedTarget)
    {
        for (var statementIndex = 0; statementIndex < anchorIndex; statementIndex++)
        {
            var ifStatement = Assert.IsType<IfStatementSyntax>(statements[statementIndex]);
            Assert.Null(ifStatement.Else);
            AssertSafeEarlyExitCondition(ifStatement.Condition, protectedTarget);
            var body = Assert.IsType<BlockSyntax>(ifStatement.Statement);
            var returnStatement = Assert.IsType<ReturnStatementSyntax>(Assert.Single(body.Statements));
            Assert.Null(returnStatement.Expression);
        }
    }

    private static void AssertSafeEarlyExitCondition(
        ExpressionSyntax condition,
        string protectedTarget)
    {
        var nodes = condition.DescendantNodesAndSelf().ToArray();
        Assert.DoesNotContain(nodes.OfType<AssignmentExpressionSyntax>(), _ => true);
        Assert.DoesNotContain(
            nodes.OfType<IdentifierNameSyntax>(),
            identifier => identifier.Identifier.ValueText == protectedTarget);
        Assert.DoesNotContain(
            nodes.OfType<MemberAccessExpressionSyntax>(),
            member => member.Name.Identifier.ValueText == "CanApply");
        Assert.All(
            nodes.OfType<InvocationExpressionSyntax>(),
            invocation => Assert.Equal(
                "ReferenceEquals",
                SettingsContractSyntax.InvocationName(invocation)));
    }
}
