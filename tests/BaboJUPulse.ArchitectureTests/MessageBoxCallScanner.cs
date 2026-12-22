using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace BaboJUPulse.ArchitectureTests;

internal sealed record MessageBoxCall(
    string File,
    int Line,
    string ContainingType,
    string Method);

internal static class MessageBoxCallScanner
{
    private const string WpfMessageBox = "System.Windows.MessageBox";
    private const string WinFormsMessageBox = "System.Windows.Forms.MessageBox";

    internal static IReadOnlyList<MessageBoxCall> FindCalls(string file, string source) =>
        FindCalls(new[] { (File: file, Source: source) });

    internal static IReadOnlyList<MessageBoxCall> FindCalls(
        IEnumerable<(string File, string Source)> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var parsed = files.Select(ParseFile).ToArray();
        var globalAliases = new Dictionary<string, string>(StringComparer.Ordinal);
        var globalStaticImports = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in parsed)
        {
            ReadImports(file.Root, globalOnly: true, globalAliases, globalStaticImports);
        }

        var calls = new List<MessageBoxCall>();
        foreach (var file in parsed)
        {
            var aliases = new Dictionary<string, string>(globalAliases, StringComparer.Ordinal);
            var staticImports = new HashSet<string>(globalStaticImports, StringComparer.Ordinal);
            ReadImports(file.Root, globalOnly: false, aliases, staticImports);
            AddFileCalls(file, aliases, staticImports, calls);
        }

        return calls;
    }

    internal static bool IsAllowedEmergencyCall(MessageBoxCall call) =>
        string.Equals(call.ContainingType, "AppStartup", StringComparison.Ordinal) &&
        string.Equals(call.Method, "ShowStartupFailure", StringComparison.Ordinal);

    private static ParsedFile ParseFile((string File, string Source) file) =>
        new(
            file.File,
            CSharpSyntaxTree.ParseText(file.Source, path: file.File).GetRoot());

    private static void ReadImports(
        SyntaxNode root,
        bool globalOnly,
        Dictionary<string, string> aliases,
        HashSet<string> staticImports)
    {
        foreach (var directive in root.DescendantNodes().OfType<UsingDirectiveSyntax>())
        {
            if (directive.Name is null ||
                directive.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword) != globalOnly)
            {
                continue;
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
    }

    private static void AddFileCalls(
        ParsedFile file,
        IReadOnlyDictionary<string, string> aliases,
        HashSet<string> staticImports,
        List<MessageBoxCall> calls)
    {
        foreach (var invocation in file.Root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (IsMessageBoxShow(invocation, aliases, staticImports))
            {
                calls.Add(CreateCall(file.File, invocation));
            }
        }
    }

    private static MessageBoxCall CreateCall(string file, InvocationExpressionSyntax invocation)
    {
        var containingType = invocation.Ancestors()
            .OfType<TypeDeclarationSyntax>()
            .FirstOrDefault()?.Identifier.ValueText ?? string.Empty;
        var method = invocation.Ancestors()
            .OfType<MethodDeclarationSyntax>()
            .FirstOrDefault()?.Identifier.ValueText ?? string.Empty;
        return new MessageBoxCall(
            file,
            invocation.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
            containingType,
            method);
    }

    private static bool IsMessageBoxShow(
        InvocationExpressionSyntax invocation,
        IReadOnlyDictionary<string, string> aliases,
        HashSet<string> staticImports)
    {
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

    private static string? ResolveTypeName(
        ExpressionSyntax expression,
        IReadOnlyDictionary<string, string> aliases)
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

    private sealed record ParsedFile(string File, SyntaxNode Root);
}
