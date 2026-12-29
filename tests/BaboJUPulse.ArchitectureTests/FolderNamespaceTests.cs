using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace BaboJUPulse.ArchitectureTests;

/// <summary>
/// ADR-0028: NsDepCop compares namespaces and not folders, so a file with another namespace would escape
/// the rules of its folder.
/// </summary>
[Trait("Category", "RepositoryPolicy")]
public sealed class FolderNamespaceTests
{
    [Theory]
    [InlineData("BaboJUPulse.Core")]
    [InlineData("BaboJUPulse")]
    public void EachFileDeclaresOnlyTheNamespaceOfItsFolder(string project)
    {
        var files = TrackedFiles.All()
            .Where(path => path.StartsWith($"src/{project}/", StringComparison.Ordinal) &&
                path.EndsWith(".cs", StringComparison.Ordinal))
            .ToArray();

        Assert.NotEmpty(files);
        var failures = files.SelectMany(Failures).ToArray();
        Assert.True(failures.Length == 0, string.Join(Environment.NewLine, failures));
    }

    private static IEnumerable<string> Failures(string path)
    {
        var expected = string.Join('.', path.Split('/')[1..^1]);
        var root = CSharpSyntaxTree.ParseText(TrackedFiles.ReadText(path)).GetRoot();
        if (root.DescendantTrivia().Any(trivia => trivia.IsKind(SyntaxKind.DisabledTextTrivia)))
        {
            yield return $"{path} has conditional code, which this test cannot read.";
        }

        foreach (var node in root.DescendantNodes())
        {
            if (node is BaseNamespaceDeclarationSyntax declaration && declaration.Name.ToString() != expected)
            {
                yield return $"{path} declares {declaration.Name}, not {expected}.";
            }
            else if (node is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax &&
                node.Parent is CompilationUnitSyntax)
            {
                yield return $"{path} declares a type outside {expected}.";
            }
        }
    }
}
