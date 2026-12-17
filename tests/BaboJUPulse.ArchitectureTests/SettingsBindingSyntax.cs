using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace BaboJUPulse.ArchitectureTests;

internal static class SettingsBindingSyntax
{
    internal static void AssertSingleEventSubscription(
        string source,
        string eventPathCompact,
        string handlerPathCompact,
        int expectedHandlerTotal = 1)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var matching = root.DescendantNodes()
            .OfType<AssignmentExpressionSyntax>()
            .Where(assignment =>
                assignment.IsKind(SyntaxKind.AddAssignmentExpression) &&
                SettingsContractSyntax.Compact(assignment.Left) == eventPathCompact &&
                SettingsContractSyntax.Compact(assignment.Right) == handlerPathCompact)
            .ToArray();
        Assert.Single(matching);
        var handlerAdds = root.DescendantNodes()
            .OfType<AssignmentExpressionSyntax>()
            .Where(assignment =>
                assignment.IsKind(SyntaxKind.AddAssignmentExpression) &&
                SettingsContractSyntax.Compact(assignment.Right) == handlerPathCompact)
            .ToArray();
        Assert.Equal(expectedHandlerTotal, handlerAdds.Length);
        Assert.DoesNotContain(
            root.DescendantNodes().OfType<AssignmentExpressionSyntax>(),
            assignment =>
                assignment.IsKind(SyntaxKind.SubtractAssignmentExpression) &&
                SettingsContractSyntax.Compact(assignment.Right) == handlerPathCompact);
    }

    internal static void AssertConstructorInvokes(
        string source,
        string typeName,
        string methodName)
    {
        var constructors = CSharpSyntaxTree.ParseText(source).GetRoot()
            .DescendantNodes()
            .OfType<ConstructorDeclarationSyntax>()
            .Where(constructor => constructor.Identifier.ValueText == typeName)
            .ToArray();
        var constructor = Assert.Single(constructors);
        Assert.NotNull(constructor.Body);
        var calls = constructor.Body.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Where(invocation => SettingsContractSyntax.InvocationName(invocation) == methodName)
            .ToArray();
        Assert.Single(calls);
    }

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
}
