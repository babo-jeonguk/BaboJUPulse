using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace BaboJUPulse.ArchitectureTests;

/// <summary>
/// Source-contract checks that the desktop host requests software rendering once for the
/// whole process at startup and owns no per-window render-mode override.
/// </summary>
[Trait("Category", "RepositoryPolicy")]
public sealed class SoftwareRenderingContractTests
{
    private const string HostSourceRoot = "src/BaboJUPulse/";
    private const string AppCodePath = "src/BaboJUPulse/App.xaml.cs";
    private const string AppStartupPath = "src/BaboJUPulse/AppStartup.cs";

    [Fact]
    public void AppRequestsSoftwareRenderingBeforeAnyStartupWork()
    {
        var root = CSharpSyntaxTree.ParseText(TrackedFiles.ReadText(AppCodePath)).GetRoot();
        var onStartup = root.DescendantNodes()
            .OfType<MethodDeclarationSyntax>()
            .Single(method => method.Identifier.ValueText == "OnStartup");
        Assert.NotNull(onStartup.Body);

        var statements = onStartup.Body.Statements
            .Select(SettingsContractSyntax.Compact)
            .ToArray();
        Assert.Equal(
            [
                "AppStartup.RequestSoftwareRendering();",
                "base.OnStartup(e);",
                "AppStartup.Run(Start,FailStartup);",
            ],
            statements);
        AssertRequestSoftwareRenderingIsSoleAssignment();
    }

    private static void AssertRequestSoftwareRenderingIsSoleAssignment()
    {
        var root = CSharpSyntaxTree.ParseText(TrackedFiles.ReadText(AppStartupPath)).GetRoot();
        var method = root.DescendantNodes()
            .OfType<MethodDeclarationSyntax>()
            .Single(candidate => candidate.Identifier.ValueText == "RequestSoftwareRendering");
        Assert.Null(method.Body);
        Assert.NotNull(method.ExpressionBody);
        Assert.Equal(
            "RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly",
            SettingsContractSyntax.Compact(method.ExpressionBody.Expression));
    }

    [Fact]
    public void DesktopHostHasOneRenderPolicyOwner()
    {
        var processRenderModeWrites = new List<(string Path, int Line)>();
        var renderModeWrites = new List<(string Path, int Line)>();
        foreach (var path in TrackedFiles.All().Where(path =>
                     path.StartsWith(HostSourceRoot, StringComparison.Ordinal)
                     && path.EndsWith(".cs", StringComparison.Ordinal)))
        {
            var writes = FindRenderModeAssignments(path, TrackedFiles.ReadText(path));
            processRenderModeWrites.AddRange(
                writes.Where(write => write.Member == "ProcessRenderMode")
                    .Select(write => (write.Path, write.Line)));
            renderModeWrites.AddRange(
                writes.Where(write => write.Member == "RenderMode")
                    .Select(write => (write.Path, write.Line)));
        }

        var owner = Assert.Single(processRenderModeWrites);
        Assert.Equal(AppStartupPath, owner.Path);
        Assert.Empty(renderModeWrites);
    }

    [Fact]
    public void RenderModeCollectorDetectsAssignmentsAndIgnoresNonAssignments()
    {
        const string source = """
            namespace Sample;

            internal sealed class Example
            {
                public void Apply(RenderOptions options, HwndTarget target)
                {
                    // ProcessRenderMode = RenderMode.SoftwareOnly;
                    var text = "RenderMode = RenderMode.SoftwareOnly;";
                    RenderMode = RenderMode.SoftwareOnly;
                    options.RenderMode = RenderMode.SoftwareOnly;
                    RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
                    global::System.Windows.Media.RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
                    target = new HwndTarget { RenderMode = RenderMode.SoftwareOnly };
                    if (options.RenderMode == RenderMode.SoftwareOnly) { }
                    if (RenderOptions.ProcessRenderMode != RenderMode.SoftwareOnly) { }
                }
            }
            """;

        var writes = FindRenderModeAssignments("sample.cs", source);

        Assert.Equal(2, writes.Count(write => write.Member == "ProcessRenderMode"));
        Assert.Equal(3, writes.Count(write => write.Member == "RenderMode"));
        Assert.Equal(5, writes.Count);
    }

    private static List<(string Member, string Path, int Line)> FindRenderModeAssignments(
        string relativePath,
        string source)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var writes = new List<(string Member, string Path, int Line)>();
        foreach (var assignment in root
                     .DescendantNodes()
                     .OfType<AssignmentExpressionSyntax>())
        {
            var member = AssignmentMemberName(assignment.Left);
            if (member is "ProcessRenderMode" or "RenderMode")
            {
                var line = assignment.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                writes.Add((member, relativePath, line));
            }
        }

        return writes;
    }

    private static string? AssignmentMemberName(ExpressionSyntax left) =>
        left switch
        {
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
            MemberAccessExpressionSyntax memberAccess => memberAccess.Name.Identifier.ValueText,
            _ => null,
        };
}
