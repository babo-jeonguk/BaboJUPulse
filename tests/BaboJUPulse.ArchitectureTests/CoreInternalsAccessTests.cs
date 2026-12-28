using System.Xml.Linq;

namespace BaboJUPulse.ArchitectureTests;

[Trait("Category", "RepositoryPolicy")]
public sealed class CoreInternalsAccessTests
{
    private const string CoreProjectPath = "src/BaboJUPulse.Core/BaboJUPulse.Core.csproj";

    private static readonly string[] ExpectedFriends =
    [
        "BaboJUPulse.Antigravity.NativeTests",
        "BaboJUPulse.Core.Tests",
    ];

    [Fact]
    public void OnlyTestAssembliesCanUseCoreInternals()
    {
        var document = XDocument.Parse(TrackedFiles.ReadText(CoreProjectPath));
        var friends = document.Descendants()
            .Where(element => element.Name.LocalName == "InternalsVisibleTo")
            .Select(element => element.Attribute("Include")?.Value ?? string.Empty)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(ExpectedFriends, friends);
    }
}
