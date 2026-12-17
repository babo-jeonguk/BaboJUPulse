using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace BaboJUPulse.ArchitectureTests;

internal static class SettingsPathSyntax
{
    internal static string NormalizeMemberPath(SyntaxNode node) =>
        NormalizePath(node, dropLeadingThisOnlyWhenSimple: true);

    internal static string NormalizeMemberPathIgnoringThis(SyntaxNode node) =>
        NormalizePath(node, dropLeadingThisOnlyWhenSimple: false);

    internal static bool TryGetBareIdentifier(ExpressionSyntax expression, out string identifier)
    {
        while (expression is ParenthesizedExpressionSyntax parenthesized)
        {
            expression = parenthesized.Expression;
        }

        if (expression is IdentifierNameSyntax name)
        {
            identifier = name.Identifier.ValueText;
            return true;
        }

        identifier = string.Empty;
        return false;
    }

    private static string NormalizePath(SyntaxNode node, bool dropLeadingThisOnlyWhenSimple)
    {
        if (node is not ExpressionSyntax expression)
        {
            return SettingsContractSyntax.Compact(node);
        }

        var segments = CollectPathSegments(expression);
        if (segments is null)
        {
            return SettingsContractSyntax.Compact(expression);
        }

        if (segments.Count > 1 &&
            string.Equals(segments[0], "this", StringComparison.Ordinal) &&
            (!dropLeadingThisOnlyWhenSimple || segments.Count == 2))
        {
            segments.RemoveAt(0);
        }

        return string.Join('.', segments);
    }

    private static List<string>? CollectPathSegments(ExpressionSyntax expression)
    {
        while (expression is ParenthesizedExpressionSyntax parenthesized)
        {
            expression = parenthesized.Expression;
        }

        if (expression is IdentifierNameSyntax identifier)
        {
            return [identifier.Identifier.ValueText];
        }

        if (expression is ThisExpressionSyntax)
        {
            return ["this"];
        }

        if (expression is MemberAccessExpressionSyntax member)
        {
            var left = CollectPathSegments(member.Expression);
            if (left is null)
            {
                return null;
            }

            left.Add(member.Name.Identifier.ValueText);
            return left;
        }

        return null;
    }

    internal static void AssertMethodResolvesToTypeMember(
        TypeDeclarationSyntax type,
        BlockSyntax body,
        StatementSyntax target,
        string methodName)
    {
        Assert.Contains(
            type.Members.OfType<MethodDeclarationSyntax>(),
            method => method.Identifier.ValueText == methodName);
        AssertNoParameterShadow(body, methodName);
        AssertNoFieldShadow(type, methodName);
        AssertNoLocalShadow(body, target, methodName);
    }

    private static void AssertNoParameterShadow(BlockSyntax body, string methodName)
    {
        switch (body.Parent)
        {
            case ConstructorDeclarationSyntax constructor:
                Assert.DoesNotContain(
                    constructor.ParameterList.Parameters,
                    parameter => parameter.Identifier.ValueText == methodName);
                break;
            case MethodDeclarationSyntax method:
                Assert.DoesNotContain(
                    method.ParameterList.Parameters,
                    parameter => parameter.Identifier.ValueText == methodName);
                break;
        }
    }

    private static void AssertNoFieldShadow(TypeDeclarationSyntax type, string methodName)
    {
        Assert.DoesNotContain(
            type.Members
                .OfType<FieldDeclarationSyntax>()
                .SelectMany(field => field.Declaration.Variables),
            variable => variable.Identifier.ValueText == methodName);
    }

    private static void AssertNoLocalShadow(
        BlockSyntax body,
        StatementSyntax target,
        string methodName)
    {
        var targetIndex = body.Statements.IndexOf(target);
        Assert.True(targetIndex >= 0);
        for (var statementIndex = 0; statementIndex < targetIndex; statementIndex++)
        {
            if (body.Statements[statementIndex] is not LocalDeclarationStatementSyntax declaration)
            {
                continue;
            }

            Assert.DoesNotContain(
                declaration.Declaration.Variables,
                variable => variable.Identifier.ValueText == methodName);
        }

        Assert.DoesNotContain(
            body.Statements.OfType<LocalFunctionStatementSyntax>(),
            function => function.Identifier.ValueText == methodName);
    }
}
