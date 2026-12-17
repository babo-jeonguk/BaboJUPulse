using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace BaboJUPulse.ArchitectureTests;

internal static class SettingsWiringSyntax
{
    internal static void AssertConstructorInvokes(
        string source,
        string typeName,
        string invocationPathCompact,
        string expectedFirstArgument)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var type = SettingsBindingSyntax.FindType(root, typeName);
        var body = SettingsBindingSyntax.FindMemberBody(type, typeName, typeName);
        var invocations = root.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Where(invocation =>
                SettingsPathSyntax.NormalizeMemberPath(invocation.Expression) == invocationPathCompact)
            .ToArray();
        var invocation = Assert.Single(invocations);
        SettingsBindingSyntax.AssertDirectMemberStatement(invocation, body);
        AssertInvocationTarget(type, body, invocation, invocationPathCompact);
        AssertFirstArgument(invocation.ArgumentList, expectedFirstArgument);
        AssertParameterIdentity(type, typeName, expectedFirstArgument);
    }

    private static void AssertInvocationTarget(
        TypeDeclarationSyntax type,
        BlockSyntax body,
        InvocationExpressionSyntax invocation,
        string invocationPathCompact)
    {
        if (invocationPathCompact.Contains('.', StringComparison.Ordinal))
        {
            return;
        }

        var statement = Assert.IsType<ExpressionStatementSyntax>(invocation.Parent);
        SettingsPathSyntax.AssertMethodResolvesToTypeMember(
            type,
            body,
            statement,
            invocationPathCompact);
    }

    internal static void AssertConstructorCreatesObject(
        string source,
        string typeName,
        string createdType,
        string expectedTarget,
        string expectedFirstArgument)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var type = SettingsBindingSyntax.FindType(root, typeName);
        var body = SettingsBindingSyntax.FindMemberBody(type, typeName, typeName);
        var creation = Assert.Single(root.DescendantNodes()
            .OfType<ObjectCreationExpressionSyntax>(),
            candidate =>
                SettingsPathSyntax.NormalizeMemberPath(candidate.Type) == createdType);
        AssertDirectCreation(creation, body, expectedTarget);
        var arguments = Assert.IsType<ArgumentListSyntax>(creation.ArgumentList);
        AssertFirstArgument(arguments, expectedFirstArgument);
        AssertParameterIdentity(type, typeName, expectedFirstArgument);
    }

    private static void AssertDirectCreation(
        ObjectCreationExpressionSyntax creation,
        BlockSyntax body,
        string expectedTarget)
    {
        var assignment = Assert.IsType<AssignmentExpressionSyntax>(creation.Parent);
        Assert.True(assignment.IsKind(SyntaxKind.SimpleAssignmentExpression));
        Assert.Equal(expectedTarget, SettingsPathSyntax.NormalizeMemberPath(assignment.Left));
        Assert.Same(creation, assignment.Right);
        SettingsBindingSyntax.AssertDirectMemberStatement(assignment, body);
    }

    private static void AssertFirstArgument(ArgumentListSyntax arguments, string expected)
    {
        Assert.NotEmpty(arguments.Arguments);
        var first = arguments.Arguments[0];
        Assert.Null(first.NameColon);
        Assert.True(SettingsPathSyntax.TryGetBareIdentifier(first.Expression, out var identifier));
        Assert.Equal(expected, identifier);
    }

    private static void AssertParameterIdentity(
        TypeDeclarationSyntax type,
        string memberName,
        string parameterName)
    {
        var parameter = Assert.Single(SettingsBindingSyntax.FindParameters(type, memberName),
            candidate => candidate.Identifier.ValueText == parameterName);
        Assert.Equal("SettingsDialog", SettingsContractSyntax.Compact(parameter.Type));
    }
}
