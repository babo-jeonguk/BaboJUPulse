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
}
