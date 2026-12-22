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
        Assert.NotEmpty(statements);
        Assert.Equal("AppStartup.RequestSoftwareRendering();", statements[0]);
        var baseIndex = Array.IndexOf(statements, "base.OnStartup(e);");
        var runIndex = Array.IndexOf(statements, "AppStartup.Run(Start,FailStartup);");
        Assert.True(baseIndex > 0, "Base startup must follow the software-rendering request.");
        Assert.True(runIndex > baseIndex, "Startup work must follow the base startup call.");
        AssertRequestSoftwareRenderingIsSoleAssignment();
    }

    [Fact]
    public void StartupPolicyFilesContainNoConditionalCompilation()
    {
        foreach (var path in new[] { AppCodePath, AppStartupPath })
        {
            var lines = SoftwareRenderingSyntax.FindIfDirectiveLines(TrackedFiles.ReadText(path));
            Assert.True(
                lines.Count == 0,
                $"{path} contains conditional compilation at line(s) {string.Join(", ", lines)}; "
                    + "a conditional branch could drop the software-rendering request from the Windows build.");
        }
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
            var writes = SoftwareRenderingSyntax.FindRenderModeAssignments(path, TrackedFiles.ReadText(path));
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

        var writes = SoftwareRenderingSyntax.FindRenderModeAssignments("sample.cs", source);

        Assert.Equal(2, writes.Count(write => write.Member == "ProcessRenderMode"));
        Assert.Equal(3, writes.Count(write => write.Member == "RenderMode"));
        Assert.Equal(5, writes.Count);
    }

    [Fact]
    public void RenderModeCollectorCoversInactivePreprocessorBranches()
    {
        const string source = """
            namespace Sample;

            internal sealed class Example
            {
                public void Apply()
                {
            #if WINDOWS
                    // RenderMode = RenderMode.SoftwareOnly;
                    RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
                    RenderMode = RenderMode.SoftwareOnly;
            #if NESTED
                    RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
            #else
                    RenderMode = RenderMode.SoftwareOnly;
            #endif
            #endif
                }
            }
            """;

        var writes = SoftwareRenderingSyntax.FindRenderModeAssignments("sample.cs", source);

        Assert.Equal(4, writes.Count);
        Assert.Equal(2, writes.Count(write => write.Member == "ProcessRenderMode"));
        Assert.Equal(2, writes.Count(write => write.Member == "RenderMode"));
        Assert.Contains(writes, write => write.Member == "ProcessRenderMode" && write.Line == 9);
        Assert.Contains(writes, write => write.Member == "ProcessRenderMode" && write.Line == 12);
    }

    [Fact]
    public void ConditionalCompilationDetectionReportsDirectivesOnly()
    {
        const string source = """
            namespace Sample;

            internal sealed class Example
            {
                private void OnStartup()
                {
            #if !WINDOWS
                    AppStartup.RequestSoftwareRendering();
            #endif
                    // #if COMMENTED_OUT
                    var text = "#if NOT_A_DIRECTIVE";
                }
            }
            """;

        var lines = SoftwareRenderingSyntax.FindIfDirectiveLines(source);

        Assert.Equal(7, Assert.Single(lines));
    }
}

/// <summary>
/// Syntax helpers for the software-rendering source contracts. They inspect parsed
/// syntax so comments, strings, and disabled preprocessor branches are handled safely.
/// </summary>
internal static class SoftwareRenderingSyntax
{
    internal static List<int> FindIfDirectiveLines(string source)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetCompilationUnitRoot();
        return root.DescendantNodes(descendIntoTrivia: true)
            .OfType<IfDirectiveTriviaSyntax>()
            .Select(directive => directive.GetLocation().GetLineSpan().StartLinePosition.Line + 1)
            .ToList();
    }

    internal static List<(string Member, string Path, int Line)> FindRenderModeAssignments(
        string relativePath,
        string source)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var writes = new List<(string Member, string Path, int Line)>();
        AddRenderModeAssignments(relativePath, root, writes, lineOffset: 0);
        AddDisabledTextRenderModeAssignments(relativePath, root, writes, lineOffset: 0);
        return writes;
    }

    private static void AddRenderModeAssignments(
        string relativePath,
        SyntaxNode root,
        List<(string Member, string Path, int Line)> writes,
        int lineOffset)
    {
        foreach (var assignment in root
                     .DescendantNodes()
                     .OfType<AssignmentExpressionSyntax>())
        {
            var member = AssignmentMemberName(assignment.Left);
            if (member is "ProcessRenderMode" or "RenderMode")
            {
                var line = assignment.GetLocation().GetLineSpan().StartLinePosition.Line
                    + lineOffset
                    + 1;
                writes.Add((member, relativePath, line));
            }
        }
    }

    private static void AddDisabledTextRenderModeAssignments(
        string relativePath,
        SyntaxNode root,
        List<(string Member, string Path, int Line)> writes,
        int lineOffset)
    {
        foreach (var trivia in root.DescendantTrivia(descendIntoTrivia: true)
                     .Where(trivia => trivia.IsKind(SyntaxKind.DisabledTextTrivia)))
        {
            AddDisabledTextRenderModeAssignments(relativePath, trivia, writes, lineOffset);
        }
    }

    private static void AddDisabledTextRenderModeAssignments(
        string relativePath,
        SyntaxTrivia trivia,
        List<(string Member, string Path, int Line)> writes,
        int lineOffset)
    {
        var text = trivia.ToString();
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var disabledRoot = CSharpSyntaxTree.ParseText(text).GetRoot();
        var disabledOffset = lineOffset
            + trivia.GetLocation().GetLineSpan().StartLinePosition.Line;
        AddRenderModeAssignments(relativePath, disabledRoot, writes, disabledOffset);
        AddDisabledTextRenderModeAssignments(relativePath, disabledRoot, writes, disabledOffset);
    }

    private static string? AssignmentMemberName(ExpressionSyntax left) =>
        left switch
        {
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
            MemberAccessExpressionSyntax memberAccess => memberAccess.Name.Identifier.ValueText,
            _ => null,
        };
}
