using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace BaboJUPulse.ArchitectureTests;

/// <summary>
/// ADR-0027: shared code asks the provider description. The dependency tests cannot see a
/// comparison with a text literal, so this test does.
/// </summary>
[Trait("Category", "RepositoryPolicy")]
public sealed class ProviderIdentifierLiteralTests
{
    private static readonly string[] ProviderIdentifiers = ["codex", "claude-code", "opencode-go", "antigravity"];

    /// <summary>
    /// The capture directories are named after two providers. Those are storage names, not a
    /// decision about a provider.
    /// </summary>
    private const string CaptureDirectoryNames =
        "src/BaboJUPulse.Core/Providers/Shared/PassiveCapture/PassiveCaptureLayout.cs";

    private static readonly string[] ProviderFolders =
    [
        "src/BaboJUPulse.Core/Providers/Antigravity/",
        "src/BaboJUPulse.Core/Providers/ClaudeCode/",
        "src/BaboJUPulse.Core/Providers/Codex/",
        "src/BaboJUPulse.Core/Providers/OpenCodeGo/",
    ];

    [Fact]
    public void SharedCodeContainsNoProviderIdentifierLiteral()
    {
        var failures = TrackedFiles.All()
            .Where(path => path.StartsWith("src/", StringComparison.Ordinal) &&
                path.EndsWith(".cs", StringComparison.Ordinal) &&
                path != CaptureDirectoryNames &&
                !ProviderFolders.Any(folder => path.StartsWith(folder, StringComparison.Ordinal)))
            .SelectMany(path => ProviderIdentifierLiterals(path, TrackedFiles.ReadText(path)))
            .ToArray();

        Assert.True(
            failures.Length == 0,
            "Shared code must ask the provider description instead of naming a provider:" +
                Environment.NewLine + string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void LiteralDetectionSeesCodeButNotComments()
    {
        const string source = """"
            // "codex" in a comment is fine
            var rule = id == "codex";
            var pattern = id is "opencode-go" or "other";
            var text = "codex.exe";
            var verbatim = @"antigravity";
            var raw = new ProviderId("""claude-code""");
            var rawLines = """
                codex
                """;
            var longerRaw = """codex.exe""";
            """";

        Assert.Equal(
            ["shared.cs:2", "shared.cs:3", "shared.cs:5", "shared.cs:6", "shared.cs:7"],
            ProviderIdentifierLiterals("shared.cs", source));
    }

    private static IEnumerable<string> ProviderIdentifierLiterals(string path, string source) =>
        CSharpSyntaxTree.ParseText(source).GetRoot().DescendantNodes()
            .OfType<LiteralExpressionSyntax>()
            .Where(literal => literal.Kind() is SyntaxKind.StringLiteralExpression or SyntaxKind.Utf8StringLiteralExpression &&
                ProviderIdentifiers.Contains(literal.Token.ValueText))
            .Select(literal => $"{path}:{literal.GetLocation().GetLineSpan().StartLinePosition.Line + 1}");
}
