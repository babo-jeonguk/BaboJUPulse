using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace BaboJUPulse.ArchitectureTests;

/// <summary>
/// ADR-0028: NsDepCop rejects a forbidden reference between folders in the build. These tests keep its
/// configuration equal to the rule, so that it allows what follows from the tracked folders and nothing else.
/// </summary>
[Trait("Category", "RepositoryPolicy")]
public sealed class FolderRuleTests
{
    private const string Options = """<NsDepCopConfig IsEnabled="true" ParentCanDependOnChildImplicitly="true" />""";

    private const string Package =
        """<PackageReference Include="NsDepCop" Version="3.4.0"><PrivateAssets>all</PrivateAssets></PackageReference>""";

    [Theory]
    [InlineData("BaboJUPulse.Core", "System.*", "Microsoft.*")]
    [InlineData("BaboJUPulse", "System.*", "Microsoft.*", "BaboJUPulse.Core.*")]
    public void ConfigurationAllowsOnlyTheSharedFolders(string project, params string[] everyFolderMayUse)
    {
        var shared = SharedFolders(project);
        Assert.NotEmpty(shared);

        var root = XDocument.Parse(TrackedFiles.ReadText($"src/{project}/config.nsdepcop")).Root;
        Assert.NotNull(root);
        Assert.Equal(Options, new XElement(root.Name, root.Attributes()).ToString());

        var additional = root.Nodes()
            .Where(node => node is not XComment)
            .Select(node => node.ToString(SaveOptions.DisableFormatting))
            .ToList();
        var missing = everyFolderMayUse
            .Select(target => $"""<Allowed From="*" To="{target}" />""")
            .Concat(shared.Select(RuleFor))
            .Where(rule => !additional.Remove(rule))
            .ToArray();

        Assert.True(
            missing.Length == 0 && additional.Count == 0,
            $"src/{project}/config.nsdepcop does not match the folders." +
                string.Concat(missing.Select(rule => $"{Environment.NewLine}Missing: {rule}")) +
                string.Concat(additional.Select(rule => $"{Environment.NewLine}Additional: {rule}")));
    }

    [Theory]
    [InlineData("BaboJUPulse.Core")]
    [InlineData("BaboJUPulse")]
    public void EachLevelHasAtMostOneSharedFolder(string project)
    {
        var shared = SharedFolders(project);

        Assert.NotEmpty(shared);
        Assert.Empty(shared
            .GroupBy(folder => folder.Parent)
            .Where(level => level.Count() > 1)
            .Select(level => $"{level.Key}: {string.Join(", ", level.Select(folder => folder.Name))}"));
    }

    /// <summary>Such a folder would get the namespace of another folder, or of Core, which all of the app may use.</summary>
    [Theory]
    [InlineData("BaboJUPulse.Core")]
    [InlineData("BaboJUPulse")]
    public void NoFolderGetsTheNamespaceOfAnother(string project)
    {
        var folders = SourceFolders(project);

        Assert.NotEmpty(folders);
        Assert.DoesNotContain(folders, folder => folder.Name.Contains('.') || folder is ("BaboJUPulse", "Core"));
    }

    [Theory]
    [InlineData("BaboJUPulse.Core")]
    [InlineData("BaboJUPulse")]
    public void ProjectUsesTheAnalyzer(string project)
    {
        var reference = Assert.Single(
            XDocument.Parse(TrackedFiles.ReadText($"src/{project}/{project}.csproj")).Descendants(),
            element => element.Attributes()
                .Any(attribute => attribute.Value.Contains("NsDepCop", StringComparison.OrdinalIgnoreCase)));

        Assert.Equal(Package, reference.ToString(SaveOptions.DisableFormatting));
        Assert.Equal(["ItemGroup", "Project"], reference.Ancestors().Select(element => element.Name.LocalName));
        Assert.Empty(reference.Ancestors().Attributes("Condition"));
    }

    [Fact]
    public void OnlyTheTwoProjectsHaveAConfiguration() =>
        Assert.Equal(
            ["src/BaboJUPulse.Core/config.nsdepcop", "src/BaboJUPulse/config.nsdepcop"],
            TrackedFiles.All()
                .Where(path => path.EndsWith(".nsdepcop", StringComparison.OrdinalIgnoreCase))
                .Order(StringComparer.Ordinal));

    private static string RuleFor((string Parent, string Name) folder) =>
        $"""<Allowed From="/^{Regex.Escape(folder.Parent)}(?!\.{folder.Name}(\.|$))(\..+)?$/" To="{folder.Parent}.{folder.Name}.*" />""";

    private static (string Parent, string Name)[] SharedFolders(string project) =>
        SourceFolders(project)
            .Where(folder => folder.Name.StartsWith("Shared", StringComparison.Ordinal))
            .ToArray();

    /// <summary>Every folder of the project with source files, here or below.</summary>
    private static (string Parent, string Name)[] SourceFolders(string project) =>
        TrackedFiles.All()
            .Where(path => path.StartsWith($"src/{project}/", StringComparison.Ordinal) &&
                (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ||
                    path.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase)))
            .SelectMany(FoldersOf)
            .Distinct()
            .ToArray();

    private static IEnumerable<(string Parent, string Name)> FoldersOf(string path)
    {
        var parts = path.Split('/')[1..^1];
        return Enumerable.Range(1, parts.Length - 1)
            .Select(depth => (string.Join('.', parts[..depth]), parts[depth]));
    }
}
