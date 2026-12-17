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
                SettingsBindingSyntax.NormalizeMemberPath(invocation.Expression) == invocationPathCompact)
            .ToArray();
        var invocation = Assert.Single(invocations);
        SettingsBindingSyntax.AssertDirectMemberStatement(invocation, body);
        AssertFirstArgument(invocation.ArgumentList, expectedFirstArgument);
        AssertParameterIdentity(type, typeName, expectedFirstArgument);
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
            .OfType<ObjectCreationExpressionSyntax>()
, candidate =>
                SettingsBindingSyntax.NormalizeMemberPath(candidate.Type) == createdType);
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
        var statement = Assert.IsType<ExpressionStatementSyntax>(
            creation.Ancestors().OfType<ExpressionStatementSyntax>().First());
        Assert.Same(body, statement.Parent);
        var assignment = Assert.IsType<AssignmentExpressionSyntax>(statement.Expression);
        Assert.True(assignment.IsKind(SyntaxKind.SimpleAssignmentExpression));
        Assert.Equal(expectedTarget, SettingsBindingSyntax.NormalizeMemberPath(assignment.Left));
        Assert.Same(creation, assignment.Right);
    }

    private static void AssertFirstArgument(ArgumentListSyntax arguments, string expected)
    {
        Assert.NotEmpty(arguments.Arguments);
        var first = arguments.Arguments[0];
        Assert.Null(first.NameColon);
        Assert.Equal(expected, SettingsBindingSyntax.NormalizeMemberPath(first.Expression));
    }

    private static void AssertParameterIdentity(
        TypeDeclarationSyntax type,
        string memberName,
        string parameterName)
    {
        var parameter = Assert.Single(SettingsBindingSyntax.FindParameters(type, memberName)
, candidate => candidate.Identifier.ValueText == parameterName);
        Assert.Equal("SettingsDialog", SettingsContractSyntax.Compact(parameter.Type));
    }
}
