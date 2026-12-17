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
}
