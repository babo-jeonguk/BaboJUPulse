using System.Text.RegularExpressions;
using System.Xml.Linq;
using BaboJUPulse.Core.Presentation.Enrollment;
using BaboJUPulse.Core.Providers.Antigravity;
using BaboJUPulse.Core.Providers.ClaudeCode;
using BaboJUPulse.Core.Providers.Codex;
using BaboJUPulse.Core.Providers.OpenCodeGo;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.ArchitectureTests;

/// <summary>
/// ADR-0027: every provider describes itself once, and the application lists the
/// descriptions in the order of the Add account window.
/// </summary>
[Trait("Category", "RepositoryPolicy")]
public sealed class ProviderDescriptionContractTests
{
    private const string XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static readonly ProviderDescription[] Descriptions =
    [
        CodexDescription.Value,
        ClaudeCodeDescription.Value,
        OpenCodeGoDescription.Value,
        AntigravityDescription.Value,
    ];

    [Fact]
    public void DescriptionsKeepFullNamesAndUseExistingIcons()
    {
        var presentations = Descriptions.Select(EnrollmentPresentation.Describe).ToArray();
        Assert.Equal(
            ["Codex", "Claude Code", "OpenCode Go", "Antigravity"],
            presentations.Select(presentation => presentation.DisplayName).ToArray());

        var geometryKeys = GeometryKeys("src/BaboJUPulse/Tray/Enrollment/EnrollmentStyles.xaml")
            .Concat(GeometryKeys("src/BaboJUPulse/SharedPlatform/Themes/Icons.xaml"))
            .ToHashSet(StringComparer.Ordinal);
        foreach (var presentation in presentations)
        {
            Assert.Contains(presentation.ProviderIconKey, geometryKeys);
            foreach (var fact in presentation.Facts)
            {
                Assert.Contains(fact.IconKey, geometryKeys);
            }
        }
    }

    [Fact]
    public void ApplicationListsTheDescriptionsInTheAddAccountOrder()
    {
        var factory = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AccountUiControllerFactory.cs");

        Assert.Equal(
            ["CodexDescription", "ClaudeCodeDescription", "OpenCodeGoDescription", "AntigravityDescription"],
            Regex.Matches(factory, @"(\w+Description)\.Value,").Select(match => match.Groups[1].Value).ToArray());
    }

    private static IEnumerable<string> GeometryKeys(string path) =>
        XDocument.Parse(TrackedFiles.ReadText(path)).Descendants()
            .Where(element => element.Name.LocalName == "Geometry")
            .Select(element => element.Attribute(XName.Get("Key", XamlNamespace))?.Value)
            .OfType<string>()
            .Where(key => key.Length > 0);
}
