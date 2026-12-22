using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace BaboJUPulse.ArchitectureTests;

[Trait("Category", "RepositoryPolicy")]
public sealed class ClaudeCodeSetupDiagnosisContractTests
{
    private const string InspectorPath =
        "src/BaboJUPulse.Core/Quotas/ClaudeCode/ClaudeCodeSettingsInspector.cs";
    private const string SetupViewPath =
        "src/BaboJUPulse/Tray/AddAccountClaudeSetupView.cs";

    private static readonly string[] ForbiddenInvocationNames =
    [
        "Write",
        "WriteAllBytes",
        "WriteAllText",
        "WriteAllLines",
        "AppendAllText",
        "Create",
        "CreateDirectory",
        "Delete",
        "Move",
        "Copy",
        "SetAttributes",
        "SetLastWriteTime",
        "Start",
        "GetAsync",
        "PostAsync",
        "GetStringAsync",
        "TraceWarning",
        "TraceInformation",
        "TraceError",
        "WriteEntry",
        "WriteLine",
    ];

    private static readonly string[] ForbiddenTypeParts =
    [
        "Http",
        "Socket",
        "Process",
        "Trace",
        "EventLog",
        "WebClient",
        "WebRequest",
        "StreamWriter",
        "FileWriter",
    ];

    [Fact]
    public void OnlyTheSetupViewUsesTheSettingsInspector()
    {
        var users = TrackedFiles.All()
            .Where(path =>
                path.StartsWith("src/", StringComparison.Ordinal) &&
                path.EndsWith(".cs", StringComparison.Ordinal) &&
                path != InspectorPath &&
                TrackedFiles.ReadText(path).Contains(
                    "ClaudeCodeSettingsInspector",
                    StringComparison.Ordinal))
            .ToArray();

        Assert.Equal([SetupViewPath], users);

        var coreTests = TrackedFiles.All()
            .Where(path =>
                path.StartsWith("tests/", StringComparison.Ordinal) &&
                path.EndsWith(".cs", StringComparison.Ordinal) &&
                !path.StartsWith("tests/BaboJUPulse.ArchitectureTests/", StringComparison.Ordinal) &&
                TrackedFiles.ReadText(path).Contains(
                    "ClaudeCodeSettingsInspector",
                    StringComparison.Ordinal))
            .ToArray();
        Assert.NotEmpty(coreTests);
        Assert.All(coreTests, path =>
            Assert.StartsWith("tests/BaboJUPulse.Core.Tests/", path, StringComparison.Ordinal));
    }

    [Fact]
    public void TheSettingsInspectorHasNoWriteProcessNetworkOrTraceCall()
    {
        var source = TrackedFiles.ReadText(InspectorPath);
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();

        Assert.DoesNotContain("FileAccess.Write", source, StringComparison.Ordinal);
        AssertAllowedImports(root);
        AssertAllowedInvocations(root);
        AssertAllowedCreations(root);
        AssertAllowedIdentifiers(root);
    }

    private static void AssertAllowedImports(SyntaxNode root)
    {
        foreach (var directive in root.DescendantNodes().OfType<UsingDirectiveSyntax>())
        {
            var name = directive.Name?.ToString() ?? string.Empty;
            Assert.DoesNotContain("System.Diagnostics", name, StringComparison.Ordinal);
            Assert.DoesNotContain("System.Net", name, StringComparison.Ordinal);
        }
    }

    private static void AssertAllowedInvocations(SyntaxNode root)
    {
        var forbidden = new HashSet<string>(ForbiddenInvocationNames, StringComparer.Ordinal);
        foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            Assert.DoesNotContain(InvokedName(invocation), forbidden);
        }
    }

    private static void AssertAllowedCreations(SyntaxNode root)
    {
        foreach (var creation in root.DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
        {
            var typeName = LastIdentifier(creation.Type);
            foreach (var part in ForbiddenTypeParts)
            {
                Assert.DoesNotContain(part, typeName, StringComparison.Ordinal);
            }
        }
    }

    private static void AssertAllowedIdentifiers(SyntaxNode root)
    {
        foreach (var token in root.DescendantTokens())
        {
            if (token.RawKind != (int)SyntaxKind.IdentifierToken)
            {
                continue;
            }

            var identifier = token.ValueText;
            if (identifier != "ReadWrite")
            {
                Assert.DoesNotContain("Write", identifier, StringComparison.Ordinal);
            }

            foreach (var part in ForbiddenTypeParts)
            {
                Assert.DoesNotContain(part, identifier, StringComparison.Ordinal);
            }
        }
    }

    private static string InvokedName(InvocationExpressionSyntax invocation) =>
        invocation.Expression switch
        {
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
            GenericNameSyntax generic => generic.Identifier.ValueText,
            MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
            MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
            _ => string.Empty,
        };

    private static string LastIdentifier(TypeSyntax type) =>
        type switch
        {
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
            GenericNameSyntax generic => generic.Identifier.ValueText,
            QualifiedNameSyntax qualified => LastIdentifier(qualified.Right),
            AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
            _ => type.ToString(),
        };
}
