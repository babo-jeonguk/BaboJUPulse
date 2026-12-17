using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace BaboJUPulse.ArchitectureTests;

internal static class SettingsGuardSyntax
{
    internal static void AssertInvocationNotInsideLock(
        string source,
        string methodName,
        string invocationName)
    {
        var method = SettingsContractSyntax.FindMethod(
            CSharpSyntaxTree.ParseText(source).GetRoot(),
            methodName);
        var invocation = method.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Single(candidate => SettingsContractSyntax.InvocationName(candidate) == invocationName);
        Assert.DoesNotContain(
            invocation.Ancestors().OfType<LockStatementSyntax>(),
            _ => true);
    }

    internal static void AssertDirectGuardDominatesEffects(
        string source,
        string methodName,
        string anchorAssignmentCompact,
        string conditionCompact,
        params string[] effectCompactExpressions)
    {
        var method = SettingsContractSyntax.FindMethod(
            CSharpSyntaxTree.ParseText(source).GetRoot(),
            methodName);
        var guard = FindDirectGuard(method, anchorAssignmentCompact, conditionCompact);
        AssertEffectsAfterGuard(method, guard, effectCompactExpressions);
    }

    private static IfStatementSyntax FindDirectGuard(
        MethodDeclarationSyntax method,
        string anchorAssignmentCompact,
        string conditionCompact)
    {
        var methodBody = Assert.IsType<BlockSyntax>(method.Body);
        var anchor = method.DescendantNodes()
            .OfType<AssignmentExpressionSyntax>()
            .Single(assignment =>
                assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) &&
                SettingsContractSyntax.Compact(assignment) == anchorAssignmentCompact);
        var anchorStatement = Assert.IsType<ExpressionStatementSyntax>(anchor.Parent);
        var guardBlock = Assert.IsType<BlockSyntax>(anchorStatement.Parent);
        var guard = Assert.Single(guardBlock.Statements
            .OfType<IfStatementSyntax>()
, candidate => SettingsContractSyntax.Compact(candidate.Condition) == conditionCompact);
        CloseContractSyntax.AssertIfReturnsOnly(guard, conditionCompact);
        Assert.True(guard.SpanStart > anchor.SpanStart);
        var enclosingLock = Assert.IsType<LockStatementSyntax>(guardBlock.Parent);
        Assert.Same(methodBody, enclosingLock.Parent);
        return guard;
    }

    private static void AssertEffectsAfterGuard(
        MethodDeclarationSyntax method,
        IfStatementSyntax guard,
        string[] effectCompactExpressions)
    {
        foreach (var effect in effectCompactExpressions)
        {
            AssertEffectAfterGuard(method, guard, effect);
        }
    }

    private static void AssertEffectAfterGuard(
        MethodDeclarationSyntax method,
        IfStatementSyntax guard,
        string effectCompact)
    {
        var effects = method.DescendantNodes()
            .Where(node =>
                node is AssignmentExpressionSyntax or InvocationExpressionSyntax &&
                SettingsContractSyntax.Compact(node) == effectCompact)
            .ToArray();
        Assert.NotEmpty(effects);
        Assert.All(effects, effect =>
        {
            Assert.True(effect.SpanStart > guard.Span.End);
            Assert.DoesNotContain(
                effect.Ancestors(),
                ancestor => ancestor is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax);
        });
    }
}
