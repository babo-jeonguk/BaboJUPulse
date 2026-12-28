using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace BaboJUPulse.ArchitectureTests;

/// <summary>
/// The dependency tests load only the Core assembly, so this test reads the sources of the app
/// to keep its feature folders apart.
/// </summary>
[Trait("Category", "RepositoryPolicy")]
public sealed partial class TrayFolderTests
{
    [Theory]
    [InlineData("Settings", "Enrollment")]
    [InlineData("Enrollment", "Settings")]
    [InlineData("SharedUi", "Settings")]
    [InlineData("SharedUi", "Enrollment")]
    public void TrayFolderDoesNotUse(string folder, string other)
    {
        var sources = SourcesIn(folder);
        var declared = SourcesIn(other).SelectMany(DeclaredNames).ToHashSet(StringComparer.Ordinal);
        var used = sources
            .SelectMany(path => UsedNames(path)
                .Where(declared.Contains)
                .Select(name => $"{path}: {name}"))
            .ToArray();

        Assert.NotEmpty(declared);
        Assert.Empty(used);
        Assert.All(sources, path =>
        {
            var text = TrackedFiles.ReadText(path);
            Assert.DoesNotContain($"BaboJUPulse.Tray.{other}", text, StringComparison.Ordinal);
            Assert.DoesNotContain($"component/Tray/{other}/", text, StringComparison.OrdinalIgnoreCase);
        });
    }

    private static string[] SourcesIn(string folder)
    {
        var sources = TrackedFiles.All()
            .Where(path => path.StartsWith($"src/BaboJUPulse/Tray/{folder}/", StringComparison.Ordinal) &&
                (path.EndsWith(".cs", StringComparison.Ordinal) || IsXaml(path)))
            .ToArray();
        Assert.NotEmpty(sources);
        return sources;
    }

    private static IEnumerable<string> DeclaredNames(string path) =>
        IsXaml(path)
            ? [Path.GetFileNameWithoutExtension(path)]
            : Root(path).DescendantNodes()
                .OfType<BaseTypeDeclarationSyntax>()
                .Where(type => type.Parent is BaseNamespaceDeclarationSyntax)
                .Select(type => type.Identifier.ValueText);

    private static IEnumerable<string> UsedNames(string path) =>
        IsXaml(path)
            ? Word().Matches(TrackedFiles.ReadText(path)).Select(match => match.Value)
            : Root(path).DescendantTokens()
                .Where(token => token.IsKind(SyntaxKind.IdentifierToken))
                .Select(token => token.ValueText);

    private static bool IsXaml(string path) => path.EndsWith(".xaml", StringComparison.Ordinal);

    private static SyntaxNode Root(string path) =>
        CSharpSyntaxTree.ParseText(TrackedFiles.ReadText(path)).GetRoot();

    [GeneratedRegex(@"\w+")]
    private static partial Regex Word();
}
