using System.Xml.Linq;
using BaboJUPulse.Core.Presentation;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace BaboJUPulse.ArchitectureTests;

[Trait("Category", "RepositoryPolicy")]
public sealed class CoreInternalsAccessTests
{
    private const string CoreProjectPath = "src/BaboJUPulse.Core/BaboJUPulse.Core.csproj";

    private static readonly string[] ExpectedFriends =
    [
        "BaboJUPulse",
        "BaboJUPulse.Antigravity.NativeTests",
        "BaboJUPulse.Core.Tests",
    ];

    private static readonly HashSet<string> AllowedInternalConsumerFiles = new(StringComparer.Ordinal)
    {
        "src/BaboJUPulse/Tray/SettingsCoordinator.cs",
        "src/BaboJUPulse/Tray/SettingsInitialLoadCoordinator.cs",
        "src/BaboJUPulse/Tray/SettingsDialogRunCoordinator.cs",
    };

    [Fact]
    public void AppAssemblyInternalsAccessIsScopedToCoordinatorWorkGate()
    {
        AssertFriendAssemblies();
        AssertOnlyCoordinatorWorkGateInternalUsage();
    }

    private static void AssertFriendAssemblies()
    {
        var document = XDocument.Parse(TrackedFiles.ReadText(CoreProjectPath));
        var friends = document.Descendants()
            .Where(element => element.Name.LocalName == "InternalsVisibleTo")
            .Select(element => element.Attribute("Include")?.Value ?? string.Empty)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(ExpectedFriends, friends);
    }

    private static void AssertOnlyCoordinatorWorkGateInternalUsage()
    {
        var internalNames = GetInternalCoreTypeNames();
        Assert.Contains("CoordinatorWorkGate", internalNames);
        var matchedFiles = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in TrackedFiles.All().Where(path =>
                     path.EndsWith(".cs", StringComparison.Ordinal) &&
                     path.StartsWith("src/BaboJUPulse/", StringComparison.Ordinal)))
        {
            var matched = FindMatchedInternalNames(TrackedFiles.ReadText(file), internalNames);
            foreach (var name in matched)
            {
                Assert.Equal("CoordinatorWorkGate", name);
                Assert.Contains(file, AllowedInternalConsumerFiles);
                _ = matchedFiles.Add(file);
            }
        }

        Assert.Equal(AllowedInternalConsumerFiles, matchedFiles);
    }

    private static HashSet<string> GetInternalCoreTypeNames() =>
        typeof(SettingsApplyCoordinator).Assembly.GetTypes()
            .Where(type =>
                !type.IsPublic &&
                !type.IsNestedPublic &&
                !type.Name.StartsWith('<') &&
                !type.Name.Contains('`', StringComparison.Ordinal))
            .Select(type => type.Name)
            .ToHashSet(StringComparer.Ordinal);

    private static HashSet<string> FindMatchedInternalNames(
        string source,
        HashSet<string> internalNames)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var matched = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in root.DescendantNodes())
        {
            var name = node switch
            {
                IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
                GenericNameSyntax generic => generic.Identifier.ValueText,
                _ => null,
            };
            if (name is not null && internalNames.Contains(name))
            {
                _ = matched.Add(name);
            }
        }

        return matched;
    }
}
