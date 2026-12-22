using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace BaboJUPulse.ArchitectureTests;

internal sealed class MessageBoxImportScope
{
    private const string WpfMessageBox = "System.Windows.MessageBox";
    private const string WinFormsMessageBox = "System.Windows.Forms.MessageBox";

    private readonly Dictionary<string, string> _globalAliases;
    private readonly HashSet<string> _globalStaticImports;

    private MessageBoxImportScope(
        Dictionary<string, string> globalAliases,
        HashSet<string> globalStaticImports)
    {
        _globalAliases = globalAliases;
        _globalStaticImports = globalStaticImports;
    }

    internal static MessageBoxImportScope CollectProjectGlobals(IEnumerable<SyntaxNode> roots)
    {
        ArgumentNullException.ThrowIfNull(roots);
        var aliases = new Dictionary<string, string>(StringComparer.Ordinal);
        var staticImports = new HashSet<string>(StringComparer.Ordinal);
        foreach (var root in roots)
        {
            foreach (var directive in root.DescendantNodes().OfType<UsingDirectiveSyntax>())
            {
                if (directive.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword))
                {
                    ApplyImport(directive, aliases, staticImports);
                }
            }
        }

        return new MessageBoxImportScope(aliases, staticImports);
    }

    internal bool IsMessageBoxShow(InvocationExpressionSyntax invocation)
    {
        var aliases = new Dictionary<string, string>(_globalAliases, StringComparer.Ordinal);
        var staticImports = new HashSet<string>(_globalStaticImports, StringComparer.Ordinal);
        AddLexicalImports(invocation, aliases, staticImports);

        if (invocation.Expression is IdentifierNameSyntax identifier)
        {
            return string.Equals(identifier.Identifier.ValueText, "Show", StringComparison.Ordinal) &&
                staticImports.Count > 0;
        }

        if (invocation.Expression is not MemberAccessExpressionSyntax member ||
            !string.Equals(member.Name.Identifier.ValueText, "Show", StringComparison.Ordinal))
        {
            return false;
        }

        var resolved = ResolveTypeName(member.Expression, aliases);
        return resolved is not null &&
            resolved is WpfMessageBox or WinFormsMessageBox or "MessageBox";
    }

    private static void AddLexicalImports(
        SyntaxNode invocation,
        Dictionary<string, string> aliases,
        HashSet<string> staticImports)
    {
        var compilationUnit = invocation.Ancestors()
            .OfType<CompilationUnitSyntax>()
            .FirstOrDefault();
        if (compilationUnit is not null)
        {
            AddLocalImports(compilationUnit.Usings, aliases, staticImports);
        }

        foreach (var ns in invocation.Ancestors()
                     .OfType<BaseNamespaceDeclarationSyntax>()
                     .Reverse())
        {
            AddLocalImports(ns.Usings, aliases, staticImports);
        }
    }

    private static void AddLocalImports(
        SyntaxList<UsingDirectiveSyntax> usings,
        Dictionary<string, string> aliases,
        HashSet<string> staticImports)
    {
        foreach (var directive in usings)
        {
            if (!directive.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword))
            {
                ApplyImport(directive, aliases, staticImports);
            }
        }
    }

    private static void ApplyImport(
        UsingDirectiveSyntax directive,
        Dictionary<string, string> aliases,
        HashSet<string> staticImports)
    {
        if (directive.Name is null)
        {
            return;
        }

        var target = NormalizeName(directive.Name.ToString());
        if (directive.Alias is not null)
        {
            aliases[directive.Alias.Name.Identifier.ValueText] = target;
        }
        else if (directive.StaticKeyword.IsKind(SyntaxKind.StaticKeyword) &&
                 target is WpfMessageBox or WinFormsMessageBox)
        {
            _ = staticImports.Add(target);
        }
    }

    private static string? ResolveTypeName(
        ExpressionSyntax expression,
        Dictionary<string, string> aliases)
    {
        switch (expression)
        {
            case IdentifierNameSyntax identifier:
                {
                    var name = identifier.Identifier.ValueText;
                    return aliases.TryGetValue(name, out var alias) ? alias : name;
                }
            case MemberAccessExpressionSyntax member:
                {
                    var left = ResolveTypeName(member.Expression, aliases);
                    return left is null
                        ? null
                        : NormalizeName(left + "." + member.Name.Identifier.ValueText);
                }
            case AliasQualifiedNameSyntax aliasQualified:
                {
                    var aliasName = aliasQualified.Alias.Identifier.ValueText;
                    var right = NormalizeName(aliasQualified.Name.ToString());
                    if (string.Equals(aliasName, "global", StringComparison.Ordinal))
                    {
                        return right;
                    }

                    return aliases.TryGetValue(aliasName, out var alias)
                        ? NormalizeName(alias + "." + right)
                        : null;
                }
            default:
                return null;
        }
    }

    private static string NormalizeName(string name) =>
        string.Concat(name.Where(character => !char.IsWhiteSpace(character)))
            .Replace("global::", string.Empty, StringComparison.Ordinal);
}
