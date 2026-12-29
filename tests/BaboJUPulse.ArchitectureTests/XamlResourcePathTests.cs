using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace BaboJUPulse.ArchitectureTests;

/// <summary>
/// The compiler does not check the path of a resource dictionary, and no test opens a window.
/// A wrong path fails only when its window opens, so this test compares the paths with the files.
/// </summary>
[Trait("Category", "RepositoryPolicy")]
public sealed partial class XamlResourcePathTests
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

    /// <summary>The theme monitor builds its paths in code, so they are not in a XAML file.</summary>
    [Fact]
    public void EveryPathOfThemeUriNamesATrackedFile()
    {
        var tracked = TrackedFiles.All();
        var resources = ThemeUriPaths();

        Assert.NotEmpty(resources);
        Assert.All(resources, resource => Assert.Contains(resource, tracked));
    }

    /// <summary>Matches both statements whole, so the checked name is the one in the returned path.</summary>
    private static string[] ThemeUriPaths()
    {
        var source = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SystemThemeMonitor.cs");
        var statements = SettingsContractSyntax.TopLevelStatements(source, "ThemeUri");
        Assert.Equal(2, statements.Length);
        var names = ThemeNameSwitch().Match(statements[0]);
        var uri = ReturnedThemeUri().Match(statements[1]);
        Assert.True(names.Success, $"Unexpected declaration: {statements[0]}");
        Assert.True(uri.Success, $"Unexpected return: {statements[1]}");

        return names.Groups[1].Captures
            .Select(name => AppFolder + uri.Groups[1].Value + name.Value)
            .ToArray();
    }

    private static IEnumerable<string> ResourcePaths(string file) =>
        from attribute in XDocument.Parse(TrackedFiles.ReadText(file)).Descendants().Attributes()
        where attribute.Value.Contains(";component/", StringComparison.Ordinal) ||
            (attribute.Name.LocalName == "Source" && attribute.Parent?.Name.LocalName == "ResourceDictionary")
        select attribute.Value.StartsWith(ComponentPrefix, StringComparison.Ordinal)
            ? AppFolder + attribute.Value[ComponentPrefix.Length..]
            : file[..(file.LastIndexOf('/') + 1)] + attribute.Value;

    [GeneratedRegex("""^varname=themeswitch\{(?:[\w.]+=>"([^"\\]+)",?)+\};$""")]
    private static partial Regex ThemeNameSwitch();

    [GeneratedRegex("""^returnnewUri\(\$"/BaboJUPulse;component/([^{}"\\]*)\{name\}",UriKind\.Relative\);$""")]
    private static partial Regex ReturnedThemeUri();
}
