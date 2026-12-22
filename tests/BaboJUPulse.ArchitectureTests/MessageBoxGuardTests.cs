using System.Xml.Linq;

namespace BaboJUPulse.ArchitectureTests;

[Trait("Category", "RepositoryPolicy")]
public sealed class MessageBoxGuardTests
{
    [Fact]
    public void TrackedSourceHasNoRawMessageBoxOutsideExactStartupFallback()
    {
        var tracked = TrackedFiles.All();
        var projectDirectories = tracked
            .Where(path => path.EndsWith(".csproj", StringComparison.Ordinal))
            .Select(path => Path.GetDirectoryName(path) ?? string.Empty)
            .OrderByDescending(directory => directory.Length)
            .ToArray();
        var calls = tracked
            .Where(path => path.EndsWith(".cs", StringComparison.Ordinal))
            .GroupBy(path => FindProjectDirectory(path, projectDirectories), StringComparer.Ordinal)
            .SelectMany(group => MessageBoxCallScanner.FindCalls(
                group.Select(path => (path, TrackedFiles.ReadText(path)))))
            .ToArray();

        var call = Assert.Single(calls);
        Assert.Equal("src/BaboJUPulse/AppStartup.cs", call.File);
        Assert.True(
            MessageBoxCallScanner.IsAllowedEmergencyCall(call),
            $"Unexpected raw MessageBox call in {call.ContainingType}.{call.Method}.");
    }

    [Fact]
    public void ScannerResolvesGlobalAliasesAndStaticImportsAcrossProjectFiles()
    {
        var globalAlias = MessageBoxCallScanner.FindCalls(new[]
        {
            ("Aliases.cs", "global using MB = System.Windows.MessageBox;"),
            ("Use.cs", "class C { void M() => MB.Show(\"x\"); }"),
        });
        var aliasCall = Assert.Single(globalAlias);
        Assert.Equal("Use.cs", aliasCall.File);
        Assert.Equal("C", aliasCall.ContainingType);
        Assert.Equal("M", aliasCall.Method);

        var globalNamespaceAlias = MessageBoxCallScanner.FindCalls(new[]
        {
            ("Aliases.cs", "global using Forms = System.Windows.Forms;"),
            ("Use.cs", "class C { void M() => Forms.MessageBox.Show(\"x\"); }"),
        });
        Assert.Single(globalNamespaceAlias);

        var globalStatic = MessageBoxCallScanner.FindCalls(new[]
        {
            ("Aliases.cs", "global using static System.Windows.MessageBox;"),
            ("Use.cs", "class C { void M() => Show(\"x\"); }"),
        });
        var staticCall = Assert.Single(globalStatic);
        Assert.Equal("Use.cs", staticCall.File);
        Assert.Equal("M", staticCall.Method);

        var globalWinFormsStatic = MessageBoxCallScanner.FindCalls(new[]
        {
            ("Aliases.cs", "global using static System.Windows.Forms.MessageBox;"),
            ("Use.cs", "class C { void M() => Show(\"x\"); }"),
        });
        Assert.Single(globalWinFormsStatic);

        var fileLocalAlias = MessageBoxCallScanner.FindCalls(new[]
        {
            ("Aliases.cs", "using MB = System.Windows.MessageBox;"),
            ("Use.cs", "class C { void M() => MB.Show(\"x\"); }"),
        });
        Assert.Empty(fileLocalAlias);

        var fileLocalStatic = MessageBoxCallScanner.FindCalls(new[]
        {
            ("Aliases.cs", "using static System.Windows.MessageBox;"),
            ("Use.cs", "class C { void M() => Show(\"x\"); }"),
        });
        Assert.Empty(fileLocalStatic);
    }

    [Fact]
    public void ScannerDetectsUnqualifiedQualifiedAliasedAndStaticWpfOrWinFormsCalls()
    {
        var samples = new[]
        {
            "using System.Windows;\nclass C { void M() => MessageBox.Show(\"x\"); }",
            "using System.Windows.Forms;\nclass C { void M() => MessageBox.Show(\"x\"); }",
            "class C { void M() => System.Windows.MessageBox.Show(\"x\"); }",
            "class C { void M() => System.Windows.Forms.MessageBox.Show(\"x\"); }",
            "class C { void M() => global::System.Windows.MessageBox.Show(\"x\"); }",
            "using MB = System.Windows.MessageBox;\nclass C { void M() => MB.Show(\"x\"); }",
            "using Forms = System.Windows.Forms;\nclass C { void M() => Forms.MessageBox.Show(\"x\"); }",
            "using static System.Windows.MessageBox;\nclass C { void M() => Show(\"x\"); }",
            "using static System.Windows.Forms.MessageBox;\nclass C { void M() => Show(\"x\"); }",
        };

        foreach (var sample in samples)
        {
            var calls = MessageBoxCallScanner.FindCalls("synthetic.cs", sample);
            var call = Assert.Single(calls);
            Assert.Equal("C", call.ContainingType);
            Assert.Equal("M", call.Method);
        }
    }

    [Fact]
    public void ScannerResolvesSiblingNamespaceAliasesByDeclarationOrder()
    {
        var unrelatedAndTrue = new[]
        {
            """
            namespace Unrelated
            {
                using Box = MyApp.Dialog;
                class UnrelatedCaller { void Call() => Box.Show("unrelated"); }
            }
            namespace Windows
            {
                using Box = System.Windows.MessageBox;
                class WindowsCaller { void Call() => Box.Show("real"); }
            }
            """,
            """
            namespace Windows
            {
                using Box = System.Windows.MessageBox;
                class WindowsCaller { void Call() => Box.Show("real"); }
            }
            namespace Unrelated
            {
                using Box = MyApp.Dialog;
                class UnrelatedCaller { void Call() => Box.Show("unrelated"); }
            }
            """,
        };
        foreach (var source in unrelatedAndTrue)
        {
            var call = Assert.Single(MessageBoxCallScanner.FindCalls("synthetic.cs", source));
            Assert.Equal("WindowsCaller", call.ContainingType);
        }

        var wpfAndWinForms = new[]
        {
            """
            namespace First
            {
                using Box = System.Windows.MessageBox;
                class FirstCaller { void Call() => Box.Show("wpf"); }
            }
            namespace Second
            {
                using Box = System.Windows.Forms.MessageBox;
                class SecondCaller { void Call() => Box.Show("forms"); }
            }
            """,
            """
            namespace Second
            {
                using Box = System.Windows.Forms.MessageBox;
                class SecondCaller { void Call() => Box.Show("forms"); }
            }
            namespace First
            {
                using Box = System.Windows.MessageBox;
                class FirstCaller { void Call() => Box.Show("wpf"); }
            }
            """,
        };
        foreach (var source in wpfAndWinForms)
        {
            var calls = MessageBoxCallScanner.FindCalls("synthetic.cs", source);
            Assert.Equal(2, calls.Count);
            Assert.Contains(calls, call => call.ContainingType == "FirstCaller");
            Assert.Contains(calls, call => call.ContainingType == "SecondCaller");
        }
    }

    [Fact]
    public void ScannerResolvesNestedNamespaceAliasesWithInnermostShadowing()
    {
        const string outerWindows = """
            namespace Outer
            {
                using Box = System.Windows.MessageBox;
                class OuterCaller { void Call() => Box.Show("outer"); }
                namespace Inner
                {
                    using Box = MyApp.Dialog;
                    class InnerCaller { void Call() => Box.Show("inner"); }
                }
            }
            """;
        var outerCall = Assert.Single(MessageBoxCallScanner.FindCalls("synthetic.cs", outerWindows));
        Assert.Equal("OuterCaller", outerCall.ContainingType);

        const string innerWindows = """
            namespace Outer
            {
                using Box = MyApp.Dialog;
                class OuterCaller { void Call() => Box.Show("outer"); }
                namespace Inner
                {
                    using Box = System.Windows.MessageBox;
                    class InnerCaller { void Call() => Box.Show("inner"); }
                }
            }
            """;
        var innerCall = Assert.Single(MessageBoxCallScanner.FindCalls("synthetic.cs", innerWindows));
        Assert.Equal("InnerCaller", innerCall.ContainingType);
    }

    [Fact]
    public void ScannerResolvesCompilationUnitAndFileScopedImports()
    {
        const string compilationUnit = """
            using Box = System.Windows.MessageBox;
            namespace N
            {
                class Caller { void Call() => Box.Show("x"); }
            }
            """;
        Assert.Single(MessageBoxCallScanner.FindCalls("synthetic.cs", compilationUnit));

        const string fileScoped = """
            namespace N;
            using Box = System.Windows.MessageBox;
            class Caller { void Call() => Box.Show("x"); }
            """;
        Assert.Single(MessageBoxCallScanner.FindCalls("synthetic.cs", fileScoped));
    }

    [Fact]
    public void ScannerIsolatesStaticImportsByLexicalScope()
    {
        var unrelatedAndTrue = new[]
        {
            """
            namespace Unrelated
            {
                using static MyApp.Dialog;
                class UnrelatedCaller { void Call() => Show("unrelated"); }
            }
            namespace Windows
            {
                using static System.Windows.MessageBox;
                class WindowsCaller { void Call() => Show("real"); }
            }
            """,
            """
            namespace Windows
            {
                using static System.Windows.MessageBox;
                class WindowsCaller { void Call() => Show("real"); }
            }
            namespace Unrelated
            {
                using static MyApp.Dialog;
                class UnrelatedCaller { void Call() => Show("unrelated"); }
            }
            """,
        };
        foreach (var source in unrelatedAndTrue)
        {
            var call = Assert.Single(MessageBoxCallScanner.FindCalls("synthetic.cs", source));
            Assert.Equal("WindowsCaller", call.ContainingType);
        }

        const string compilationUnit = """
            using static System.Windows.MessageBox;
            namespace N
            {
                class Caller { void Call() => Show("x"); }
            }
            """;
        Assert.Single(MessageBoxCallScanner.FindCalls("synthetic.cs", compilationUnit));

        const string fileScoped = """
            namespace N;
            using static System.Windows.MessageBox;
            class Caller { void Call() => Show("x"); }
            """;
        Assert.Single(MessageBoxCallScanner.FindCalls("synthetic.cs", fileScoped));
    }

    [Fact]
    public void ScannerAllowsOnlyExactEmergencyMethodNotFileOrSiblingMethods()
    {
        const string allowed = """
            using System.Windows;
            namespace BaboJUPulse
            {
                internal static class AppStartup
                {
                    internal static bool ShowStartupFailure()
                    {
                        MessageBox.Show("fixed");
                        return true;
                    }
                }
            }
            """;
        var allowedCalls = MessageBoxCallScanner.FindCalls("AppStartup.cs", allowed);
        var emergency = Assert.Single(allowedCalls);
        Assert.True(MessageBoxCallScanner.IsAllowedEmergencyCall(emergency));

        const string sibling = """
            using System.Windows;
            namespace BaboJUPulse
            {
                internal static class AppStartup
                {
                    internal static bool ShowStartupFailure() => MessageBox.Show("fixed") == MessageBoxResult.OK;
                    internal static bool Other() => MessageBox.Show("not allowed") == MessageBoxResult.OK;
                }
            }
            """;
        var siblingCalls = MessageBoxCallScanner.FindCalls("AppStartup.cs", sibling);
        Assert.Equal(2, siblingCalls.Count);
        Assert.Contains(siblingCalls, call => MessageBoxCallScanner.IsAllowedEmergencyCall(call));
        Assert.Contains(siblingCalls, call => !MessageBoxCallScanner.IsAllowedEmergencyCall(call));

        const string otherType = """
            using System.Windows;
            internal static class Other
            {
                internal static void ShowStartupFailure() => MessageBox.Show("not allowed");
            }
            """;
        var otherCalls = MessageBoxCallScanner.FindCalls("Other.cs", otherType);
        Assert.DoesNotContain(otherCalls, MessageBoxCallScanner.IsAllowedEmergencyCall);

        const string commentsAndStrings = """
            class C
            {
                // MessageBox.Show("comment");
                private const string Text = "MessageBox.Show('string')";
            }
            """;
        Assert.Empty(MessageBoxCallScanner.FindCalls("synthetic.cs", commentsAndStrings));
    }

    [Fact]
    public void TrackedWindowsUseCommonThemeAndDialogsAttachOneWorkAreaBoundary()
    {
        var windows = TrackedFiles.All()
            .Where(path =>
                path.StartsWith("src/BaboJUPulse/", StringComparison.Ordinal) &&
                path.EndsWith(".xaml", StringComparison.Ordinal))
            .Select(path => (Path: path, Document: XDocument.Parse(TrackedFiles.ReadText(path))))
            .Where(candidate => candidate.Document.Root?.Name.LocalName == "Window")
            .ToArray();
        Assert.NotEmpty(windows);

        foreach (var window in windows)
        {
            var xaml = TrackedFiles.ReadText(window.Path);
            Assert.Contains("Style=\"{StaticResource PulseWindow}\"", xaml, StringComparison.Ordinal);
            Assert.DoesNotContain("SystemColors.", xaml, StringComparison.Ordinal);
            Assert.DoesNotContain("StaticResource Brush.", xaml, StringComparison.Ordinal);
            if (string.Equals(
                    window.Document.Root?.Attribute("WindowStartupLocation")?.Value,
                    "Manual",
                    StringComparison.Ordinal))
            {
                continue;
            }

            var code = TrackedFiles.ReadText(window.Path + ".cs");
            var attach = CountOccurrences(code, "DialogWorkArea.Attach(this);");
            var centered = CountOccurrences(code, "DialogWorkArea.AttachCentered(this);");
            Assert.Equal(1, attach + centered);
        }
    }

    private static string FindProjectDirectory(string file, string[] projectDirectories) =>
        projectDirectories.FirstOrDefault(directory =>
            directory.Length > 0 &&
            file.StartsWith(directory + "/", StringComparison.Ordinal)) ?? string.Empty;

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = text.IndexOf(value, StringComparison.Ordinal);
        while (index >= 0)
        {
            count++;
            index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal);
        }

        return count;
    }
}
