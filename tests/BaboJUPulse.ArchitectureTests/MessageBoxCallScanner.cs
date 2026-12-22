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
    internal static IReadOnlyList<MessageBoxCall> FindCalls(string file, string source) =>
        FindCalls(new[] { (File: file, Source: source) });

    internal static IReadOnlyList<MessageBoxCall> FindCalls(
        IEnumerable<(string File, string Source)> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var parsed = files.Select(ParseFile).ToArray();
        var imports = MessageBoxImportScope.CollectProjectGlobals(
            parsed.Select(file => file.Root));
        var calls = new List<MessageBoxCall>();
        foreach (var file in parsed)
        {
            foreach (var invocation in file.Root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (imports.IsMessageBoxShow(invocation))
                {
                    calls.Add(CreateCall(file.File, invocation));
                }
            }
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

    private sealed record ParsedFile(string File, SyntaxNode Root);
}
