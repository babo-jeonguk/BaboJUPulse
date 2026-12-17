using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace BaboJUPulse.ArchitectureTests;

internal static class SettingsBindingSyntax
{
    internal static void AssertSingleEventSubscription(
        string source,
        string typeName,
        string memberName,
        string eventPathCompact,
        string handlerPathCompact,
        int expectedHandlerTotal = 1)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var type = FindType(root, typeName);
        var body = FindMemberBody(type, typeName, memberName);
        var exactAdds = root.DescendantNodes()
            .OfType<AssignmentExpressionSyntax>()
            .Where(assignment =>
                assignment.IsKind(SyntaxKind.AddAssignmentExpression) &&
                SettingsPathSyntax.NormalizeMemberPath(assignment.Left) == eventPathCompact &&
                SettingsPathSyntax.NormalizeMemberPath(assignment.Right) == handlerPathCompact)
            .ToArray();
        var assignment = Assert.Single(exactAdds);
        AssertDirectMemberStatement(assignment, body);
        var assignmentStatement = Assert.IsType<ExpressionStatementSyntax>(assignment.Parent);
        AssertBareParameterReceiver(assignment.Left, eventPathCompact);

        var eventAdds = root.DescendantNodes()
            .OfType<AssignmentExpressionSyntax>()
            .Where(candidate =>
                candidate.IsKind(SyntaxKind.AddAssignmentExpression) &&
                SettingsPathSyntax.NormalizeMemberPath(candidate.Left) == eventPathCompact)
            .ToArray();
        Assert.Single(eventAdds);

        var handlerAdds = root.DescendantNodes()
            .OfType<AssignmentExpressionSyntax>()
            .Where(candidate =>
                candidate.IsKind(SyntaxKind.AddAssignmentExpression) &&
                SettingsPathSyntax.NormalizeMemberPath(candidate.Right) == handlerPathCompact)
            .ToArray();
        Assert.Equal(expectedHandlerTotal, handlerAdds.Length);

        var unsubscribes = root.DescendantNodes()
            .OfType<AssignmentExpressionSyntax>()
            .Where(candidate =>
                candidate.IsKind(SyntaxKind.SubtractAssignmentExpression) &&
                SettingsPathSyntax.NormalizeMemberPath(candidate.Right) == handlerPathCompact)
            .ToArray();
        Assert.Empty(unsubscribes);

        AssertReceiverIdentity(type, memberName, eventPathCompact);
        AssertHandlerIdentity(
            type,
            body,
            assignmentStatement,
            handlerPathCompact);
    }

    internal static TypeDeclarationSyntax FindType(SyntaxNode root, string typeName) =>
        Assert.Single(root.DescendantNodes()
            .OfType<TypeDeclarationSyntax>()
, type => type.Identifier.ValueText == typeName);

    internal static BlockSyntax FindMemberBody(
        TypeDeclarationSyntax type,
        string typeName,
        string memberName)
    {
        if (string.Equals(memberName, typeName, StringComparison.Ordinal))
        {
            var constructor = Assert.Single(type.Members
                .OfType<ConstructorDeclarationSyntax>()
, candidate => candidate.Identifier.ValueText == typeName);
            return Assert.IsType<BlockSyntax>(constructor.Body);
        }

        var method = Assert.Single(type.Members
            .OfType<MethodDeclarationSyntax>()
, candidate => candidate.Identifier.ValueText == memberName);
        return Assert.IsType<BlockSyntax>(method.Body);
    }

    internal static SeparatedSyntaxList<ParameterSyntax> FindParameters(
        TypeDeclarationSyntax type,
        string memberName)
    {
        if (string.Equals(memberName, type.Identifier.ValueText, StringComparison.Ordinal))
        {
            var constructor = Assert.Single(type.Members
                .OfType<ConstructorDeclarationSyntax>()
, candidate => candidate.Identifier.ValueText == memberName);
            return constructor.ParameterList.Parameters;
        }

        var method = Assert.Single(type.Members
            .OfType<MethodDeclarationSyntax>()
, candidate => candidate.Identifier.ValueText == memberName);
        return method.ParameterList.Parameters;
    }

    internal static void AssertDirectMemberStatement(SyntaxNode node, BlockSyntax body)
    {
        var statement = Assert.IsType<ExpressionStatementSyntax>(node.Parent);
        Assert.Same(body, statement.Parent);
        Assert.DoesNotContain(
            node.Ancestors(),
            ancestor => ancestor is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax);
        SettingsFlowSyntax.AssertNoSkippingControlFlowBefore(body, statement);
    }

    private static void AssertBareParameterReceiver(SyntaxNode node, string eventPathCompact)
    {
        var dot = eventPathCompact.IndexOf('.', StringComparison.Ordinal);
        if (dot < 0)
        {
            return;
        }

        var receiver = eventPathCompact[..dot];
        if (string.Equals(receiver, "this", StringComparison.Ordinal) ||
            node is not ExpressionSyntax expression)
        {
            return;
        }

        while (expression is MemberAccessExpressionSyntax member)
        {
            expression = member.Expression;
        }

        Assert.True(SettingsPathSyntax.TryGetBareIdentifier(expression, out var identifier));
        Assert.Equal(receiver, identifier);
    }

    private static void AssertReceiverIdentity(
        TypeDeclarationSyntax type,
        string memberName,
        string eventPathCompact)
    {
        var dot = eventPathCompact.IndexOf('.', StringComparison.Ordinal);
        if (dot < 0)
        {
            return;
        }

        var receiver = eventPathCompact[..dot];
        if (string.Equals(receiver, "this", StringComparison.Ordinal))
        {
            return;
        }

        var parameter = Assert.Single(FindParameters(type, memberName)
, candidate => candidate.Identifier.ValueText == receiver);
        Assert.Equal("SettingsDialog", SettingsContractSyntax.Compact(parameter.Type));
    }

    private static void AssertHandlerIdentity(
        TypeDeclarationSyntax type,
        BlockSyntax body,
        ExpressionStatementSyntax targetStatement,
        string handlerPathCompact)
    {
        var dot = handlerPathCompact.IndexOf('.', StringComparison.Ordinal);
        if (dot < 0)
        {
            SettingsPathSyntax.AssertMethodResolvesToTypeMember(
                type,
                body,
                targetStatement,
                handlerPathCompact);
            return;
        }

        AssertDottedHandlerIdentity(
            type,
            body,
            handlerPathCompact[..dot],
            handlerPathCompact[(dot + 1)..]);
    }

    private static void AssertDottedHandlerIdentity(
        TypeDeclarationSyntax type,
        BlockSyntax body,
        string receiver,
        string methodName)
    {
        var local = Assert.Single(body.DescendantNodes()
            .OfType<VariableDeclaratorSyntax>()
, variable => variable.Identifier.ValueText == receiver);
        var creation = Assert.IsType<ObjectCreationExpressionSyntax>(local.Initializer?.Value);
        var nestedType = Assert.Single(type.Members
            .OfType<TypeDeclarationSyntax>()
, candidate =>
                candidate.Identifier.ValueText ==
                SettingsContractSyntax.Compact(creation.Type));
        Assert.Contains(
            nestedType.Members.OfType<MethodDeclarationSyntax>(),
            method => method.Identifier.ValueText == methodName);
    }
}
