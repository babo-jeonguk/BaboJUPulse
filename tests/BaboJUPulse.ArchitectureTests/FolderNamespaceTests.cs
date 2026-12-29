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
                path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        Assert.NotEmpty(files);
        var failures = files.SelectMany(Failures).ToArray();
        Assert.True(failures.Length == 0, string.Join(Environment.NewLine, failures));
    }

    private static IEnumerable<string> Failures(string path)
    {
        var expected = string.Join('.', path.Split('/')[1..^1]);
        var root = CSharpSyntaxTree.ParseText(TrackedFiles.ReadText(path)).GetCompilationUnitRoot();
        if (root.DescendantTrivia().Any(trivia => trivia.IsKind(SyntaxKind.IfDirectiveTrivia)))
        {
            yield return $"{path} has an #if, so the compiler can see another namespace than this test.";
        }

        if (!DeclaresNothing(root) && !DeclaresOnly(expected, root))
        {
            yield return $"{path} does not declare everything directly in one namespace {expected}.";
        }
    }

    /// <summary>A file with only attributes or using directives, such as <c>AssemblyInfo.cs</c>.</summary>
    private static bool DeclaresNothing(CompilationUnitSyntax root) => root.Members.Count == 0;

    private static bool DeclaresOnly(string expected, CompilationUnitSyntax root) =>
        root.Members is [BaseNamespaceDeclarationSyntax declaration] &&
        declaration.Name.ToString() == expected &&
        !declaration.Members.Any(member => member is BaseNamespaceDeclarationSyntax);
}
