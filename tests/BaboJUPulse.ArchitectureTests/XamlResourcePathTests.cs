using System.Xml.Linq;

namespace BaboJUPulse.ArchitectureTests;

/// <summary>
/// The compiler does not check the path of a resource dictionary, and no test opens a window.
/// A wrong path fails only when its window opens, so this test compares the paths with the files.
/// </summary>
[Trait("Category", "RepositoryPolicy")]
public sealed class XamlResourcePathTests
{
    private const string AppFolder = "src/BaboJUPulse/";
    private const string ComponentPrefix = "/BaboJUPulse;component/";

    [Fact]
    public void EveryResourcePathNamesATrackedFile()
    {
        var tracked = TrackedFiles.All().ToHashSet(StringComparer.Ordinal);
        var resources = tracked
            .Where(path => path.StartsWith(AppFolder, StringComparison.Ordinal) &&
                path.EndsWith(".xaml", StringComparison.Ordinal))
            .SelectMany(path => ResourcePaths(path)
                .Select(resource => (File: path, Resource: resource)))
            .ToArray();

        Assert.NotEmpty(resources);
        Assert.DoesNotContain(resources, item => !tracked.Contains(item.Resource));
    }

    private static IEnumerable<string> ResourcePaths(string file) =>
        from attribute in XDocument.Parse(TrackedFiles.ReadText(file)).Descendants().Attributes()
        where attribute.Value.Contains(";component/", StringComparison.Ordinal) ||
            (attribute.Name.LocalName == "Source" && attribute.Parent?.Name.LocalName == "ResourceDictionary")
        select attribute.Value.StartsWith(ComponentPrefix, StringComparison.Ordinal)
            ? AppFolder + attribute.Value[ComponentPrefix.Length..]
            : file[..(file.LastIndexOf('/') + 1)] + attribute.Value;
}
