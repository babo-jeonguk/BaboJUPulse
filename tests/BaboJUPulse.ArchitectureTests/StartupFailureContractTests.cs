namespace BaboJUPulse.ArchitectureTests;

[Trait("Category", "RepositoryPolicy")]
public sealed class StartupFailureContractTests
{
    [Fact]
    public void StartupFailureAttemptsStyledPromptBeforeThemeCleanupAndSingleNativeFallback()
    {
        var source = TrackedFiles.ReadText("src/BaboJUPulse/AppStartup.cs");
        var run = SettingsContractSyntax.MethodText(source, "Run");
        foreach (var expected in new[]
                 {
                     "exception is ArgumentException or",
                     "InvalidOperationException or",
                     "IOException or",
                     "ExternalException or",
                     "XamlParseException",
                     "fail();",
                 })
        {
            Assert.Contains(expected, run, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("ResourceReferenceKeyNotFoundException", run, StringComparison.Ordinal);
        Assert.DoesNotContain("MessageBox", run, StringComparison.Ordinal);

        var handle = SettingsContractSyntax.MethodText(source, "HandleStartupFailure");
        Assert.DoesNotContain("catch", handle, StringComparison.Ordinal);
        Assert.Contains("var presentation = new PromptPresentationLatch();", handle, StringComparison.Ordinal);
        Assert.Contains("app.ThemeInitialized", handle, StringComparison.Ordinal);
        Assert.Contains("app.Dispatcher.CheckAccess()", handle, StringComparison.Ordinal);
        Assert.Contains("!app.Dispatcher.HasShutdownStarted", handle, StringComparison.Ordinal);
        Assert.Contains("!app.Dispatcher.HasShutdownFinished", handle, StringComparison.Ordinal);
        Assert.Contains("\"BaboJUPulse could not start\"", handle, StringComparison.Ordinal);
        Assert.Contains("BaboJUPulse could not start its tray icon. The application will close.", handle, StringComparison.Ordinal);
        Assert.Contains("PulsePromptTone.Error", handle, StringComparison.Ordinal);
        Assert.Equal(1, CountOccurrences(handle, "ShowOwnerlessNotice("));
        Assert.Equal(1, CountOccurrences(handle, "presentation.ReportFallbackOnce("));
        Assert.Equal(1, CountOccurrences(handle, "ShowStartupFailure("));
        Assert.Equal(1, CountOccurrences(handle, "themeRuntime.Dispose();"));
        Assert.Equal(1, CountOccurrences(handle, "app.ShutdownAfterStartupFailure();"));
        AssertOrdered(handle, "if (app.ThemeInitialized &&", "ShowOwnerlessNotice(");
        AssertOrdered(handle, "ShowOwnerlessNotice(", "themeRuntime.Dispose();");
        AssertOrdered(handle, "themeRuntime.Dispose();", "presentation.ReportFallbackOnce(");
        AssertOrdered(handle, "presentation.ReportFallbackOnce(", "ShowStartupFailure()");
        AssertOrdered(handle, "ShowStartupFailure()", "app.ShutdownAfterStartupFailure();");
        Assert.DoesNotContain("TryShowOwnerlessNotice", handle, StringComparison.Ordinal);
        Assert.DoesNotContain("styledPresented", handle, StringComparison.Ordinal);
        Assert.True(
            handle.LastIndexOf("finally", StringComparison.Ordinal) >
                handle.IndexOf("themeRuntime.Dispose();", StringComparison.Ordinal));
        Assert.True(
            handle.LastIndexOf("finally", StringComparison.Ordinal) >
                handle.IndexOf("ShowStartupFailure();", StringComparison.Ordinal));

        var fallback = SettingsContractSyntax.MethodText(source, "ShowStartupFailure");
        Assert.Equal(1, CountOccurrences(fallback, "MessageBox.Show("));
        Assert.Contains("BaboJUPulse could not start its tray icon. The application will close.", fallback, StringComparison.Ordinal);
        Assert.Contains("BaboJUPulse", fallback, StringComparison.Ordinal);
        Assert.Contains("MessageBoxButton.OK", fallback, StringComparison.Ordinal);
        Assert.Contains("MessageBoxImage.Error", fallback, StringComparison.Ordinal);
        Assert.Contains("exception is ArgumentException or", fallback, StringComparison.Ordinal);
        Assert.Contains("return false;", fallback, StringComparison.Ordinal);
        Assert.DoesNotContain("HandleStartupFailure", fallback, StringComparison.Ordinal);
        Assert.DoesNotContain("Run(", fallback, StringComparison.Ordinal);
        Assert.DoesNotContain("MessageBoxResult", fallback, StringComparison.Ordinal);
    }

    [Fact]
    public void AppFailStartupUsesSharedOrderingAndPreservesSilentSecondInstance()
    {
        var app = TrackedFiles.ReadText("src/BaboJUPulse/App.xaml.cs");
        var start = SettingsContractSyntax.MethodText(app, "Start");
        AssertOrdered(start, "_themeRuntime.Initialize();", "_themeInitialized = true;");
        AssertOrdered(start, "_themeInitialized = true;", "var viewModel = new TrayPopupViewModel(");
        AssertOrdered(start, "if (alreadyRunning)", "Shutdown(0);");
        AssertOrdered(start, "Shutdown(0);", "return;");
        AssertOrdered(start, "if (alreadyRunning)", "new TrayIconHost");
        Assert.DoesNotContain("HandleStartupFailure", start, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowStartupFailure", start, StringComparison.Ordinal);

        var fail = SettingsContractSyntax.MethodText(app, "FailStartup");
        Assert.Contains("AppStartup.HandleStartupFailure(this, _themeRuntime)", fail, StringComparison.Ordinal);
        Assert.DoesNotContain("DisposeTheme", fail, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowStartupFailure", fail, StringComparison.Ordinal);
        Assert.DoesNotContain("catch", fail, StringComparison.Ordinal);

        var shutdown = SettingsContractSyntax.MethodText(app, "ShutdownAfterStartupFailure");
        AssertOrdered(shutdown, "_isShuttingDown = true;", "Shutdown(1);");
    }

    private static void AssertOrdered(string scope, string first, string second)
    {
        var firstIndex = scope.IndexOf(first, StringComparison.Ordinal);
        var secondIndex = scope.IndexOf(second, StringComparison.Ordinal);
        Assert.True(firstIndex >= 0, $"Expected source to contain '{first}'.");
        Assert.True(secondIndex > firstIndex, $"Expected '{second}' to follow '{first}'.");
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
