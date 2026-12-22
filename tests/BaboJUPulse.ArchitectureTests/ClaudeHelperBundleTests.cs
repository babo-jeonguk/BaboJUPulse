using System.Xml.Linq;

namespace BaboJUPulse.ArchitectureTests;

/// <summary>
/// The app resolves the helper by a fixed relative path, so the build must put it there.
/// The build itself fails when the publish produces no helper.
/// </summary>
public sealed class ClaudeHelperBundleTests
{
    private const string HelperFileName = "BaboJUPulse.ClaudeCode.StatusLine.exe";

    [Fact]
    public void AppProjectImportsTheBundle()
    {
        var project = XDocument.Parse(TrackedFiles.ReadText("src/BaboJUPulse/BaboJUPulse.csproj"));

        Assert.Contains(
            project.Descendants("Import"),
            import => import.Attribute("Project")?.Value == "ClaudeHelperBundle.targets");
    }

    [Fact]
    public void BundleShipsASelfContainedWindowsHelperWhereTheAppLooksForIt()
    {
        var bundle = XDocument.Parse(TrackedFiles.ReadText("src/BaboJUPulse/ClaudeHelperBundle.targets"));
        Assert.Equal(HelperFileName, bundle.Descendants("ClaudeHelperFileName").Single().Value);
        var item = bundle.Descendants("None").Single();
        Assert.Equal("helpers/claude-code/$(ClaudeHelperFileName)", item.Attribute("Link")?.Value);
        Assert.Equal("PreserveNewest", item.Attribute("CopyToOutputDirectory")?.Value);
        Assert.Equal("PreserveNewest", item.Attribute("CopyToPublishDirectory")?.Value);
        Assert.Equal("true", item.Attribute("ExcludeFromSingleFile")?.Value);

        var target = bundle.Descendants("Target").Single(element =>
            element.Attribute("Name")?.Value == "PublishClaudeHelper");
        Assert.Equal("ListClaudeHelperInputs", target.Attribute("DependsOnTargets")?.Value);
        Assert.Equal("@(ClaudeHelperInput);$(ClaudeHelperInputList)", target.Attribute("Inputs")?.Value);
        var publish = target.Elements("Exec").Single().Attribute("Command")?.Value ?? string.Empty;
        Assert.Contains("-r win-x64 --self-contained true -p:PublishSingleFile=true", publish, StringComparison.Ordinal);
        Assert.Contains("--artifacts-path", publish, StringComparison.Ordinal);
        Assert.Contains(target.Elements("Error"), error =>
            error.Attribute("Condition")?.Value == "!Exists('$(ClaudeHelperStagedFile)')");

        var locator = TrackedFiles.ReadText("src/BaboJUPulse/Accounts/BundledClaudeHelper.cs");
        foreach (var part in new[] { "AppContext.BaseDirectory", "\"helpers\"", "\"claude-code\"", "ClaudeCodeHelperCommand.HelperFileName" })
        {
            Assert.Contains(part, locator, StringComparison.Ordinal);
        }

        Assert.Contains(
            $"HelperFileName = \"{HelperFileName}\"",
            TrackedFiles.ReadText("src/BaboJUPulse.Core/Presentation/ClaudeCodeHelperCommand.cs"),
            StringComparison.Ordinal);
    }
}
