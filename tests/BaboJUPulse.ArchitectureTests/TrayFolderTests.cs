using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace BaboJUPulse.ArchitectureTests;

/// <summary>
/// The dependency tests load only the Core assembly, so this test reads the sources of the app
/// to keep its feature folders apart and to keep them from using <c>Tray</c> back.
/// </summary>
[Trait("Category", "RepositoryPolicy")]
public sealed partial class TrayFolderTests
{
    private const string TrayPath = "src/BaboJUPulse/Tray/";

    [Theory]
    [InlineData("Settings", "Enrollment")]
    [InlineData("Enrollment", "Settings")]
    [InlineData("SharedUi", "Settings")]
    [InlineData("SharedUi", "Enrollment")]
    [InlineData("AccountComposition", "Settings")]
    [InlineData("AccountComposition", "Enrollment")]
    [InlineData("SharedUi", "AccountComposition")]
    [InlineData("Settings", "AccountComposition")]
    [InlineData("Enrollment", "AccountComposition")]
    public void TrayFolderDoesNotUse(string folder, string other)
    {
        var sources = SourcesIn(folder);
        AssertUsesNoTypeOf(sources, SourcesIn(other));
        Assert.All(sources, path =>
        {
            var text = TrackedFiles.ReadText(path);
            Assert.DoesNotContain($"BaboJUPulse.Tray.{other}", text, StringComparison.Ordinal);
            Assert.DoesNotContain($"component/Tray/{other}/", text, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Theory]
    [InlineData("SharedUi")]
    [InlineData("Settings")]
    [InlineData("Enrollment")]
    [InlineData("AccountComposition")]
    public void TrayFolderDoesNotUseTray(string folder)
    {
        var sources = SourcesIn(folder);
        AssertUsesNoTypeOf(sources, SourcesDirectlyInTray());
        Assert.All(sources, path =>
        {
            var text = TrackedFiles.ReadText(path);
            Assert.DoesNotMatch(TrayNamespace(), text);
            Assert.DoesNotMatch(ResourceDirectlyInTray(), text);
        });
    }

    private static void AssertUsesNoTypeOf(string[] sources, string[] others)
    {
        var declared = others.SelectMany(DeclaredNames).ToHashSet(StringComparer.Ordinal);
        var used = sources
            .SelectMany(path => UsedNames(path)
                .Where(declared.Contains)
                .Select(name => $"{path}: {name}"))
            .ToArray();

        Assert.NotEmpty(declared);
        Assert.Empty(used);
    }

    private static string[] SourcesIn(string folder)
    {
        var sources = TraySources()
            .Where(path => path.StartsWith($"{TrayPath}{folder}/", StringComparison.Ordinal))
            .ToArray();
        Assert.NotEmpty(sources);
        return sources;
    }

    private static string[] SourcesDirectlyInTray() =>
        TraySources().Where(path => !path[TrayPath.Length..].Contains('/')).ToArray();

    private static IEnumerable<string> TraySources() =>
        TrackedFiles.All()
            .Where(path => path.StartsWith(TrayPath, StringComparison.Ordinal) &&
                (path.EndsWith(".cs", StringComparison.Ordinal) || IsXaml(path)));

    private static IEnumerable<string> DeclaredNames(string path) =>
        IsXaml(path)
            ? [Path.GetFileNameWithoutExtension(path)]
            : Root(path).DescendantNodes()
                .Where(node => node.Parent is BaseNamespaceDeclarationSyntax)
                .SelectMany(DeclaredTypeNames);

    private static string[] DeclaredTypeNames(SyntaxNode node) =>
        node switch
        {
            BaseTypeDeclarationSyntax type => [type.Identifier.ValueText],
            DelegateDeclarationSyntax type => [type.Identifier.ValueText],
            _ => [],
        };

    private static IEnumerable<string> UsedNames(string path) =>
        IsXaml(path)
            ? Word().Matches(TrackedFiles.ReadText(path)).Select(match => match.Value)
            : Root(path).DescendantTokens()
                .Where(token => token.IsKind(SyntaxKind.IdentifierToken))
                .Select(token => token.ValueText);

    private static bool IsXaml(string path) => path.EndsWith(".xaml", StringComparison.Ordinal);

    private static SyntaxNode Root(string path)
    {
        var root = CSharpSyntaxTree.ParseText(TrackedFiles.ReadText(path)).GetRoot();
        Assert.False(
            root.DescendantTrivia().Any(trivia => trivia.IsKind(SyntaxKind.DisabledTextTrivia)),
            $"{path} has conditional code, which this test cannot read.");
        return root;
    }

    [GeneratedRegex(@"\w+")]
    private static partial Regex Word();

    /// <summary>The namespace itself, and not one that only starts with its name.</summary>
    [GeneratedRegex(@"\bBaboJUPulse\.Tray\b(?!\.\w)")]
    private static partial Regex TrayNamespace();

    [GeneratedRegex(@"component/Tray/(?!\w+/)", RegexOptions.IgnoreCase)]
    private static partial Regex ResourceDirectlyInTray();
}
