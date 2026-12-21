using System.Xml.Linq;

namespace BaboJUPulse.ArchitectureTests;

[Trait("Category", "RepositoryPolicy")]
public sealed class MessageBoxGuardTests
{
    [Fact]
    public void TrackedSourceHasNoRawMessageBoxOutsideExactStartupFallback()
    {
        var calls = TrackedFiles.All()
            .Where(path => path.EndsWith(".cs", StringComparison.Ordinal))
            .SelectMany(path => MessageBoxCallScanner.FindCalls(path, TrackedFiles.ReadText(path)))
            .ToArray();

        var call = Assert.Single(calls);
        Assert.Equal("src/BaboJUPulse/AppStartup.cs", call.File);
        Assert.True(
            MessageBoxCallScanner.IsAllowedEmergencyCall(call),
            $"Unexpected raw MessageBox call in {call.ContainingType}.{call.Method}.");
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
