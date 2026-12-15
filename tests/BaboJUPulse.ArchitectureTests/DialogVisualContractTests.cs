using System.Xml.Linq;

namespace BaboJUPulse.ArchitectureTests;

/// <summary>
/// Source-contract checks for the secondary tray dialogs. The Windows WPF assembly cannot
/// run in the portable test process, so these protect the shared semantic theme usage,
/// scrollability, styled error callouts, work-area attachment, and critical named controls.
/// </summary>
[Trait("Category", "RepositoryPolicy")]
public sealed class DialogVisualContractTests
{
    private const string XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static readonly string[] DialogNames =
    [
        "DisplayPreferencesDialog",
        "NotificationPreferencesDialog",
        "StartupRegistrationDialog",
        "ProviderChooserDialog",
        "CodexAccountDialog",
        "OpenCodeGoAccountDialog",
        "ClaudeCodeAccountDialog",
        "AntigravityAccountDialog",
        "AccountAliasDialog",
        "AntigravityManualRefreshDialog",
    ];

    private static readonly string[] ErrorDialogNames =
    [
        "NotificationPreferencesDialog",
        "CodexAccountDialog",
        "OpenCodeGoAccountDialog",
        "ClaudeCodeAccountDialog",
        "AntigravityAccountDialog",
        "AntigravityManualRefreshDialog",
    ];

    private static readonly Dictionary<string, string[]> RequiredNamedControls = new(StringComparer.Ordinal)
    {
        ["DisplayPreferencesDialog"] =
        [
            "NoticeTextBlock",
            "MetricsList",
            "AccountOrderList",
        ],
        ["NotificationPreferencesDialog"] =
        [
            "NoticeTextBlock",
            "EnabledCheckBox",
            "ResourceCheckBox",
            "ResourceHighTextBox",
            "ResourceClearTextBox",
            "QuotaCheckBox",
            "QuotaLowTextBox",
            "QuotaClearTextBox",
            "ErrorTextBlock",
            "ApplyButton",
            "ResetButton",
            "CancelButton",
        ],
        ["StartupRegistrationDialog"] =
        [
            "StatusTextBlock",
            "DetailTextBlock",
            "ResultTextBlock",
            "EnableButton",
            "DisableButton",
            "RepairButton",
            "RemoveButton",
        ],
        ["ProviderChooserDialog"] = ["ProviderComboBox"],
        ["CodexAccountDialog"] =
        [
            "HeadingText",
            "ExecutablePathTextBox",
            "BrowseExecutableButton",
            "CodexHomeTextBox",
            "BrowseHomeButton",
            "AliasTextBox",
            "ConsentCheckBox",
            "ConsentText",
            "ErrorTextBlock",
            "ConfirmButton",
        ],
        ["OpenCodeGoAccountDialog"] =
        [
            "AliasTextBox",
            "KeyPasswordBox",
            "ConsentCheckBox",
            "ErrorTextBlock",
            "ConfirmButton",
        ],
        ["ClaudeCodeAccountDialog"] =
        [
            "ConfigDirectoryTextBox",
            "BrowseDirectoryButton",
            "AliasTextBox",
            "ConsentCheckBox",
            "ErrorTextBlock",
            "ConfirmButton",
        ],
        ["AntigravityAccountDialog"] =
        [
            "AliasTextBox",
            "ExecutablePathTextBox",
            "ConsentCheckBox",
            "ErrorTextBlock",
            "ConfirmButton",
        ],
        ["AccountAliasDialog"] = ["AliasTextBox"],
        ["AntigravityManualRefreshDialog"] =
        [
            "SessionsClosedCheckBox",
            "ErrorTextBlock",
        ],
    };

    [Fact]
    public void EveryDialogUsesSemanticWindowThemeAndNoSystemColorKeys()
    {
        foreach (var dialogName in DialogNames)
        {
            var xaml = ReadDialogXaml(dialogName);
            Assert.Contains("Style=\"{StaticResource PulseWindow}\"", xaml, StringComparison.Ordinal);
            Assert.Contains("BasedOn=\"{StaticResource PulseToolTip}\"", xaml, StringComparison.Ordinal);
            Assert.DoesNotContain("SystemColors.", xaml, StringComparison.Ordinal);
            Assert.DoesNotContain("HighlightTextBrushKey", xaml, StringComparison.Ordinal);
            Assert.DoesNotContain("StaticResource Brush.", xaml, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void EveryDialogScrollsWithPulseScrollViewer()
    {
        foreach (var dialogName in DialogNames)
        {
            var document = LoadDialogXaml(dialogName);
            var scrollViewer = document.Descendants()
                .Single(element =>
                    element.Name.LocalName == "ScrollViewer"
                    && (element.Attribute("Style")?.Value.Contains("PulseScrollViewer", StringComparison.Ordinal) ?? false));

            Assert.Equal("Auto", scrollViewer.Attribute("VerticalScrollBarVisibility")?.Value);
            Assert.Equal("Disabled", scrollViewer.Attribute("HorizontalScrollBarVisibility")?.Value);
        }
    }

    [Fact]
    public void ErrorBearingDialogsUseStyledErrorCalloutAroundHiddenErrorText()
    {
        foreach (var dialogName in ErrorDialogNames)
        {
            var document = LoadDialogXaml(dialogName);
            var errorText = document.Descendants()
                .Single(element => Named(element) == "ErrorTextBlock");

            Assert.Equal("Collapsed", errorText.Attribute("Visibility")?.Value);
            Assert.Contains("PulseBodyText", errorText.Attribute("Style")?.Value ?? string.Empty, StringComparison.Ordinal);
            Assert.Equal("{DynamicResource Brush.Status.Critical.Foreground}", errorText.Attribute("Foreground")?.Value);

            var callout = errorText.Ancestors()
                .FirstOrDefault(ancestor =>
                    ancestor.Name.LocalName == "Border"
                    && (ancestor.Attribute("Style")?.Value.Contains("PulseErrorCallout", StringComparison.Ordinal) ?? false));
            Assert.NotNull(callout);
            Assert.Equal(
                "{Binding Visibility, ElementName=ErrorTextBlock}",
                callout.Attribute("Visibility")?.Value);
            Assert.Contains(
                callout.Descendants(),
                element =>
                    element.Attribute("Data")?.Value == "{StaticResource Icon.Error}"
                    && element.Attribute("Stroke")?.Value == "{DynamicResource Brush.Status.Critical.Foreground}");
        }
    }

    [Fact]
    public void EveryDialogCodeBehindAttachesDialogWorkAreaOnce()
    {
        foreach (var dialogName in DialogNames)
        {
            var source = TrackedFiles.ReadText($"src/BaboJUPulse/Tray/{dialogName}.xaml.cs");
            Assert.Equal(1, CountOccurrences(source, "DialogWorkArea.Attach(this);"));
        }
    }

    [Fact]
    public void CriticalNamedControlsRemainIntactAcrossDialogs()
    {
        foreach (var (dialogName, expectedNames) in RequiredNamedControls)
        {
            var document = LoadDialogXaml(dialogName);
            var names = document.Descendants()
                .Select(Named)
                .Where(name => !string.IsNullOrEmpty(name))
                .ToHashSet(StringComparer.Ordinal);

            foreach (var expected in expectedNames)
            {
                Assert.Contains(expected, names);
            }
        }
    }

    private static XDocument LoadDialogXaml(string dialogName) =>
        XDocument.Parse(ReadDialogXaml(dialogName));

    private static string ReadDialogXaml(string dialogName) =>
        TrackedFiles.ReadText($"src/BaboJUPulse/Tray/{dialogName}.xaml");

    private static string? Named(XElement element) =>
        element.Attribute(XName.Get("Name", XamlNamespace))?.Value;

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
