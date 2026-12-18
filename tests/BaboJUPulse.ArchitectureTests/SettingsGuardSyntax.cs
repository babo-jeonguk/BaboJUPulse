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
        var guard = FindAndValidateGuardBlock(
            method,
            anchorAssignmentCompact,
            conditionCompact,
            effectCompactExpressions);
        AssertEffectsAfterGuard(method, guard, effectCompactExpressions);
    }

    private static IfStatementSyntax FindAndValidateGuardBlock(
        MethodDeclarationSyntax method,
        string anchorAssignmentCompact,
        string conditionCompact,
        string[] effectCompactExpressions)
    {
        var methodBody = Assert.IsType<BlockSyntax>(method.Body);
        var anchorBlock = FindAnchorBlock(
            method,
            anchorAssignmentCompact,
            out var anchorStatement);
        var enclosingLock = Assert.IsType<LockStatementSyntax>(anchorBlock.Parent);
        Assert.Same(methodBody, enclosingLock.Parent);
        SettingsFlowSyntax.AssertNoJumps(methodBody);
        AssertAllBeforeLockAreDeclarations(methodBody, enclosingLock);
        return ValidateGuardPlacement(
            anchorBlock,
            anchorStatement,
            conditionCompact,
            effectCompactExpressions);
    }

    private static BlockSyntax FindAnchorBlock(
        MethodDeclarationSyntax method,
        string anchorAssignmentCompact,
        out ExpressionStatementSyntax anchorStatement)
    {
        var anchor = method.DescendantNodes()
            .OfType<AssignmentExpressionSyntax>()
            .Single(assignment =>
                assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) &&
                SettingsContractSyntax.Compact(assignment) == anchorAssignmentCompact);
        anchorStatement = Assert.IsType<ExpressionStatementSyntax>(anchor.Parent);
        return Assert.IsType<BlockSyntax>(anchorStatement.Parent);
    }

    private static IfStatementSyntax ValidateGuardPlacement(
        BlockSyntax guardBlock,
        ExpressionStatementSyntax anchorStatement,
        string conditionCompact,
        string[] effectCompactExpressions)
    {
        var anchorIndex = guardBlock.Statements.IndexOf(anchorStatement);
        Assert.True(anchorIndex >= 0);
        var guard = Assert.Single(guardBlock.Statements
            .OfType<IfStatementSyntax>()
, candidate => SettingsContractSyntax.Compact(candidate.Condition) == conditionCompact);
        CloseContractSyntax.AssertIfReturnsOnly(guard, conditionCompact);
        var guardIndex = guardBlock.Statements.IndexOf(guard);
        Assert.Equal(anchorIndex + 1, guardIndex);
        var anchorAssignment = Assert.IsType<AssignmentExpressionSyntax>(
            anchorStatement.Expression);
        SettingsFlowSyntax.AssertSafeEarlyExitStatements(
            guardBlock.Statements,
            anchorIndex,
            SettingsContractSyntax.Compact(anchorAssignment.Left));
        AssertAssignmentsAfterGuard(guardBlock.Statements, guardIndex, effectCompactExpressions);
        return guard;
    }

    private static void AssertAllBeforeLockAreDeclarations(
        BlockSyntax methodBody,
        LockStatementSyntax enclosingLock)
    {
        var index = methodBody.Statements.IndexOf(enclosingLock);
        Assert.True(index >= 0);
        for (var statementIndex = 0; statementIndex < index; statementIndex++)
        {
            var declaration = Assert.IsType<LocalDeclarationStatementSyntax>(
                methodBody.Statements[statementIndex]);
            Assert.All(
                declaration.Declaration.Variables,
                variable => Assert.Null(variable.Initializer));
        }
    }

    private static void AssertAssignmentsAfterGuard(
        SyntaxList<StatementSyntax> statements,
        int guardIndex,
        string[] effectCompactExpressions)
    {
        var expectedAssignments = effectCompactExpressions
            .Where(effect => !effect.EndsWith("()", StringComparison.Ordinal))
            .ToArray();
        var actualAssignments = statements.Skip(guardIndex + 1).ToArray();
        Assert.Equal(expectedAssignments.Length, actualAssignments.Length);
        for (var index = 0; index < expectedAssignments.Length; index++)
        {
            var statement = Assert.IsType<ExpressionStatementSyntax>(actualAssignments[index]);
            var assignment = Assert.IsType<AssignmentExpressionSyntax>(statement.Expression);
            Assert.True(assignment.IsKind(SyntaxKind.SimpleAssignmentExpression));
            Assert.Equal(expectedAssignments[index], EffectCompact(assignment));
        }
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
            .Where(node => MatchesEffect(node, effectCompact))
            .ToArray();
        var effect = Assert.Single(effects);
        Assert.True(effect.SpanStart > guard.Span.End);
        Assert.DoesNotContain(
            effect.Ancestors(),
            ancestor => ancestor is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax);
    }

    private static bool MatchesEffect(SyntaxNode node, string effectCompact) =>
        node switch
        {
            InvocationExpressionSyntax invocation =>
                invocation.ArgumentList.Arguments.Count == 0 &&
                SettingsPathSyntax.NormalizeMemberPathIgnoringThis(invocation.Expression) + "()" == effectCompact,
            AssignmentExpressionSyntax assignment =>
                assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) &&
                EffectCompact(assignment) == effectCompact,
            _ => false,
        };

    private static string EffectCompact(AssignmentExpressionSyntax assignment) =>
        SettingsPathSyntax.NormalizeMemberPathIgnoringThis(assignment.Left) +
        "=" +
        SettingsContractSyntax.Compact(assignment.Right);
}
